using TaoLive.Contracts;

namespace TaoLive.Session;

/// <summary>
/// L2 会话层核心：换台状态机 + 防抖 + 备源切换 + 断流自救（设计书 4.3/4.5）。
/// 只经 L3 只读快照拿源列表；紧急换源走申请，杜绝两处写竞争。
/// 状态机五态：Idle/Loading/Playing/Recovering/Error；迁移由本层唯一驱动，禁止界面直改。
/// vc8 主链切换（对账清单#四/五）：换台全流程过串行闸（SwitchCore 纳闸，并发换台不交叉）；
/// 防抖窗口对齐 vc183 口径 400ms；窗口期被后一次换台取代时向前端返回最新会话（不抛取消）。
/// </summary>
public sealed class SessionManager : ISessionManager, IDisposable
{
    /// <summary>换台防抖窗口（毫秒）：窗口期内只执行最后一次（vc183 口径 400ms，注释「单次按一下同样等足窗口」）。</summary>
    private const int DebounceWindowMs = 400;
    /// <summary>同源重试上限：超过切备源（4.5 自救终止条件）。</summary>
    private const int MaxRetryPerSource = 2;

    private readonly ISourceService _sourceReader;             // 只读快照
    private readonly IPlayerKernel _kernel;
    private readonly IWatchStatsService _watchStats;
    private readonly IResourceGate? _gate;
    private readonly ITicketGate? _tickets;                    // 取票闸（vc8 主链切换致命项下沉）
    private readonly TimeProvider _clock;

    private readonly SemaphoreSlim _switchGate = new(1, 1);
    private CancellationTokenSource? _pendingDebounce;   // 共享防抖账：后一次换台取消前一次的等待（只执行最后一次）
    private readonly Func<SourceInfo, TaoLive.Session.Standby.SegmentFetcher>? _fetcherFactory;   // 三备抓取口（测试注入）
    private readonly TaoLive.Session.Standby.StandbyWaterOptions? _standbyOptions;                // 攒水旋钮（测试注入）
    private PlaybackSession? _current;
    private long _currentChannelId = -1;
    private bool _disposed;

    public IPlaybackSession? Current => _current;

    /// <summary>底层播放内核（端壳接线口，2026-12-09 卡死批根因修复）：内核埋点（帧节拍/首帧/
    /// 故障/尺寸/取片/圆点）改在内核诞生处（播放页就绪任务解析本管理器时）统一挂接，
    /// 不再依赖组合根工厂闭包——壳层录制调度器自带裸工厂初始化（RecScheduler.RecoverAsync）
    /// 赢了初始化竞速时，工厂接线永不执行=壳层帧账失明。进程级单实例，重复取同一实例。</summary>
    public IPlayerKernel Kernel => _kernel;

    /// <summary>状态迁移通知（转 L4 事件）。主线程派发由端壳调度器负责。</summary>
    public event EventHandler<SessionEventArgs>? SessionChanged;

    public SessionManager(ISourceService sourceReader, IPlayerKernel kernel,
        IWatchStatsService watchStats, TimeProvider? clock = null, IResourceGate? gate = null,
        ITicketGate? tickets = null, Func<SourceInfo, TaoLive.Session.Standby.SegmentFetcher>? fetcherFactory = null,
        TaoLive.Session.Standby.StandbyWaterOptions? standbyOptions = null)
    {
        _sourceReader = sourceReader;
        _kernel = kernel;
        _watchStats = watchStats;
        _clock = clock ?? TimeProvider.System;
        _gate = gate;
        _tickets = tickets;
        _fetcherFactory = fetcherFactory;
        _standbyOptions = standbyOptions;
    }

