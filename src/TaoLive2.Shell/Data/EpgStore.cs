using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TaoLive2.Shell.Data;

/// <summary>节目单当天持久化账（12-11 老板令「当天只用取一次，持久化，只保留当天」）：
/// 官方节目单按 台名+日期 落盘（FilesDir/epg/当天目录/），当天内进程重启不再打接口；
/// 只保留当天目录，跨天首次访问清旧。内存账（MainActivity._epgCache）照旧先行，落盘兜进程死亡。</summary>
public static class EpgStore
{
    private static bool _pruned; // 清旧每进程只跑一次（跨天场景由进程重启兜底）

    private static string DayDir(string dayKey) =>
        Path.Combine(Application.Context.FilesDir!.AbsolutePath, "epg", dayKey);

    /// <summary>读当天账：内存未中再查盘；文件名=台名哈希（台名可含文件系统非法字符）。</summary>
    public static List<Epg.Item>? Load(string channel, string dayKey)
    {
        PruneOldDays(dayKey);
        try
        {
            var f = FileFor(channel, dayKey);
            if (!File.Exists(f)) return null;
            return JsonSerializer.Deserialize<List<Epg.Item>>(File.ReadAllText(f));
        }
        catch { return null; }
    }

    /// <summary>写当天账：落盘失败不挡内存账（对齐是打磨不是功能口径，异常吞掉不外溢）。</summary>
    public static void Save(string channel, string dayKey, List<Epg.Item> items)
    {
        PruneOldDays(dayKey);
        try
        {
            var f = FileFor(channel, dayKey);
            Directory.CreateDirectory(DayDir(dayKey));
            File.WriteAllText(f, JsonSerializer.Serialize(items));
        }
        catch { /* 落盘失败退内存账 */ }
    }

    private static string FileFor(string channel, string dayKey) =>
        Path.Combine(DayDir(dayKey), Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(channel)))[..24] + ".json");

    /// <summary>只保留当天：epg 根下非当天目录整目录清掉（12-11 老板令「只保留当天」）。</summary>
    private static void PruneOldDays(string today)
    {
        if (_pruned) return;
        _pruned = true;
        try
        {
            var root = Path.Combine(Application.Context.FilesDir!.AbsolutePath, "epg");
            if (!Directory.Exists(root)) return;
            foreach (var d in Directory.GetDirectories(root, "*", SearchOption.TopDirectoryOnly))
                if (Path.GetFileName(d) != today) Directory.Delete(d, recursive: true);
        }
        catch { /* 清旧失败不挡当天账 */ }
    }
}
