using System.Text.Json.Serialization;

namespace TaoLive2.Shell.Data;

/// <summary>频道分类标签（源码 ListTabs 口径：全部/收藏/央视/卫视/地方台/海外）。</summary>
public enum ChannelCat { Cctv, Cgtn, Special, Provincial, City, Overseas, NoSignal }

public sealed class Channel
{
    public int Num { get; set; }                 // 台号：整表顺序 1 起（源码 h.Num 口径）
    public string Key { get; set; } = "";        // 频道标识（有源台）
    public string Name { get; set; } = "";
    public string Quality { get; set; } = "fhd"; // 源路数口径：N路（壳层显示「N路」）
    public ChannelCat Cat { get; set; }
    public bool Dead { get; set; }               // 无信号台（4K/8K，分组置底）
    public string[] Sources { get; set; } = ["默认源"];
    [JsonIgnore] public string LiveText { get; set; } = ""; // 正播节目（EPG 灌入）
}

/// <summary>
/// 频道目录（原型 v3.3 数据一比一移植；正式目录待直播播放搬入时接 DbChannelCatalog）。
/// 归类规则：央视=CCTV 系；CGTN；专项=CCTV 开头专项台+CETV/国学；卫视=省台；地方台=城市台+自有源。
/// </summary>
public static class Catalog
{
    public static IReadOnlyList<Channel> Build()
    {
        var list = new List<Channel>();
        int num = 1;
        void Add(string name, ChannelCat cat, string key = "", string quality = "fhd", bool dead = false, string[]? sources = null)
        {
            list.Add(new Channel
            {
                Num = num++, Key = key, Name = name, Quality = quality, Cat = dead ? ChannelCat.NoSignal : cat,
                Dead = dead, Sources = sources ?? ["默认源"]
            });
        }
        // 央视（21）
        foreach (var (k, n) in new[] { ("cctv1", "CCTV-1 综合"), ("cctv2", "CCTV-2 财经"), ("cctv3", "CCTV-3 综艺"), ("cctv4", "CCTV-4 中文国际"), ("cctv5", "CCTV-5 体育"), ("cctv5plus", "CCTV-5+ 赛事"), ("cctv6", "CCTV-6 电影"), ("cctv7", "CCTV-7 国防军事"), ("cctv8", "CCTV-8 电视剧"), ("cctv9", "CCTV-9 纪录"), ("cctv10", "CCTV-10 科教"), ("cctv11", "CCTV-11 戏曲"), ("cctv12", "CCTV-12 社会与法"), ("cctv13", "CCTV-13 新闻"), ("cctv14", "CCTV-14 少儿"), ("cctv15", "CCTV-15 音乐"), ("cctv16", "CCTV-16 奥林匹克"), ("cctv164k", "CCTV16 4K"), ("cctv17", "CCTV-17 农业农村") })
                Add(n, ChannelCat.Cctv, k, sources: (k is "cctv1" or "cctv5" or "cctv5plus") ? ["电信主源", "联通备源"] : null);
        Add("CCTV-4K 超高清", ChannelCat.Cctv, "cctv4k", "4K", dead: true);
        Add("CCTV-8K 超高清", ChannelCat.Cctv, "cctv8k", "8K", dead: true);
        // CGTN（6）
        foreach (var n in new[] { "CGTN", "CGTN法语", "CGTN俄语", "CGTN阿拉伯语", "CGTN西班牙语", "CGTN纪录" })
                Add(n, ChannelCat.Cgtn);
        // 专项（6）
        foreach (var n in new[] { "CCTV风云剧场", "CCTV第一剧场", "CCTV怀旧剧场", "CETV1", "国学频道", "中国教育电视台CETV-4频道" })
                Add(n, ChannelCat.Special);
        // 省台/卫视（41）
        foreach (var n in new[] { "北京卫视", "江苏卫视", "东方卫视", "浙江卫视", "湖南卫视", "湖北卫视", "广东卫视", "广西卫视", "黑龙江卫视", "海南卫视", "重庆卫视", "深圳卫视", "四川卫视", "河南卫视", "东南卫视", "贵州卫视", "江西卫视", "辽宁卫视", "安徽卫视", "河北卫视", "山东卫视", "天津卫视", "吉林卫视", "陕西卫视", "宁夏卫视", "内蒙古卫视", "云南卫视", "山西卫视", "青海卫视", "西藏卫视", "新疆卫视", "钱江都市", "浙江经济生活", "浙江教科影视", "贵州公共", "影视文艺", "大众生活", "贵州-5", "科教健康", "贵州移动电视", "内蒙古蒙古语卫视" })
                Add(n, ChannelCat.Provincial);
        // 自有源/城市台（17）
        foreach (var n in new[] { "经济生活", "少儿频道", "文体娱乐", "农牧频道", "内蒙古蒙古语文化频道", "呼和浩特", "包头", "七台河新闻综合", "万荣综合", "上虞新闻综合", "东莞新闻综合", "乐至综合", "清河经济综艺", "烟台经济科技", "苏州社会经济", "东阳影视生活", "南宁影视娱乐", "哈尔滨影视", "西安直播间", "西安都市频道", "西安戏剧影视", "西安丝路频道" })
                Add(n, ChannelCat.City);
        return list;
    }

    /// <summary>页签过滤（源码 ListTabs.Filter 一比一：按分类标签过滤，不按表序索引）。</summary>
    public static IEnumerable<Channel> Filter(IReadOnlyList<Channel> all, string tab, ISet<string> favSet)
    {
        if (tab == "全部") return DeadLast(all);
        if (tab == "收藏") return DeadLast(all.Where(c => favSet.Contains(c.Name)).ToList());
        ChannelCat cat = tab switch
        {
            "央视" => ChannelCat.Cctv,
            "卫视" => ChannelCat.Provincial,
            "地方台" => ChannelCat.City,
            _ => ChannelCat.Overseas
        };
        if (tab == "央视") // 央视页签含 CGTN 与 CCTV 开头专项台缀后（源码口径）
                return DeadLast(all.Where(c => c.Cat == ChannelCat.Cctv || c.Cat == ChannelCat.Cgtn ||
                    (c.Cat == ChannelCat.Special && c.Name.StartsWith("CCTV"))).ToList());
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
