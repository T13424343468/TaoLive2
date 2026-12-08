using System;
using System.Threading;

namespace TaoLive.Catalog;

/// <summary>CDN 域名池轮取（老板 2026-12-08 令「每次请求在CDN域名池内抽取，保证每个请求域名都不同」）：
/// 取票与取片两条对外请求链共用一个轮取账——每次对外请求取下一个域名，相邻请求必不同，403 从根上避开。
/// 池内域名同票结构同签名路径（12-08 真机实锤互换可用），仅主机段不同。
/// UA 标随机（老板同日令）：每次对外请求现挑一个真实 UA，不落固定指纹。</summary>
public static class CdnHostPool
{
    /// <summary>池内域名（同票结构同签名路径，仅主机段不同；12-08 真机实锤）。</summary>
    public static readonly string[] Hosts =
    {
        "live-dtocnc-cdn.ysp.cctv.cn",
        "hlsliveali-cdn.ysp.cctv.cn",
    };

    private static int _idx;   // 轮取游标：首取落 Hosts[1]（hlsliveali，12-08 当前可用域名）

    /// <summary>轮取下一个域名：全局单账每请求一取，相邻请求必不同。</summary>
    public static string Next() => Hosts[Interlocked.Increment(ref _idx) % Hosts.Length];

    /// <summary>URL 主机在池内=轮取改写（每调一次轮一格，调用方只在对外请求沿调用）；
    /// 不在池内原样放行（非池域名不碰）。</summary>
    public static string Rewrite(string url)
    {
        if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out var u)) return url;
        if (Array.IndexOf(Hosts, u.Host) < 0) return url;
        return new UriBuilder(u) { Host = Next() }.Uri.ToString();
    }

    /// <summary>URL 主机换成指定池内域名（坏票反查账用：取片沿改写过的 URL 换回各池域名逐一试）。</summary>
    public static string? WithHost(string url, string host)
    {
        if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out var u)) return null;
        return new UriBuilder(u) { Host = host }.Uri.ToString();
    }

    // ---- UA 标随机（老板 2026-12-08 令）----

    /// <summary>真实 UA 池：主流手机/桌面浏览器与系统 WebView 指纹，随机挑不固定。</summary>
    private static readonly string[] Uas =
    {
        "Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Mobile/15E148 Safari/604.1",
        "Mozilla/5.0 (iPhone; CPU iPhone OS 16_6 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148",
        "Mozilla/5.0 (iPad; CPU OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Mobile/15E148 Safari/604.1",
        "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Mobile Safari/537.36",
        "Mozilla/5.0 (Linux; Android 13; SM-S9180) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0.0.0 Mobile Safari/537.36",
        "Mozilla/5.0 (Linux; Android 12; M2012K11AC) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Mobile Safari/537.36",
        "Mozilla/5.0 (Linux; Android 14; V2304A Build/UP1A.231005.01; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/126.0.0.0 Mobile Safari/537.36",
        "Mozilla/5.0 (Linux; Android 13; 2210132C Build/TP1A.220624.014; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/123.0.0.0 Mobile Safari/537.36",
        "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.4 Safari/605.1.15",
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36",
    };

    /// <summary>随机 UA：每次对外请求现挑一个（不落盘不固定，重启也不重样）。</summary>
    public static string RandomUa() => Uas[Random.Shared.Next(Uas.Length)];
}
