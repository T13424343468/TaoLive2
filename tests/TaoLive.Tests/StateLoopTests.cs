extern alias l3session;

using TaoLive.Contracts;
using Xunit;
using L3PlaybackSession = l3session::TaoLive.Session.PlaybackSession;
using L3SegmentFetcher = l3session::TaoLive.Session.Standby.SegmentFetcher;
using L3StandbyWaterOptions = l3session::TaoLive.Session.Standby.StandbyWaterOptions;

namespace TaoLive.Tests;

/// <summary>
/// 状态循环回归（老板 2026-12-11 令「状态＋循环判定」）：装载中无出画超线推进下一源、
/// 出画后无帧超线帧停自愈、竞速超时重建收进循环。沿只留记账，动作全收进循环——
/// 沿不响（装载挂死无错误沿、白屏只出声无错误沿）也有循环兜底，缝隙不存在。
/// </summary>
public class StateLoopTests
{
    private sealed class FakeWatchStats : IWatchStatsService
    {
        public Task RecordAsync(long channelId, int watchSeconds, CancellationToken ct) => Task.CompletedTask;
        public Task<IReadOnlyList<long>> GetTopHabitChannelsAsync(int topN, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<long>>([]);
    }

    private sealed class FakeSourceService : ISourceService
    {
        public List<SourceInfo> Rows = [];
        public Task<IReadOnlyList<SourceInfo>> GetSourcesAsync(long channelId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<SourceInfo>>(Rows);
        public Task<SourceInfo> AddSourceAsync(long channelId, string url, string sourceType, CancellationToken ct)
            => throw new NotImplementedException();
        public Task RemoveSourceAsync(long channelId, long sourceId, CancellationToken ct) => Task.CompletedTask;
        public Task ProbeAsync(long sourceId, CancellationToken ct) => Task.CompletedTask;
        public Task SetPriorityAsync(long channelId, long sourceId, int priority, CancellationToken ct) => Task.CompletedTask;
    }

    private static SourceInfo Src(long id, string host) =>
        new(id, $"http://{host}/live.m3u8", SourceType.Hls, null, SourceStatus.Ok, 50, 0);

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                return;   // 超时放行，交给断言给出实际值
            await Task.Delay(10);
        }
    }

    /// <summary>放行抓取账：HLS 清单给 4 秒分片（一片即达就绪线），与三备用例同口径。</summary>
    private static Task<byte[]> Fetch(Uri url, IReadOnlyDictionary<string, string>? headers, CancellationToken ct)
    {
        if (url.ToString().EndsWith(".m3u8", StringComparison.Ordinal))
            return Task.FromResult(System.Text.Encoding.UTF8.GetBytes(
                "#EXTM3U\n#EXT-X-TARGETDURATION:4\n#EXTINF:4.0,\nseg.ts\n"));
        return Task.FromResult(new byte[] { 1, 2, 3 });
    }

    // ============ 判定二：装载中无出画超 8 秒 → 循环推进下一源（沿不响的缝隙兜底） ============

    [Fact]
    public async Task 装载挂死无错误沿_循环8秒推进下一源()
    {
        // 单源台顺序装载（无池无竞速沿）：假活源装载成功不出画、内核不报错——
        // 旧口径沿不响无人管，装载挂死；新口径循环 8 秒推进，备源试尽收口不空转
        var kernel = new Playback.FakeKernel { AutoFirstFrame = false };
        var sources = new FakeSourceService { Rows = [Src(1, "a.example")] };
        var session = new L3PlaybackSession(1, kernel, sources, new FakeWatchStats(), TimeProvider.System,
            fetcherFactory: _ => Fetch);
        var reasons = new List<string>();
        session.StateChanged += (_, e) => reasons.Add(e.Reason);
        var trace = new List<string>();
        l3session::TaoLive.Session.SessionTrace.Sink = msg => trace.Add(msg);

        await session.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => kernel.LoadCount >= 1 && session.State == PlaybackState.Loading, 3000);
        Assert.Equal(PlaybackState.Loading, session.State);   // 挂死现场：装载态无出画无错误沿

