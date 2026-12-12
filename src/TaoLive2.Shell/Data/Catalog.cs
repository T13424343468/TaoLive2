using System.Text.Json.Serialization;
using TaoLive.App;

namespace TaoLive2.Shell.Data;

/// <summary>频道分类标签（老板 2026-12-12 令：真实分类四类——全部/收藏/央视/卫视/海外/地方）。</summary>
public enum ChannelCat { Cctv, Satellite, Overseas, Local, NoSignal }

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
    /// <summary>底层分类 → 壳层页签分类（真实分类一一对应；自有源归地方）。</summary>
    private static ChannelCat CatOf(TaoLive.Model.ChannelCategory c) => c switch
    {
        TaoLive.Model.ChannelCategory.Cctv => ChannelCat.Cctv,
        TaoLive.Model.ChannelCategory.Satellite => ChannelCat.Satellite,
        TaoLive.Model.ChannelCategory.Overseas => ChannelCat.Overseas,
        _ => ChannelCat.Local,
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
            "卫视" => ChannelCat.Satellite,
            "地方" => ChannelCat.Local,
            _ => ChannelCat.Overseas
        };
        if (tab == "央视") // 央视页签=Cctv（真实分类一一对应：CGTN/教育台已在底层归央视）
                return DeadLast(all.Where(c => c.Cat == ChannelCat.Cctv).ToList());
        if (tab == "海外") // 海外页签=Overseas（真实分类一一对应，与播放页口径一致）
                return DeadLast(all.Where(c => c.Cat == ChannelCat.Overseas).ToList());
        if (tab == "地方") // 地方=Local（底层 CatOf 已把自有源归地方，两边列表一致）
                return DeadLast(all.Where(c => c.Cat == ChannelCat.Local).ToList());
        return DeadLast(all.Where(c => c.Cat == cat).ToList());
    }

    private static IEnumerable<Channel> DeadLast(IEnumerable<Channel> src)
    {
        var live = new List<Channel>(); var dead = new List<Channel>();
        foreach (var c in src) (c.Dead ? dead : live).Add(c);
        return live.Concat(dead);
    }
}
