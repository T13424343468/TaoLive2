using System.Collections.Concurrent;
using System.Text;

namespace TaoLive.Phone;

/// <summary>
/// 崩溃拦截网（2.0 自建，口径照 vc53）：任何未捕获异常先落日志再放行，崩溃原因可查可报。
/// 日志写在应用私有目录 taolive_crash.log；写入前 1MB 两代轮转封顶，绝不限时占满存储。
/// 主线程只入队（有界，满了丢新条），后台定时器每秒攒批一次写入——磁盘 IO 不占主线程；
/// 进程即死路径（未捕获异常处理器）走 RecordNow 同步落盘——进程来不及等批量。
/// </summary>
public static class CrashNet
{
    // 后台批量队列：有界，满了丢新条最省事（诊断日志可丢，绝不因日志积压拖死主线程/内存）
    private const int QueueCapacity = 512;
    private static readonly ConcurrentQueue<string> _pending = new();
    private static readonly System.Threading.Timer _flushTimer;
    private static int _flushing; // 单飞护栏：防上拍未落盘、下拍并发写
    private static int _count;    // 配额计数（vc73 审查清零 P2）：Count 检查与入队非原子会略超 512，改 Interlocked 原子配额
    private static readonly object _ioGate = new(); // 写盘互斥（vc73 审查清零 P2）：RecordNow 与后台 Flush 并发走同一文件，无共享锁会一条 IOException 被吞丢崩溃账

    static CrashNet()
    {
        _flushTimer = new System.Threading.Timer(_ => Flush(), null, 1000, 1000);
    }

