using System.Net;
using System.Net.Sockets;
using System.Text;

namespace TaoLive.Session.Standby;

/// <summary>
/// 共享水代理（多源叠加加速定稿六条·条 6，老板 2026-12-03 拍板）：主画面的取水口。
/// 主装载地址改指本代理，代理把主源清单的分片地址改写到本地，段请求按序取水：
/// ① 本源池 URL 命中（同清单备道已拉=白得，几路进水叠起来）；
/// ② 本源池按 PROGRAM-DATE-TIME 精确对齐命中（同源不同 CDN 地址）；
/// ③ 跨源池按 PDT 精确对齐命中（按源分池后跨池取水，老板 12-10 令 2「按段地址/段序精确对齐」）；
/// ④ 缺号短候（令 2「缺号等到了再补，绝不跳段」）：跨源进水活跃时短暂等本段入池，绝不拿近似段顶数；
/// ⑤ 都未命中按需从原址拉（回单链路口径，绝不因叠加机制断粮）。
/// 码率口径（老板 12-10 令 3「换屏瞬间先低码率出画再爬升」）：主清单为多档变体时先按最低档
/// 改写喂入（出画快），上屏稳定后由会话层 RampUp 逐档爬升。
/// 总闸关=库不进不出，代理仍在但等价单链路；正在播的画面不打断，下一拍按新档位走。
/// 本地 HttpListener 反代模式与热备本地水服务同款（vc 换屏喂水验证过的路子），不动播放内核。
/// </summary>
public sealed class SharedWaterProxy : IAsyncDisposable
{
    /// <summary>缺号短候窗（毫秒，令 2「缺号等到了再补」）：跨源进水活跃时等本段入池的最长等待；
    /// 超窗回源兜底，绝不因等水断粮。进水不活跃（跨源路死透）不候，直接回源。</summary>
    public const int AlignWaitMs = 1_000;
    /// <summary>跨源进水活跃窗（毫秒）：他池最近入库在此窗内才认定进水活跃、值得短候。</summary>
    public const int CrossFeedActiveMs = 10_000;

    private readonly string _manifestUrl;                       // 主清单地址（票后真实流地址）
    private readonly IReadOnlyDictionary<string, string>? _headers;   // 装载请求头（UA/Referer 纪律同内核）
    private readonly SharedSegmentLibrary _library;
    private readonly SegmentFetcher _fetcher;
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<string, byte[]> _keyCache = new(StringComparer.Ordinal);   // 加密流密钥按需拉取缓存
    private readonly object _keyLock = new();
    private readonly object _variantLock = new();
    private List<string> _variantUrls = [];      // 变体清单按带宽升序（令 3：先低码率出画）
    private int _variantIndex;                   // 当前变体档（0=最低；RampUp 逐档升）
    private HttpListener? _listener;
    private bool _disposed;

    /// <summary>本代理地址（内核装载口）；未启动为 null。</summary>
    public string? ProxyUrl { get; private set; }

    /// <summary>当前变体档（诊断读数；0=最低码率）。</summary>
    public int VariantIndex => Volatile.Read(ref _variantIndex);

    /// <summary>码率爬升（双网抢水令 3「上屏后逐步爬升」）：变体档 +1 封顶最高档；不清缓冲——
    /// 新段从高档抓，旧窗照播，防水位归零引发弱灌误切。由会话层水位健康时定期调用。</summary>
    public void RampUp()
    {
        lock (_variantLock)
        {
            if (_variantIndex < _variantUrls.Count - 1) _variantIndex++;
        }
    }

    public SharedWaterProxy(string manifestUrl, IReadOnlyDictionary<string, string>? headers,
        SharedSegmentLibrary library, SegmentFetcher fetcher)
    {
        _manifestUrl = manifestUrl;
        _headers = headers;
        _library = library;
        _fetcher = fetcher;
    }

