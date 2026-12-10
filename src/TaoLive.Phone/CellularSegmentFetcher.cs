using Android.Content;
using Android.Net;
using TaoLive.Session.Standby;

namespace TaoLive.Phone;

/// <summary>
/// 蜂窝绑定抓取器（双网抢水·老板 12-10 深夜口述令 6/11）：三备池 net1 路经端壳钩子取用——
/// 套接字绑蜂窝网（Network.BindSocket(Java.Net.Socket)，绑定只收 Java 系套接字，托管套接字
/// 拿不到 Java 文件描述符——走 Java 套接字+双工流包装），流量走流量道不蹭 WiFi；
/// 蜂窝网不在了抛异常，攒水路按失败自判（静默重连口径，令 5/6）。
/// 与 CellularAssist 的辅助抓取器同款机制（端内各自持有一份，辅助路照旧）。
/// </summary>
internal static class CellularSegmentFetcher
{
    private static Network? _cellularNetwork;          // 蜂窝网快照（回调沿更新）
    private static bool _watchRegistered;
    private static readonly object _watchLock = new();

    /// <summary>注册一次常驻蜂窝网监听（幂等）：OnAvailable 记网，OnLost 同网才清（防误清他网）。</summary>
    private static void EnsureCellularWatch()
    {
        if (Volatile.Read(ref _watchRegistered)) return;
        lock (_watchLock)
        {
            if (_watchRegistered) return;
            try
            {
                var cm = (ConnectivityManager)(Android.App.Application.Context.GetSystemService(Context.ConnectivityService)
                    ?? throw new InvalidOperationException("connectivity service unavailable"));
                // 步进式 setter（绑定空性标注下链式触发 CS8602，拆步落局部变量消除，工程既有口径）
                var builder = new NetworkRequest.Builder();
                builder.AddTransportType(TransportType.Cellular);
                builder.AddCapability(NetCapability.Internet);
                var request = builder.Build() ?? throw new InvalidOperationException("network request build failed");
                cm.RegisterNetworkCallback(request, new CellularWatchCallback());
                _watchRegistered = true;
            }
            catch { /* 注册失败按没开走：net1 路起不了不致命 */ }
        }
    }

    private sealed class CellularWatchCallback : ConnectivityManager.NetworkCallback
    {
        public override void OnAvailable(Network network) => Volatile.Write(ref _cellularNetwork, network);
        public override void OnLost(Network network)
        {
            // 同网才清账：蜂窝网切换沿新网 OnAvailable 随后到，不误清
            if (ReferenceEquals(Volatile.Read(ref _cellularNetwork), network))
                Volatile.Write(ref _cellularNetwork, null);
        }
    }

    /// <summary>蜂窝绑定抓取器（双网抢水 net1 路进水口）：蜂窝网不在账抛异常，攒水路按失败自判。</summary>
    public static SegmentFetcher Fetch { get; } = CreateFetcher();

    private static SegmentFetcher CreateFetcher()
    {
        return async (url, headers, ct) =>
        {
            EnsureCellularWatch();
            var network = Volatile.Read(ref _cellularNetwork)
                ?? throw new InvalidOperationException("cellular network unavailable");
            var handler = new System.Net.Http.SocketsHttpHandler
            {
                ConnectCallback = (ctx, token) =>
                {
                    var factory = network.SocketFactory ?? throw new InvalidOperationException("socket factory unavailable");
                    var javaSocket = factory.CreateSocket() ?? throw new InvalidOperationException("socket create failed");
                    network.BindSocket(javaSocket);   // 绑蜂窝网：流量走流量道不蹭 WiFi
                    javaSocket.TcpNoDelay = true;
                    var addr = new Java.Net.InetSocketAddress(ctx.DnsEndPoint.Host, ctx.DnsEndPoint.Port);
                    return Task.Run(() => javaSocket.Connect(addr, 10_000), token)
                        .ContinueWith<System.IO.Stream>(_ => new JavaSocketDuplexStream(javaSocket), token);
                },
            };
            using var http = new System.Net.Http.HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
            using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
            if (headers is not null)
                foreach (var (k, v) in headers) req.Headers.TryAddWithoutValidation(k, v);
            using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            return await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        };
    }

    /// <summary>Java 套接字双工流包装：读走输入流、写走输出流（Mono.Android 把 java 流绑成托管 Stream），
    /// HttpClient 连接回调用；释放即关套接字。（与 WiFi 辅助路同款，端内各自持有一份。）</summary>
    private sealed class JavaSocketDuplexStream : System.IO.Stream
    {
        private readonly Java.Net.Socket _socket;
        private readonly System.IO.Stream _input;
        private readonly System.IO.Stream _output;

        public JavaSocketDuplexStream(Java.Net.Socket socket)
        {
            _socket = socket;
            _input = socket.InputStream ?? throw new InvalidOperationException("socket input stream unavailable");
            _output = socket.OutputStream ?? throw new InvalidOperationException("socket output stream unavailable");
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => _output.Flush();
        public override int Read(byte[] buffer, int offset, int count) => _input.Read(buffer, offset, count);
        public override void Write(byte[] buffer, int offset, int count) => _output.Write(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _input.Dispose(); } catch { /* 已断开 */ }
                try { _output.Dispose(); } catch { /* 已断开 */ }
                try { _socket.Close(); } catch { /* 已断开 */ }
            }
            base.Dispose(disposing);
        }
    }
}