    /// <summary>
    /// 换台/起播唯一入口；防抖合并；幂等（连按同一频道只执行一次）。
    /// 全流程（防抖等待+换台执行）持串行闸：并发换台不交叉进 SwitchCore，旧会话不泄漏。
    /// 窗口期内被后一次换台取代时，向前端返回最新会话（界面绑定的就是实际在播的那个）。
    /// </summary>
    public async Task<IPlaybackSession> StartOrSwitchAsync(long channelId, CancellationToken ct, string? pinUrl = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var swGate = _clock.GetTimestampMs();   // Run#138 排障：闸等待慢账（退场停机持闸堵换台）
        await _switchGate.WaitAsync(ct).ConfigureAwait(false);
        var gateMs = _clock.GetTimestampMs() - swGate;
        if (gateMs > 1000) SessionTrace.Emit($"[换台] 台 {channelId} 等串行闸 {gateMs}ms（>1s 慢账）");
        try
        {
            // 幂等：同一频道且已在播，直接返回当前会话（闸内复核，防并发换台窗口期错判）
            if (_current is { State: PlaybackState.Playing or PlaybackState.Loading } &&
                _current.ChannelId == channelId)
            {
                // 指定源起播（老板令 12-02 19:2x 手动选源）：同台在播但点名了别的线，切过去
                if (!string.IsNullOrWhiteSpace(pinUrl) && _current is PlaybackSession p
                    && p.PeekSourceAt(p.CurrentLineIndex)?.Url != pinUrl)
                    await p.SwitchToUrlAsync(pinUrl, ct).ConfigureAwait(false);
                return _current;
            }

            // 防抖：窗口期内只执行最后一次；后一次换台取消前一次的等待，
            // 被取代的前一次向前端返回最新会话（不向调用方抛取消）
            if (_pendingDebounce is not null)
            {
                await _pendingDebounce.CancelAsync().ConfigureAwait(false);
                _pendingDebounce.Dispose();
            }
            _pendingDebounce = new CancellationTokenSource();
            var debounceCt = _pendingDebounce.Token;
            var linked = CancellationTokenSource.CreateLinkedTokenSource(debounceCt, ct);
            try
            {
                await Task.Delay(DebounceWindowMs, linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // 防抖被后一次换台取消：闸内 _current 已是最新请求的会话，直接交回
                return _current ?? throw new InvalidOperationException("换台被取代但无在播会话");
            }
            finally { linked.Dispose(); }

            await SwitchCoreAsync(channelId, ct, pinUrl).ConfigureAwait(false);
            return _current!;
        }
        finally
        {
            _switchGate.Release();
        }
    }

    private async Task SwitchCoreAsync(long channelId, CancellationToken ct, string? pinUrl = null)
    {
        // 旧会话先停后建，杜绝新旧两路同时出画
        if (_current is not null)
        {
            await _current.StopInternalAsync().ConfigureAwait(false);
            _current.Dispose();
            _current = null;
        }

        var session = new PlaybackSession(channelId, _kernel, _sourceReader, _watchStats, _clock, _gate, _tickets,
            _fetcherFactory, _standbyOptions);
        session.StateChanged += (o, e) => SessionChanged?.Invoke(this, e);
        // 日志瘦身令 2026-12-06：换台耗时埋点撤线（正常流水不落账）
        _current = session;
        _currentChannelId = channelId;
        await session.StartAsync(ct, pinUrl).ConfigureAwait(false);
    }

    /// <summary>手动重试（Shim TryManualRetry 口径归位）：当前会话当前源原样重连。</summary>
    public async Task<bool> TryManualRetryAsync(CancellationToken ct)
    {
        if (_current is null || _disposed) return false;
        await _current.RebuildSameSourceAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>手动换线（界面备源列表点选）：切到指定线重连。</summary>
    public async Task<bool> SwitchLineAsync(int lineIndex, CancellationToken ct)
    {
        if (_current is null || _disposed) return false;
        await _current.SwitchLineAsync(lineIndex, ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>强制换线（Shim NotifyVideoFault/NotifyVideoStall 口径归位）：出过画的会话断流升级换线。</summary>
    public async Task ForceFailoverAsync(string reason, CancellationToken ct)
    {
        if (_current is null || _disposed) return;
        await _current.ForceFailoverAsync(reason, ct).ConfigureAwait(false);
    }

    /// <summary>断流提前静默重连（老板 2026-12-08 令）：帧停沿同源换票重连，封顶后升级换线。</summary>
    public async Task StallSilentRebuildAsync(string reason, CancellationToken ct)
    {
        if (_current is null || _disposed) return;
        await _current.StallSilentRebuildAsync(reason, ct).ConfigureAwait(false);
    }

    /// <summary>后台恢复（Shim ResumeAfterBackground 口径归位）：短后台续播，长后台重接直播边缘。</summary>
    public async Task ResumeAfterBackgroundAsync(long pausedMs, CancellationToken ct)
    {
        if (_current is null || _disposed) return;
        await _current.ResumeAfterBackgroundAsync(pausedMs, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 守卫泵（Shim Tick 口径归位）：界面周期泵驱动弱灌检测——库存低于主动线报弱灌事件，
    /// 预防性换源输入；不直接动播放。
    /// </summary>
    public void Tick()
    {
        var current = _current;
        if (current is null || _disposed) return;
        _ = current.CheckProactiveFailoverAsync();
    }

    public async Task StopAsync(CancellationToken ct)
    {
        if (_current is null) return;
        await _switchGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_current is null) return;
            await _current.StopInternalAsync().ConfigureAwait(false);
            _current.Dispose();
            _current = null;
        }
        finally
        {
            _switchGate.Release();
        }
    }

    /// <summary>
    /// 定点停机（退场口径，Run#137 实锤修）：只停调用时刻在播的那个会话，绝不碰「闸放行时的 _current」。
    /// 原 StopAsync 停的是闸放行时刻的 _current——退场停机（播放页 OnDestroy→Shutdown）经 Task.Run 迟到，
    /// 与重进台换台竞速并发时序下，换台刚建的新会话已就位 _current，迟到的停机把它当旧台误杀：
    /// 状态循环随停、竞速池随弃、内核随停，界面永挂「正在连接」且全程零日志（云测 132/133/135/137 四轮同签名实锤）。
    /// 入参指名的会话若已被换台停掉，StopInternalAsync 幂等直接返回，不重停不误伤。
    /// </summary>
    public async Task StopSessionAsync(IPlaybackSession? session, CancellationToken ct)
    {
        if (session is null || _disposed) return;
        var swStop = _clock.GetTimestampMs();   // Run#138 排障：退场停机慢账（持闸期间堵换台）
        await _switchGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (session is PlaybackSession p)
            {
                await p.StopInternalAsync().ConfigureAwait(false);
                p.Dispose();
            }
            else
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }
            if (ReferenceEquals(_current, session))
            {
                _current = null;
                _currentChannelId = -1;
            }
        }
        finally
        {
            _switchGate.Release();
            var stopMs = _clock.GetTimestampMs() - swStop;
            if (stopMs > 1000) SessionTrace.Emit($"[停机] 定点停机耗时 {stopMs}ms（>1s 慢账）");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _current?.Dispose();
        _current = null;
        _switchGate.Dispose();
        // 闸四修复（P1-3）：会话管理器为进程级单例，随 AppHost.Shutdown 终局释放时连内核一并释放，
        // 不再只拆会话留内核——Win 端 MediaFoundationKernel 原生资源此前整条链无释放路径。
        if (_kernel is IDisposable d)
        {
            try { d.Dispose(); } catch { /* 释放失败不拖垮退场 */ }
        }
    }
}