        await WaitUntilAsync(() => session.State == PlaybackState.Error, 15000);   // 8 秒线 + 推进余量（全量并行跑留足余量）

        Assert.True(session.State == PlaybackState.Error,
            $"diag: state={session.State} loads={kernel.LoadCount}");
        Assert.Contains(reasons, r => r.Contains("loop_load_stall", StringComparison.Ordinal));   // 收口原因=循环推进沿（FailAllSources 带循环推进原因收口）
    }

    // ============ 判定三：出画后无帧超 4 秒 → 循环帧停自愈（白屏只出声 10s→4s） ============

    [Fact]
    public async Task 白屏只出声帧停_循环4秒自愈重连()
    {
        // 出画后帧停（FramesFlowing=false 模拟「白屏只出声」）：无错误沿，旧口径等壳层 10 秒锚点，
        // 新口径循环 4 秒自愈——同源换票重连（StallSilentRebuild 收编进循环）
        var kernel = new Playback.FakeKernel();
        var sources = new FakeSourceService { Rows = [Src(1, "a.example"), Src(2, "b.example")] };
        var session = new L3PlaybackSession(1, kernel, sources, new FakeWatchStats(), TimeProvider.System,
            fetcherFactory: _ => Fetch,
            standbyOptions: new L3StandbyWaterOptions { PollIntervalMs = 50, ReadyWaterMs = 1_200 });
        var trace = new List<string>();
        l3session::TaoLive.Session.SessionTrace.Sink = msg => trace.Add(msg);

        await session.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => kernel.LoadCount >= 1 && session.State == PlaybackState.Playing, 3000);
        await Task.Delay(600);   // 让帧账先攒出读数（帧泵 100ms 一拍）：出画后帧活账已立，冻结才可判停
        kernel.FramesFlowing = false;   // 白屏只出声：帧账停跳，无错误沿

        await WaitUntilAsync(() => kernel.LoadCount >= 2, 15000);   // 4 秒线 + 自愈装载余量（全量并行跑留足余量）

        Assert.True(kernel.LoadCount >= 2,
            $"diag: state={session.State} loads={kernel.LoadCount} frames={kernel.RenderedFrames} flowing={kernel.FramesFlowing}");
    }

    // ============ 判据旋钮（老板 12-11 令「有旋钮的必须用旋钮值，而不是写死」） ============

    [Fact]
    public async Task 装载推进线走旋钮_注入短窗提前推进()
    {
        // 注入推进线 1 秒：若判据写死 8 秒，5 秒内到不了 Error——旋钮生效即提前收口
        var kernel = new Playback.FakeKernel { AutoFirstFrame = false };
        var sources = new FakeSourceService { Rows = [Src(1, "a.example")] };
        var session = new L3PlaybackSession(1, kernel, sources, new FakeWatchStats(), TimeProvider.System,
            fetcherFactory: _ => Fetch,
            standbyOptions: new L3StandbyWaterOptions { PollIntervalMs = 50, ReadyWaterMs = 1_200, LoadNoDrawAdvanceMs = 1_000 });
        var reasons = new List<string>();
        session.StateChanged += (_, e) => reasons.Add(e.Reason);

        await session.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => kernel.LoadCount >= 1 && session.State == PlaybackState.Loading, 3000);

        await WaitUntilAsync(() => session.State == PlaybackState.Error, 5000);   // 1 秒线 + 拍间隔余量

        Assert.True(session.State == PlaybackState.Error,
            $"diag: state={session.State} loads={kernel.LoadCount}");
        Assert.Contains(reasons, r => r.Contains("loop_load_stall", StringComparison.Ordinal));   // 推进沿=循环按旋钮线执行
    }

    [Fact]
    public async Task 帧停自愈线走旋钮_注入短窗提前自愈()
    {
        // 注入自愈线 1 秒：若判据写死 4 秒，4 秒内到不了第 2 次装载——旋钮生效即提前自愈
        var kernel = new Playback.FakeKernel();
        var sources = new FakeSourceService { Rows = [Src(1, "a.example"), Src(2, "b.example")] };
        var session = new L3PlaybackSession(1, kernel, sources, new FakeWatchStats(), TimeProvider.System,
            fetcherFactory: _ => Fetch,
            standbyOptions: new L3StandbyWaterOptions { PollIntervalMs = 50, ReadyWaterMs = 1_200, DrawnNoFrameHealMs = 1_000 });

        await session.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => kernel.LoadCount >= 1 && session.State == PlaybackState.Playing, 3000);
        await Task.Delay(600);   // 让帧账先攒出读数（帧泵 100ms 一拍）：出画后帧活账已立，冻结才可判停
        kernel.FramesFlowing = false;

        await WaitUntilAsync(() => kernel.LoadCount >= 2, 4500);   // 1 秒线 + 自愈装载余量

        Assert.True(kernel.LoadCount >= 2,
            $"diag: state={session.State} loads={kernel.LoadCount} frames={kernel.RenderedFrames} flowing={kernel.FramesFlowing}");
    }

    // ============ 端壳覆盖档（老板 12-11 令「有旋钮的必须用旋钮值」+「没接线的全部接线」） ============
    // 端壳进阶调优页经 PushTuningToRuntime 下发 PlaybackSession 覆盖档（无注入档时生效）；
    // 静态账用完即清（finally），不污染并行用例。

    [Fact]
    public async Task 装载推进线走端壳覆盖档_无注入档提前推进()
    {
        var kernel = new Playback.FakeKernel { AutoFirstFrame = false };
        var sources = new FakeSourceService { Rows = [Src(1, "a.example")] };
        var session = new L3PlaybackSession(1, kernel, sources, new FakeWatchStats(), TimeProvider.System,
            fetcherFactory: _ => Fetch);   // 不注入 standbyOptions：走覆盖档链
        var reasons = new List<string>();
        session.StateChanged += (_, e) => reasons.Add(e.Reason);
        L3PlaybackSession.LoadNoDrawAdvanceOverride = 1_000;
        try
        {
            await session.StartAsync(CancellationToken.None);
            await WaitUntilAsync(() => kernel.LoadCount >= 1 && session.State == PlaybackState.Loading, 3000);

            await WaitUntilAsync(() => session.State == PlaybackState.Error, 5000);   // 1 秒覆盖线 + 拍间隔余量

            Assert.True(session.State == PlaybackState.Error,
                $"diag: state={session.State} loads={kernel.LoadCount}");
            Assert.Contains(reasons, r => r.Contains("loop_load_stall", StringComparison.Ordinal));
        }
        finally { L3PlaybackSession.LoadNoDrawAdvanceOverride = null; }
    }

    [Fact]
    public async Task 帧停自愈线走端壳覆盖档_无注入档提前自愈()
    {
        var kernel = new Playback.FakeKernel();
        var sources = new FakeSourceService { Rows = [Src(1, "a.example"), Src(2, "b.example")] };
        var session = new L3PlaybackSession(1, kernel, sources, new FakeWatchStats(), TimeProvider.System,
            fetcherFactory: _ => Fetch);   // 不注入 standbyOptions：走覆盖档链
        L3PlaybackSession.DrawnNoFrameHealOverride = 1_000;
        try
        {
            await session.StartAsync(CancellationToken.None);
            await WaitUntilAsync(() => kernel.LoadCount >= 1 && session.State == PlaybackState.Playing, 3000);
            await Task.Delay(600);   // 让帧账先攒出读数（帧泵 100ms 一拍）
            kernel.FramesFlowing = false;

            await WaitUntilAsync(() => kernel.LoadCount >= 2, 4500);   // 1 秒覆盖线 + 自愈装载余量

            Assert.True(kernel.LoadCount >= 2,
                $"diag: state={session.State} loads={kernel.LoadCount} frames={kernel.RenderedFrames} flowing={kernel.FramesFlowing}");
        }
        finally { L3PlaybackSession.DrawnNoFrameHealOverride = null; }
    }
}
