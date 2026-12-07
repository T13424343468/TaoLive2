using System.Text.Json;

namespace TaoLive2.Shell.Data;

/// <summary>
/// 收藏账本（源码 FavoriteStore 口径：JSON 持久化 + favoriteOrder 收藏先后顺次）。
/// </summary>
public sealed class Favorites
{
    private sealed class FavFile { public List<string> Order { get; set; } = []; }
    private readonly string _path;
    private List<string> _order = [];

    public Favorites(string dir)
    {
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "favorites.json");
        try { if (File.Exists(_path)) _order = JsonSerializer.Deserialize<FavFile>(File.ReadAllText(_path))?.Order ?? []; }
        catch { _order = []; }
    }

    public IReadOnlyList<string> Order => _order;
    public bool IsFav(string name) => _order.Contains(name);

    public void Toggle(string name)
    {
        if (!_order.Remove(name)) _order.Add(name);
        Save();
    }

    /// <summary>拖动排序落位（源码 vc146 口径）：收藏顺序表内从 from 移到 to，落位即持久化。</summary>
    public void Move(int from, int to)
    {
        if (from < 0 || from >= _order.Count || to < 0 || to >= _order.Count || from == to) return;
        var item = _order[from];
        _order.RemoveAt(from);
        _order.Insert(to, item);
        Save();
    }

    public void Save()
    {
        try { File.WriteAllText(_path, JsonSerializer.Serialize(new FavFile { Order = _order })); }
        catch { /* 存储异常不致壳崩溃，下次变更重试 */ }
    }
}

/// <summary>录制任务（壳层占位：四态齐全；调度引擎随直播播放搬入）。</summary>
public sealed class RecTask
{
    public string Name { get; set; } = "";
    public string Channel { get; set; } = "";
    public string State { get; set; } = "预约中"; // 预约中/录制中/已完成/已停止
    public string Detail { get; set; } = "";      // 第二行：台名 · 时段 · 码率/预计体积
    public int Progress { get; set; } = -1;       // 录制中进度条 0-100，-1 不显示
    public string Foot { get; set; } = "";        // 第三行：已录时长/剩余空间/失败原因
    public string Action { get; set; } = "";      // 行动钮文案（如「查看文件」），空=无
}

public static class TaskSeed
{
    /// <summary>四态齐全演示（原型口径：即将录制的任务置顶；失败原因逐字注明）。</summary>
    public static List<RecTask> Demo() =>
    [
        new() { Name = "多喜一家人第26集", Channel = "CCTV-1", State = "预约中", Detail = "CCTV-1 · 21:02-22:00 · 预计 13.8GB" },
        new() { Name = "2026国际足联U17世界杯- 1/4决赛（意大利队--巴西队）", Channel = "CCTV-5", State = "录制中", Detail = "CCTV-5 · 22:00-23:59 · 16Mbps", Progress = 55, Foot = "已录 55 分钟 · 剩余空间 21.3GB" },
        new() { Name = "新闻联播", Channel = "CCTV-1", State = "已完成", Detail = "CCTV-1 · 19:00-19:39 · 1.02GB", Action = "查看文件" },
        new() { Name = "天下足球", Channel = "CCTV-5", State = "已停止", Detail = "CCTV-5 · 18:30-19:30", Foot = "空间不足，已录 23 分钟" },
    ];
}

/// <summary>节目合集目录（壳层占位：目录管理与文件播放入口；文件系统随搬入接通）。</summary>
public sealed class Album
{
    public string Name { get; set; } = "";
    public int Files { get; set; }
    public string Size { get; set; } = "";
    public List<AlbumFile> FileList { get; set; } = [];
}

public sealed class AlbumFile
{
    public string Name { get; set; } = "";
    public string Meta { get; set; } = "";   // 台名 · 录制时间 · 时长 · 体积
    public bool Pending { get; set; }        // 待录制（预约档）
}

public static class AlbumSeed
{
    public static List<Album> Demo() =>
    [
        new()
        {
            Name = "U17世界杯", Files = 4, Size = "6.8GB",
            FileList =
            [
                new() { Name = "2026国际足联U17世界杯-1/4决赛 上半场.mp4", Meta = "CCTV-5 · 12-07 23:50 录制 · 1:42:18 · 2.1GB" },
                new() { Name = "2026国际足联U17世界杯-1/4决赛 下半场.mp4", Meta = "CCTV-5 · 12-08 01:36 录制 · 1:38:05 · 2.0GB" },
                new() { Name = "2026国际足联U17世界杯-1/4决赛 点球大战.mp4", Meta = "CCTV-5 · 12-08 03:14 录制 · 0:26:44 · 0.6GB" },
                new() { Name = "2026国际足联U17世界杯-1/4决赛 赛后集锦.mp4", Meta = "CCTV-5 · 12-08 03:41 录制 · 0:12:30 · 0.3GB" },
            ]
        },
        new()
        {
            Name = "多喜一家人", Files = 2, Size = "2.1GB",
            FileList =
            [
                new() { Name = "多喜一家人 第41集.mp4", Meta = "CCTV-1 · 12-07 19:00 录制 · 0:45:12 · 1.02GB" },
                new() { Name = "多喜一家人 第42集.mp4", Meta = "CCTV-1 · 12-08 19:00 预约 · 待录制", Pending = true },
            ]
        },
    ];
}

