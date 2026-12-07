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

    private void Save()
    {
        try { File.WriteAllText(_path, JsonSerializer.Serialize(new FavFile { Order = _order })); }
        catch { /* 存储异常不致壳崩溃，下次变更重试 */ }
    }
}

/// <summary>录制任务（壳层占位：预约中/录制中/已完成/已停止；调度引擎随直播播放搬入）。</summary>
public sealed class RecTask
{
    public string Name { get; set; } = "";
    public string Channel { get; set; } = "";
    public string State { get; set; } = "预约中"; // 预约中/录制中/已完成/已停止
    public string Detail { get; set; } = "";
}

public static class TaskSeed
{
    public static List<RecTask> Demo() =>
    [
        new() { Name = "新闻联播", Channel = "CCTV-1 综合", State = "录制中", Detail = "今天 19:00 · 最高码率 · 已录 12 分钟" },
        new() { Name = "国际足球赛场", Channel = "CCTV-5 体育", State = "预约中", Detail = "明天 19:30 · 先连后录事后裁剪" },
        new() { Name = "生活早参考", Channel = "CCTV-1 综合", State = "已完成", Detail = "今天 08:00 · 1.02GB · 已入合集" },
    ];
}

/// <summary>节目合集目录（壳层占位：目录管理与文件播放入口；文件系统随搬入接通）。</summary>
public sealed class Album
{
    public string Name { get; set; } = "";
    public int Files { get; set; }
    public string Size { get; set; } = "";
}

public static class AlbumSeed
{
    public static List<Album> Demo() =>
    [
        new() { Name = "U17世界杯", Files = 4, Size = "6.8GB" },
        new() { Name = "多喜一家人", Files = 2, Size = "2.1GB" },
    ];
}

/// <summary>当天节目单（壳层占位：演示数据；正式 EPG 随直播播放搬入接通）。</summary>
public static class Epg
{
    public sealed class Item { public string Time { get; set; } = ""; public string Name { get; set; } = ""; public string Range { get; set; } = ""; }

    public static List<Item> Demo(string channel)
    {
        if (!channel.StartsWith("CCTV-1")) return
        [
            new() { Time = "08:00", Name = "频道节目 · 演示数据", Range = "08:00 – 12:00" },
            new() { Time = "12:00", Name = "午间专题", Range = "12:00 – 14:00" },
            new() { Time = "19:30", Name = "黄金档剧场", Range = "19:30 – 21:00" },
        ];
        return
        [
            new() { Time = "01:16", Name = "生活早参考-特别节目（生活圈）2026-336", Range = "01:16 – 02:00" },
            new() { Time = "02:00", Name = "晚间新闻", Range = "02:00 – 02:30" },
            new() { Time = "02:30", Name = "三餐四季-宣传片", Range = "02:30 – 02:35" },
            new() { Time = "02:35", Name = "非遗里的中国-MV", Range = "02:35 – 02:42" },
            new() { Time = "02:42", Name = "山水间的家（第五季）-3", Range = "02:42 – 04:20" },
            new() { Time = "04:20", Name = "泱中华-历史文化街区1", Range = "04:20 – 04:22" },
            new() { Time = "04:22", Name = "今日说法 2026-223", Range = "04:22 – 04:52" },
            new() { Time = "04:52", Name = "新闻联播", Range = "04:52 – 05:27" },
        ];
    }
}
