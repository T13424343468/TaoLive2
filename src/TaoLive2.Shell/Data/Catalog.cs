using System.Text.Json.Serialization;
using TaoLive.App;

namespace TaoLive2.Shell.Data;

/// <summary>频道分类标签（源码 ListTabs 口径：全部/收藏/央视/卫视/地方台/海外）。</summary>
public enum ChannelCat { Cctv, Cgtn, Special, Provincial, City, Overseas, NoSignal }

public sealed class Channel
{
    public int Num { get; set; }                 // 台号：整表顺序 1 起（库灌快照铁序锚定）
    public string Key { get; set; } = "";        // 频道标识（c_cctv1 等，与播放页收藏账同键）
    public string Name { get; set; } = "";
    public string Quality { get; set; } = "fhd"; // 源路数口径：N路（壳层显示「N路」）
    public ChannelCat Cat { get; set; }
    public bool Dead { get; set; }               // 无信号台（快照内无端点台，分组置底）
    public string[] Sources { get; set; } = ["默认源"];
    [JsonIgnore] public string LiveText { get; set; } = ""; // 正播节目（EPG 灌入）
}

/// <summary>
/// 频道目录（2026-12-08 老板令「全部真实接入」：壳 96 台静态表退役，统一走 DbChannelCatalog 快照——
/// 库灌快照优先，库未就绪回落静态表兜底，与播放页同一份频道账）。页签过滤保留源码 ListTabs 口径。
/// </summary>
public static class Catalog
{
    /// <summary>底层分类 → 壳层页签分类（自有源归地方台，源码口径）。</summary>
    private static ChannelCat CatOf(TaoLive.Model.ChannelCategory c) => c switch
    {
        TaoLive.Model.ChannelCategory.Cctv => ChannelCat.Cctv,
        TaoLive.Model.ChannelCategory.Cgtn => ChannelCat.Cgtn,
        TaoLive.Model.ChannelCategory.Special => ChannelCat.Special,
        TaoLive.Model.ChannelCategory.Provincial => ChannelCat.Provincial,
        TaoLive.Model.ChannelCategory.City => ChannelCat.City,
        TaoLive.Model.ChannelCategory.Overseas => ChannelCat.Overseas,
        _ => ChannelCat.City,
    };

    public static IReadOnlyList<Channel> Build()
    {
        var snap = DbChannelCatalog.Snapshot;
        var list = new List<Channel>(snap.Count);
        foreach (var c in snap)
        {
            if (string.IsNullOrWhiteSpace(c.Name)) continue;
            list.Add(new Channel
            {
                Num = c.Number,
                Key = c.Id,
                Name = c.Name,
                Cat = CatOf(c.Category),
                Dead = c.SourceEndpoints.Count == 0,
                Sources = c.SourceEndpoints.Count > 0
                    ? [.. c.SourceEndpoints.Select(e => e.Label is { Length: > 0 } ? e.Label : $"线路 {e.Weight}")]
                    : [],
            });
        }
        return list;
    }

    /// <summary>页签过滤（源码 ListTabs.Filter 一比一：按分类标签过滤，不按表序索引）。</summary>
    public static IEnumerable<Channel> Filter(IReadOnlyList<Channel> all, string tab, ISet<int> favSet)
    {
        if (tab == "全部") return DeadLast(all);
        if (tab == "收藏") return DeadLast(all.Where(c => favSet.Contains(c.Num)).ToList());
        ChannelCat cat = tab switch
        {
            "央视" => ChannelCat.Cctv,
            "卫视" => ChannelCat.Provincial,
            "地方台" => ChannelCat.City,
            _ => ChannelCat.Overseas
        };
        if (tab == "央视") // 央视页签=Cctv+Cgtn（常规版 2026-12-03 老板令口径：专项台全部归海外，不再按 CCTV 前缀拆）
                return DeadLast(all.Where(c => c.Cat == ChannelCat.Cctv || c.Cat == ChannelCat.Cgtn).ToList());
        if (tab == "海外") // 海外页签=Overseas+Special（常规版口径「海外可以加，专项也放进海外」：
            // 专项台 CETV1/BBC One/NHK World/百视通 全部落此——此前只认 Overseas，专项台落空=主页海外空）
                return DeadLast(all.Where(c => c.Cat == ChannelCat.Overseas || c.Cat == ChannelCat.Special).ToList());
        if (tab == "地方台") // 地方台含自有源（经济生活等）
                return DeadLast(all.Where(c => c.Cat == ChannelCat.City ||
                    (c.Cat == ChannelCat.Provincial && !c.Name.EndsWith("卫视"))).ToList());
        return DeadLast(all.Where(c => c.Cat == cat).ToList());
    }

    private static IEnumerable<Channel> DeadLast(IEnumerable<Channel> src)
    {
        var live = new List<Channel>(); var dead = new List<Channel>();
        foreach (var c in src) (c.Dead ? dead : live).Add(c);
        return live.Concat(dead);
    }
}