    /// <summary>挂接未捕获异常：托管域 + Java 侧线程（含内核渲染线程）双入口，记日志后照常交系统，不吞异常。
    /// 老板令 2026-12-08「剪贴板没内容」实锤：GPU 驱动原生段错误不走托管处理器——
    /// 补两道无盲区取证（2026-12-08 一次性搞好令）：
    /// ①会话标记：启动落标记、正常退场清标记——异常退场（原生崩溃/被杀/卡死被系统处决）下次启动必现形，
    /// 报告=标记+崩溃台账尾，弹提示+落文件管理器可见目录（v25 老板令剪贴板通道撤除，两通道冗余）；
    /// ②SIGABRT 信号处理器：驱动 abort() 类崩溃当场落标记（SIGSEGV 不劫持——Mono 运行时拿它做
    /// 空引用快路径，劫持=每个空引用异常都变进程死亡，绝不能碰）。</summary>
    public static void Install()
    {
        // 2.0 壳挂入（2026-12-09 全量审查收口）：壳 OnCreate 与播放页 OnCreate 各装一次——
        // 未捕获异常处理器重复挂=每条崩溃记两遍，会话标记/补投跑两轮。进程级只装一次。
        if (_installed) return;
        _installed = true;
        Record($"[启动] TaoLive {VersionTag()} 进程启动——此行起日志归属该包（vc99 令：日志自证版本，杜绝新旧包混淆）");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var text = $"未捕获异常 {e.ExceptionObject}";
            RecordNow(text);
        };
        var next = Java.Lang.Thread.DefaultUncaughtExceptionHandler;
        if (next is not UncaughtCrashPeer)
            Java.Lang.Thread.DefaultUncaughtExceptionHandler = new UncaughtCrashPeer(next);
        InstallAbortWatch(); // 驱动 abort() 类崩溃当场落标记（SIGSEGV 不劫持，见类注释）
        DeliverPreviousCrashEvidence(); // 上次异常退场/原生崩溃报告补投（三通道）
        MarkSessionStart(); // 本轮会话标记（正常退场时清除）
    }

    private static bool _installed; // 进程级安装闸（2.0 壳挂入：壳+播放页双入口只装一次）

    /// <summary>正常退场清会话标记（OnDestroy 调用）：下次启动无标记=上轮正常，不误报。</summary>
    public static void MarkCleanExit()
    {
        try { File.Delete(SessionMarkerPath()); } catch { }
    }

    static string SessionMarkerPath() =>
        Path.Combine(global::Android.App.Application.Context!.FilesDir!.AbsolutePath!, "taolive_session.marker");

    /// <summary>原生崩溃标记文件路径（信号处理器只写这个小文件，尽力而为）。</summary>
    static string NativeCrashPath() =>
        Path.Combine(global::Android.App.Application.Context!.FilesDir!.AbsolutePath!, "taolive_native_crash.txt");

    static void MarkSessionStart()
    {
        try { File.WriteAllText(SessionMarkerPath(), $"会话开始 {DateTime.Now:yyyy-MM-dd HH:mm:ss} {VersionTag()}"); } catch { }
    }

    /// <summary>上次异常退场证据补投（三通道冗余，老板「一次性搞好不要盲区」令）：
    /// 会话标记仍在=上轮没走到正常退场（原生崩溃/进程被杀/卡死被系统处决）；
    /// 原生崩溃标记在=信号级死亡。报告=标记+崩溃台账尾（≤6KB）：
    /// ①剪贴板（系统级存储，进程死了内容仍在）②弹提示告知 ③文件管理器可见目录落盘。</summary>
    static void DeliverPreviousCrashEvidence()
    {
        try
        {
            var sessionMarker = SessionMarkerPath();
            var nativeMarker = NativeCrashPath();
            bool abnormalExit = File.Exists(sessionMarker);
            bool nativeCrash = File.Exists(nativeMarker);
            if (!abnormalExit && !nativeCrash) return;
            var markerText = nativeCrash ? File.ReadAllText(nativeMarker) : "上次会话异常退场（未走到正常退出：原生崩溃/进程被杀/卡死被系统处决）";
            if (abnormalExit) File.Delete(sessionMarker);
            if (nativeCrash) File.Delete(nativeMarker);
            var tail = string.Empty;
            try
            {
                var log = LogPath();
                if (File.Exists(log))
                {
                    using var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    var len = (int)Math.Min(fs.Length, 6 * 1024);
                    fs.Seek(-len, SeekOrigin.End);
                    var buf = new byte[len];
                    fs.ReadExactly(buf);
                    tail = Encoding.UTF8.GetString(buf);
                }
            }
            catch { } // 台账读不到只影响报告完整度
            var report = $"TaoLive {VersionTag()} 上次崩溃现场\n" +
                         $"{Android.OS.Build.Manufacturer} {Android.OS.Build.Model} Android {Android.OS.Build.VERSION.Release}\n" +
                         $"{markerText}\n---- 崩溃前台账（最后一步=死因线索）----\n{tail}";
            // v25 老板令 2026-12-08「自动复制剪切板去掉」：剪贴板通道撤除，报告只走提示+文件两通道
            // 通道①弹提示（主线程 Looper，Application.Context 不是 Activity 不能 RunOnUiThread）
            try
            {
                var h = new Android.OS.Handler(Android.OS.Looper.MainLooper!);
                h.Post(() =>
                {
                    try { Android.Widget.Toast.MakeText(global::Android.App.Application.Context!, "检测到上次异常退场，报告已存到 taolive_crash_report.txt", Android.Widget.ToastLength.Long)!.Show(); } catch { }
                });
            }
            catch { }
            // 通道②文件管理器可见目录（应用外部专属目录，无需权限）
            try
            {
                var ext = global::Android.App.Application.Context!.GetExternalFilesDir(null);
                if (ext is not null) File.WriteAllText(Path.Combine(ext.AbsolutePath!, "taolive_crash_report.txt"), report);
            }
            catch { }
            Record("[取证] 上次崩溃报告已投递：提示+外部文件（剪贴板通道已撤）");
        }
        catch { } // 兜底路径绝不抛
    }

    #region SIGABRT 信号抓捕（驱动 abort() 类崩溃；SIGSEGV 不劫持——Mono 空引用快路径，劫持=灾难）

    [System.Runtime.InteropServices.DllImport("libc", SetLastError = true)]
    static extern IntPtr signal(int signum, IntPtr handler);

    [System.Runtime.InteropServices.DllImport("libc")]
    static extern int raise(int sig);

    static SignalHandlerDelegate? _abortKeepAlive;
    delegate void SignalHandlerDelegate(int sig);

    const int Sigabrt = 6;

    /// <summary>装 SIGABRT 处理器：GPU 驱动/原生库 abort() 先落标记文件（尽力而为），再恢复默认照常死。
    /// 委托常驻防回收；处理器内只做小文件写入+重抛，不做任何复杂动作。</summary>
    static void InstallAbortWatch()
    {
        try
        {
            SignalHandlerDelegate d = s =>
            {
                try { File.WriteAllText(NativeCrashPath(), $"原生信号 {s}（SIGABRT 主动中止——驱动/原生库 abort）时刻={DateTime.Now:yyyy-MM-dd HH:mm:ss}"); } catch { }
                try
                {
                    signal(s, IntPtr.Zero); // 恢复默认处理
                    raise(s); // 照常死，不让进程带病续命
                }
                catch { }
            };
            _abortKeepAlive = d;
            var ptr = System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(d);
            signal(Sigabrt, ptr);
        }
        catch { } // 信号安装失败不挡启动（个别 ROM 限制）
    }

    #endregion

    /// <summary>包版本标识（vc99 令：崩溃日志面板标题与启动行均带，真机截图一眼分清新旧包）。</summary>
    public static string VersionTag()
    {
        try
        {
            var ctx = global::Android.App.Application.Context!;
#pragma warning disable CA1422, CS0612, CS0619
            var pkg = ctx.PackageManager!.GetPackageInfo(ctx.PackageName!, 0)!;
            // vc165 修（vc99 令落实补刀）：外部版本号冻结 1.0 后光印 v1.0 分不清新旧包——补 vc 内部号
            return $"v{pkg.VersionName}(vc{pkg.VersionCode})";
#pragma warning restore CA1422, CS0612, CS0619
        }
        catch { return "v?"; }
    }

    /// <summary>记录一条异常（异常对象版）。主线程只入队，磁盘 IO 交给后台批量拍。</summary>
    public static void Record(Exception ex) => Record(ex.ToString());

    /// <summary>记录一条异常（文本版）。主线程只入队，磁盘 IO 交给后台批量拍。
    /// vc95 诊断：同步镜像一条到系统日志（Log.Info，tag=taolive）——云端测试 logcat 直出，
    /// 台账文件拉取时机受限时（Case A 拉到空账）链路卡点仍可从 logcat 取证。</summary>
    public static void Record(string text)
    {
        try { Android.Util.Log.Info("taolive", text.Length > 512 ? text[..512] : text); } catch { }
        if (text.StartsWith("[Aura]", StringComparison.Ordinal) || text.StartsWith("[取证]", StringComparison.Ordinal))
        {
            // 图形路径关键点（真机取证批 2026-12-08）：同步落盘——批量拍有 1 秒窗口，
            // GPU 驱动秒崩时台账还没落盘就死，取证点必须当场写死
            try { WriteAndRotate($"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}\n\n"); } catch { }
            return;
        }
        // 台账首笔同步落盘（Run#56 云测实锤 2026-12-09：首拍窗口内写盘失败=启动行丢失，
        // 启动后无后续落账点时台账文件整段缺失，统计页/崩溃页全空）——文件尚不存在时直接写死，
        // 台账从第一条 Record 起必在；文件已在则照旧走批量拍
        if (!File.Exists(LogPath()))
        {
            try { if (WriteAndRotate($"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}\n\n")) return; }
            catch { }
        }
        try { Enqueue($"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}\n\n"); }
        catch { }
    }

    /// <summary>同步落盘（不走批量队列）——仅供进程即死的兜底路径（未捕获异常处理器）使用。</summary>
    public static void RecordNow(string text)
    {
        try { WriteAndRotate($"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}\n\n"); }
        catch { }
    }

    /// <summary>入队（有界：满了丢新条，保队列稳定不膨胀）。
    /// vc73 审查清零 P2：配额走 Interlocked 原子计数——原「先查 Count 再入队」两步非原子，
    /// 并发下会略超 512（不致命，但口径应精确）。</summary>
    static void Enqueue(string line)
    {
        if (Interlocked.Increment(ref _count) > QueueCapacity)
        {
            Interlocked.Decrement(ref _count); // 超配额：计数回滚，丢新条
            return;
        }
        _pending.Enqueue(line);
    }

    /// <summary>后台批量落盘（每秒一拍，单飞护栏防并发写；≤32KB/拍防单拍过长占住 IO）。
    /// Run#56 云测实锤（2026-12-09）：出队后写盘失败整拍静默丢账，启动后无后续落账点时
    /// 台账文件整段缺失（统计页/崩溃页全空）——落盘失败整拍退回队列下拍再试。</summary>
    static void Flush()
    {
        if (_pending.IsEmpty) return;
        if (Interlocked.Exchange(ref _flushing, 1) == 1) return; // 上拍未完成：留到下拍
        try
        {
            var batch = new StringBuilder();
            while (_pending.TryDequeue(out var line))
            {
                Interlocked.Decrement(ref _count); // vc73：与 Enqueue 配额计数配对，出队即减
                batch.Append(line);
                if (batch.Length >= 32 * 1024) break; // 单拍封顶，剩余下拍继续
            }
            if (batch.Length == 0) return;
            if (!WriteAndRotate(batch.ToString()))
                Enqueue(batch.ToString()); // 落盘失败：整拍退回，下拍重试（有界队列满了才丢）
        }
        catch { }
        finally { Interlocked.Exchange(ref _flushing, 0); }
    }

    /// <summary>写入前按轮转策略收敛历史日志（1MB 两代封顶 + 只保留当天，过期自动清——老板令 2026-12-03），
    /// 再追加本次内容。返回是否落盘成功（Flush 依此退回重试）。
    /// vc73 审查清零 P2：轮转与追加同一把 _ioGate 互斥——RecordNow（进程即死兜底）与后台
    /// Flush 并发走到这里，无共享锁时 File.AppendAllText 会抛 IOException，旧空吞=丢一条崩溃账；
    /// 落在 _ioGate 后互斥串行，IOException 概率归零，仍兜 catch（失败落 Console.Error 不空吞、不抛）。</summary>
    static bool WriteAndRotate(string line)
    {
        var path = LogPath();
        try
        {
            lock (_ioGate)
            {
                PurgeStaleLocked(path); // 过期清理：只保留当天（跨天首笔写入时顺手清，无额外线程）
                if (File.Exists(path) && new FileInfo(path).Length >= 1024 * 1024)
                {
                    var bak = path + ".1";
                    if (File.Exists(bak)) File.Delete(bak);
                    File.Move(path, bak);
                }
                File.AppendAllText(path, line);
            }
            return true;
        }
        catch (Exception ex)
        {
            // 轮转/追加失败：落 Console.Error 不空吞（三.2），崩溃兜底路径仍不能抛
            try { Console.Error.WriteLine($"[CrashNet] write failed: {ex.Message}"); } catch { }
            return false;
        }
    }

    /// <summary>过期日志清理（老板令 2026-12-03「只保留当天的，过期自动清」）：日志文件最后写入
    /// 时刻不是当天即删（含 .1 备代）。调用方须持 _ioGate；清理失败不抛（兜 Console.Error），
    /// 不挡本次写入。每天首笔日志触发一次，之后当天内文件时间戳恒为当天零开销。</summary>
    static void PurgeStaleLocked(string path)
    {
        try
        {
            foreach (var f in new[] { path, path + ".1" })
            {
                if (!File.Exists(f)) continue;
                var last = File.GetLastWriteTime(f);
                if (last.Date == DateTime.Now.Date) continue;
                File.Delete(f); // 过期：非当天即删（备代更旧，同样清）
            }
        }
        catch (Exception ex)
        {
            try { Console.Error.WriteLine($"[CrashNet] purge failed: {ex.Message}"); } catch { }
        }
    }

    static string LogPath() =>
        Path.Combine(global::Android.App.Application.Context!.FilesDir!.AbsolutePath!, "taolive_crash.log");
}

/// <summary>
/// Java 侧未捕获异常挂接：任何线程（含内核渲染线程）抛出的异常，先记日志，
/// 再交给系统默认处理器照常弹错，不吞异常。
/// </summary>
public class UncaughtCrashPeer : Java.Lang.Object, Java.Lang.Thread.IUncaughtExceptionHandler
{
    private readonly Java.Lang.Thread.IUncaughtExceptionHandler? _next;

    public UncaughtCrashPeer(Java.Lang.Thread.IUncaughtExceptionHandler? next)
    {
        _next = next;
    }

    public void UncaughtException(Java.Lang.Thread thread, Java.Lang.Throwable ex) // 契约按绑定非空签名；方法内仍安全处理
    {
        if (thread is null || ex is null) return; // 崩溃兜底路径参数缺失：只保证不转发，异常照常由系统处理
        var text = $"未捕获异常 线程={thread.Name} {ex}";
        CrashNet.RecordNow(text); // 进程即死：同步落盘，等不到批量拍
        _next?.UncaughtException(thread, ex);
    }
}