/// <summary>当天节目单（壳层占位：演示数据；正式 EPG 随直播播放搬入接通）。</summary>
public static class Epg
{
    public sealed class Item
    {
        public string Time { get; set; } = "";   // 开档 HH:mm
        public string End { get; set; } = "";    // 落档 HH:mm
        public string Name { get; set; } = "";
        public bool IsLive { get; set; }         // 正播档（连播表口径判定）
        public string Range => $"{Time} – {End}";
        public bool Bookable => string.CompareOrdinal(Time, "18:00") >= 0; // 晚间档可预约
    }

    /// <summary>当天节目单（演示口径：CCTV-1 用真实感数据，其余台用通用模板；正播按当前时刻判定）。</summary>
    public static List<Item> Demo(string channel)
    {
        List<Item> src;
        if (channel.StartsWith("CCTV-1"))
        {
            src =
            [
                new() { Time = "01:16", Name = "生活早参考-特别节目（生活圈）2026-336", End = "02:00", },
                new() { Time = "02:00", Name = "晚间新闻", End = "02:30", },
                new() { Time = "02:30", Name = "三餐四季-宣传片", End = "02:35", },
                new() { Time = "02:35", Name = "非遗里的中国-MV", End = "02:42", },
                new() { Time = "02:42", Name = "山水间的家（第五季）-3", End = "04:20", },
                new() { Time = "04:20", Name = "泱中华-历史文化街区1", End = "04:22", },
                new() { Time = "04:22", Name = "今日说法 2026-223", End = "04:52", },
                new() { Time = "04:52", Name = "新闻联播", End = "05:27", },
                new() { Time = "05:27", Name = "生活早参考 2026-337", End = "06:00", },
                new() { Time = "06:00", Name = "朝闻天下", End = "09:00", },
                new() { Time = "09:00", Name = "生活圈 2026-337", End = "10:00", },
                new() { Time = "10:00", Name = "天天饮食 2026-337", End = "10:30", },
                new() { Time = "10:30", Name = "经典剧场：父母爱情 12/42", End = "12:00", },
                new() { Time = "12:00", Name = "新闻30分", End = "12:35", },
                new() { Time = "12:35", Name = "三餐四季 2026-337", End = "13:30", },
                new() { Time = "13:30", Name = "一线 2026-337", End = "14:00", },
                new() { Time = "14:00", Name = "经典剧场：父母爱情 13/42", End = "15:30", },
                new() { Time = "15:30", Name = "动物世界 2026-337", End = "16:00", },
                new() { Time = "16:00", Name = "人类的大脑 3", End = "17:00", },
                new() { Time = "17:00", Name = "生财有道 2026-337", End = "17:30", },
                new() { Time = "17:30", Name = "舌尖上的中国（第一季）5", End = "18:00", },
                new() { Time = "18:00", Name = "共同关注", End = "19:00", },
                new() { Time = "19:00", Name = "新闻联播", End = "19:39", },
                new() { Time = "19:39", Name = "焦点访谈", End = "20:00", },
                new() { Time = "20:00", Name = "黄金档剧场：城中之城 21/38", End = "21:02", },
                new() { Time = "21:02", Name = "多喜一家人第26集", End = "22:00", },
                new() { Time = "22:00", Name = "晚间新闻", End = "22:30", },
                new() { Time = "22:30", Name = "国际时讯 2026-337", End = "23:00", },
                new() { Time = "23:00", Name = "24小时", End = "23:30", },
                new() { Time = "23:30", Name = "面对面 2026-337", End = "00:00", },
            ];
        }
        else
        {
            src =
            [
                new() { Time = "00:00", Name = "精选放映", End = "06:00", },
                new() { Time = "06:00", Name = "晨光报道", End = "08:00", },
                new() { Time = "08:00", Name = "生活早参考", End = "12:00", },
                new() { Time = "12:00", Name = "午间新闻", End = "14:00", },
                new() { Time = "14:00", Name = "经典剧场", End = "18:00", },
                new() { Time = "18:00", Name = "动画乐园", End = "19:00", },
                new() { Time = "19:00", Name = "黄金档剧场", End = "21:00", },
                new() { Time = "21:00", Name = "晚间专题", End = "23:00", },
                new() { Time = "23:00", Name = "夜线放映", End = "00:00", },
            ];
        }
        // 正播判定：当前时刻落在的档（演示口径；正式口径随搬入接 curProgram 连播表）
        var now = DateTime.Now;
        var cur = now.Hour * 60 + now.Minute;
        foreach (var it in src)
            if (ParseMin(it.Time) <= cur && cur < ParseMin(it.End))
                it.IsLive = true;
        return src;
    }

    private static int ParseMin(string hhmm)
    {
        var p = hhmm.Split(':');
        return int.Parse(p[0]) * 60 + int.Parse(p[1]);
    }

    /// <summary>官方节目单条目 → 壳层节目单档（正式 EPG 口径：正播按当前时刻判定）。</summary>
    public static List<Item> FromCntv(string channel, IReadOnlyList<CntvEpg.Entry> entries)
    {
        var now = DateTime.Now;
        return [.. entries.Select(e => new Item
        {
            Time = e.Start.ToString("HH:mm"),
            End = e.End.ToString("HH:mm"),
            Name = e.Title,
            IsLive = e.Start <= now && now < e.End,
        })];
    }
}