    /// <summary>启动本地反代；端口被占等异常上抛，调用方回退直连原址（叠加机制不挡起播）。</summary>
    public Task StartAsync(CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var port = GetFreePort();
        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        ProxyUrl = $"http://127.0.0.1:{port}/shared.m3u8";
        _ = Task.Run(() => AcceptLoopAsync(_cts.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    private static int GetFreePort()
    {
        using var tmp = new TcpListener(IPAddress.Loopback, 0);
        tmp.Start();
        var port = ((IPEndPoint)tmp.LocalEndpoint).Port;
        tmp.Stop();
        return port;
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        var listener = _listener;
        if (listener is null) return;
        while (!ct.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync().ConfigureAwait(false); }
            catch (Exception) when (ct.IsCancellationRequested) { return; }
            catch (Exception) when (!ct.IsCancellationRequested) { continue; }
            _ = Task.Run(() => ServeAsync(ctx, ct), CancellationToken.None);
        }
    }

    private async Task ServeAsync(HttpListenerContext ctx, CancellationToken ct)
    {
        try
        {
            var path = ctx.Request.Url?.AbsolutePath ?? "/";
            if (path.EndsWith("/shared.m3u8", StringComparison.Ordinal))
            {
                var manifest = await BuildRewrittenManifestAsync(ct).ConfigureAwait(false);
                if (manifest is null)
                {
                    await WriteResponseAsync(ctx, 502, "application/vnd.apple.mpegurl", [], ct).ConfigureAwait(false);
                    return;
                }
                await WriteResponseAsync(ctx, 200, "application/vnd.apple.mpegurl",
                    Encoding.UTF8.GetBytes(manifest), ct).ConfigureAwait(false);
                return;
            }
            if (path.Contains("/key/", StringComparison.Ordinal))
            {
                // 加密流密钥：按需拉取（清单改写指向本地，取到即缓存）
                var hex = Path.GetFileName(path);
                var originUrl = Encoding.UTF8.GetString(Convert.FromHexString(hex));
                byte[]? key;
                lock (_keyLock) _keyCache.TryGetValue(originUrl, out key);
                key ??= await _fetcher(new Uri(originUrl), _headers, ct)
                    .ConfigureAwait(false);
                lock (_keyLock) _keyCache[originUrl] = key;
                await WriteResponseAsync(ctx, 200, "application/octet-stream", key, ct).ConfigureAwait(false);
                return;
            }
            var segHex = Path.GetFileNameWithoutExtension(path);
            if (segHex.Length == 0 || segHex.Length % 2 != 0)
            {
                await WriteResponseAsync(ctx, 404, "application/octet-stream", [], ct).ConfigureAwait(false);
                return;
            }
            var segUrl = Encoding.UTF8.GetString(Convert.FromHexString(segHex));
            var payload = await ServeSegmentAsync(segUrl, ct).ConfigureAwait(false);
            if (payload is null)
            {
                await WriteResponseAsync(ctx, 404, "application/octet-stream", [], ct).ConfigureAwait(false);
                return;
            }
            await WriteResponseAsync(ctx, 200, "video/mp2t", payload, ct).ConfigureAwait(false);
        }
        catch { /* 单请求失败不断服务 */ }
        finally
        {
            try { ctx.Response.Close(); } catch { /* 已断开 */ }
        }
    }

    /// <summary>按序取水（定稿条 6＋双网抢水令 2）：本源池 URL 命中 → 本源池 PDT 精确对齐 →
    /// 跨源池 PDT 精确对齐 → 缺号短候（跨源进水活跃时等本段入池，等到了再补，绝不跳段）→
    /// 按需原址拉（拉到顺手入库）。</summary>
    private async Task<byte[]?> ServeSegmentAsync(string segUrl, CancellationToken ct)
    {
        if (_library.TryTake(segUrl, out var hit)) return hit;
        // 跨源对齐：主清单段记过 PDT 账才试（本源池先试——同源不同 CDN 地址；再跨源池）
        if (_library.TryGetPdt(segUrl, out var startSec, out var durMs))
        {
            if (_library.TryTakeByPdt(startSec, durMs, out var aligned, out _)) return aligned;
            if (TryTakeCrossSourcePdt(startSec, durMs, out var cross, out _)) return cross;
            // 缺号短候（令 2「缺号等到了再补，绝不跳段」）：跨源进水活跃才候——进水死透不白等
            if (CrossFeedActive() && await WaitForAlignedSegmentAsync(startSec, durMs, ct).ConfigureAwait(false))
                return _library.TryTakeByPdt(startSec, durMs, out var late, out _) ? late
                    : TryTakeCrossSourcePdt(startSec, durMs, out var lateCross, out _) ? lateCross : null;
        }
        var data = await _fetcher(new Uri(segUrl), _headers, ct).ConfigureAwait(false);
        _library.Deposit(segUrl, data, durMs);   // 按需拉到的也入库：下拍备道/主画面互喂
        return data;
    }

    /// <summary>跨源池精确对齐取水（令 2/3：按源分池后跨池对齐——按源池＋全局辅助池都枚举，
    /// 本源池除外）。命中返回字节与来源 URL。</summary>
    private bool TryTakeCrossSourcePdt(double startSec, long durationMs, out byte[] data, out string? sourceUrl)
    {
        data = [];
        sourceUrl = null;
        foreach (var pool in CrossPools())
        {
            if (pool.TryTakeByPdt(startSec, durationMs, out data, out sourceUrl)) return true;
        }
        return false;
    }

    /// <summary>跨源池枚举：全部按源池（本源池除外）＋全局辅助池（蜂窝/WiFi 辅助路既有进水口）。</summary>
    private IEnumerable<SharedSegmentLibrary> CrossPools()
    {
        foreach (var pool in SharedSegmentLibrary.SourcePools)
            if (!ReferenceEquals(pool, _library)) yield return pool;
        yield return SharedSegmentLibrary.Shared;
    }

    /// <summary>跨源进水是否活跃：任一他池最近入库在活跃窗内（池内时钟同源口径；进水死透不短候，直接回源）。</summary>
    private bool CrossFeedActive()
    {
        foreach (var pool in CrossPools())
            if (pool.HasRecentDeposit(CrossFeedActiveMs)) return true;
        return false;
    }

    /// <summary>缺号短候（令 2）：每 100ms 探一次本段是否已入池（本源池/跨源池），最长 AlignWaitMs；
    /// 等到返回 true（调用方重取），超窗返回 false 交回源兜底。</summary>
    private async Task<bool> WaitForAlignedSegmentAsync(double startSec, long durationMs, CancellationToken ct)
    {
        var deadline = Environment.TickCount64 + AlignWaitMs;
        while (Environment.TickCount64 < deadline)
        {
            await Task.Delay(100, ct).ConfigureAwait(false);
            if (_library.TryTakeByPdt(startSec, durationMs, out _, out _)) return true;
            if (TryTakeCrossSourcePdt(startSec, durationMs, out _, out _)) return true;
        }
        return false;
    }

    /// <summary>清单透传改写：非注释行（分片）与 KEY 行 URI 改指本地，其余标签原样保留
    /// （MEDIA-SEQUENCE/PROGRAM-DATE-TIME 等直播账不动）。主清单（多档变体，令 3）按当前档位
    /// （默认最低码率出画）抓变体清单再改写分片；解析不出分片/变体原样透传，
    /// 内核直连原址取分片——叠加机制不生效也不碍播放。</summary>
    private async Task<string?> BuildRewrittenManifestAsync(CancellationToken ct)
    {
        string body;
        try
        {
            var data = await _fetcher(new Uri(_manifestUrl), _headers, ct)
                .ConfigureAwait(false);
            body = Encoding.UTF8.GetString(data);
        }
        catch { return null; }
        if (body.Contains("#EXT-X-ENDLIST", StringComparison.Ordinal)) return body;   // 点播/回看：不改写直通
        var baseUri = new Uri(_manifestUrl);
        var segments = HlsParser.ParseSegments(body, baseUri);
        if (segments.Count == 0)
        {
            // 双网抢水令 3「换屏瞬间先低码率出画再爬升」：主清单（多档变体）→ 按当前档位
            // （默认 0=最低）抓变体清单，改写变体分片喂内核；RampUp 升档后新请求按高档走。
            var variants = HlsParser.ParseVariants(body, baseUri);
            if (variants.Count == 0) return body;   // 解析不出变体：透传，内核自取
            lock (_variantLock) _variantUrls = variants.Select(v => v.Url).ToList();
            var idx = Math.Clamp(VariantIndex, 0, variants.Count - 1);
            var variantUrl = variants[idx].Url;
            string variantBody;
            try
            {
                var vdata = await _fetcher(new Uri(variantUrl), _headers, ct).ConfigureAwait(false);
                variantBody = Encoding.UTF8.GetString(vdata);
            }
            catch { return body; }   // 变体抓取失败：透传主清单，内核自取（不挡播放）
            baseUri = new Uri(variantUrl);
            segments = HlsParser.ParseSegments(variantBody, baseUri);
            if (segments.Count == 0) return variantBody;
            body = variantBody;
        }
        foreach (var seg in segments)
            _library.NotePdt(seg.OriginUrl, seg.PdtSec, seg.DurationMs);   // 主清单段 PDT 账（跨源对齐依据）
        var sb = new StringBuilder(body.Length + segments.Count * 24);
        foreach (var raw in body.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("#EXT-X-KEY", StringComparison.Ordinal))
            {
                sb.AppendLine(RewriteKeyLine(line, baseUri));
                continue;
            }
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
            {
                sb.AppendLine(line);
                continue;
            }
            var abs = new Uri(baseUri, line.Trim()).ToString();
            sb.AppendLine($"/seg/{Convert.ToHexString(Encoding.UTF8.GetBytes(abs))}");
        }
        return sb.ToString();
    }

    private static string RewriteKeyLine(string line, Uri baseUri)
    {
        var m = System.Text.RegularExpressions.Regex.Match(line, "URI=\"(?<u>[^\"]+)\"");
        if (!m.Success) return line;
        var abs = new Uri(baseUri, m.Groups["u"].Value).ToString();
        return line.Replace(m.Groups["u"].Value,
            $"/key/{Convert.ToHexString(Encoding.UTF8.GetBytes(abs))}", StringComparison.Ordinal);
    }

    private static async Task WriteResponseAsync(HttpListenerContext ctx, int status, string contentType,
        byte[] body, CancellationToken ct)
    {
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = contentType;
        ctx.Response.ContentLength64 = body.Length;
        if (body.Length > 0)
            await ctx.Response.OutputStream.WriteAsync(body, ct).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await _cts.CancelAsync().ConfigureAwait(false);
        try { _listener?.Stop(); } catch { /* 幂等无害 */ }
        _listener?.Close();
        _cts.Dispose();
    }
}
