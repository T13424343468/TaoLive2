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
        if (tab == "央视") // 央视页签=Cctv+Cgtn+CCTV 开头专项台（与播放页 ListTabs.Filter 逐字对齐：央视专版归央视）
                return DeadLast(all.Where(c => c.Cat == ChannelCat.Cctv || c.Cat == ChannelCat.Cgtn
                    || (c.Cat == ChannelCat.Special && c.Name.StartsWith("CCTV", StringComparison.OrdinalIgnoreCase))).ToList());
        if (tab == "海外") // 海外页签=Overseas+非 CCTV 专项台（与播放页口径一致：CCTV 开头的央视专版归央视；
            // 真海外台排最上、专项台缀后组间不混排——此前壳层把 CCTV 专版也算进海外=两边对不上）
                return DeadLast(all.Where(c => c.Cat == ChannelCat.Overseas)
                    .Concat(all.Where(c => c.Cat == ChannelCat.Special
                        && !c.Name.StartsWith("CCTV", StringComparison.OrdinalIgnoreCase))).ToList());
        if (tab == "地方台") // 地方台=城市台+自有源（与播放页 ListTabs.Filter 对齐：自有源映射已归 City，
                return DeadLast(all.Where(c => c.Cat == ChannelCat.City).ToList()); // 省台非卫视不再兜进地方台，两边列表一致）
        return DeadLast(all.Where(c => c.Cat == cat).ToList());
    }

    private static IEnumerable<Channel> DeadLast(IEnumerable<Channel> src)
    {
        var live = new List<Channel>(); var dead = new List<Channel>();
        foreach (var c in src) (c.Dead ? dead : live).Add(c);
        return live.Concat(dead);
    }
}
