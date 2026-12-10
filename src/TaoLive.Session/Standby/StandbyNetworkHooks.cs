namespace TaoLive.Session.Standby;

using TaoLive.Contracts;

/// <summary>
/// 双网抢水端壳钩子（老板 12-10 深夜口述令 6/7/11/12＋12-11 增补）：端壳在组合根注入第二网
/// 绑定抓取器、放行闸与第二取票口，会话层据此建双网抢水路（同源主网/第二网各一路）。
/// - 未注入（测试/单网端/电脑端）=无第二网，会话层行为完全不变（单网 cap 走 IDecoderCapacity，
///   单源台不建池，既有口径）；
/// - 手机端：蜂窝绑定抓取器＋两层闸（授权总闸 CellularMasterEnabled＋7 秒闸 GateWaterMs，
///   令 11，起播期无读数放行）；
/// - 电视端：WiFi 绑定抓取器＋常驻放行（以太＋WiFi 不受 7 秒闸限，令 12；TV 无 CellularAssist）。
/// </summary>
public sealed class StandbyNetworkHooks
{
    /// <summary>端壳注入口（组合根沿置一次；null=无第二网，旧口径）。会话层建会话时经此取钩子。</summary>
    public static Func<StandbyNetworkHooks?>? Provider { get; set; }

    /// <summary>第二网抓取器工厂（令 6「双网各自独立重连」）：net1 路经此拿第二网绑定抓取器
    /// （同源同网各连各的，哪张网断了重连哪张）。</summary>
    public Func<SourceInfo, SegmentFetcher>? SecondNetFetcherFactory { get; set; }

    /// <summary>第二网放行闸（令 11/12）：参数=主路水位毫秒（起播期无读数为 null）；false=收第二网路。
    /// 默认 false（未接线=不放行，双网不参与）。</summary>
    public Func<long?, bool> SecondNetAllowed { get; set; } = _ => false;

    /// <summary>第二网取票口（令 7「双网各自取票，每路一张票不共用，防盗链绑 IP」）：
    /// net1 票种源经此取本网卡票；null=net1 票种源不起路。</summary>
    public Func<SourceInfo, int, CancellationToken, Task<string?>>? SecondNetTicketResolver { get; set; }
}
