using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace TaoLive2.Shell.Data;

/// <summary>
/// 央视网官方节目单（源码 CntvEpgClient 一比一移植，2026-12-08 老板令「正式 EPG」补齐）：
/// api.cntv.cn/epg/epginfo，壳层台名/台号 → 央视网台号映射；映射外/失败/无数据返回 null，
/// 界面回落演示数据不硬造（源码口径）。响应形如 {&lt;c&gt;:{program:[{t=节目名, st/et=epoch 秒}]}}。
/// </summary>
public static class CntvEpg
{
    public sealed record Entry(string Title, DateTime Start, DateTime End);

    /// <summary>央视网台号映射（源码 CntvIds 同源）：cctv* 直映；省卫视拼音台号；映射外 = 官方无数据。</summary>
    private static readonly Dictionary<string, string> CntvIds = new()
    {
        ["cctv1"] = "cctv1", ["cctv2"] = "cctv2", ["cctv3"] = "cctv3", ["cctv4"] = "cctv4",
        ["cctv5"] = "cctv5", ["cctv5plus"] = "cctv5plus", ["cctv6"] = "cctv6", ["cctv7"] = "cctv7",
        ["cctv8"] = "cctv8", ["cctv9"] = "cctv9", ["cctv10"] = "cctv10", ["cctv11"] = "cctv11",
        ["cctv12"] = "cctv12", ["cctv13"] = "cctv13", ["cctv14"] = "cctv14", ["cctv15"] = "cctv15",
        ["cctv16"] = "cctv16", ["cctv17"] = "cctv17", ["cctv4k"] = "cctv4k", ["cctv8k"] = "cctv8k",
        ["江苏卫视"] = "jiangsu", ["东方卫视"] = "dongfang", ["浙江卫视"] = "zhejiang",
        ["湖南卫视"] = "hunan", ["湖北卫视"] = "hubei", ["广东卫视"] = "guangdong",
        ["广西卫视"] = "guangxi", ["黑龙江卫视"] = "heilongjiang", ["重庆卫视"] = "chongqing",
        ["深圳卫视"] = "shenzhen", ["四川卫视"] = "sichuan", ["河南卫视"] = "henan",
        ["贵州卫视"] = "guizhou", ["江西卫视"] = "jiangxi", ["辽宁卫视"] = "liaoning",
        ["安徽卫视"] = "anhui", ["河北卫视"] = "hebei", ["山东卫视"] = "shandong",
        ["天津卫视"] = "tianjin", ["吉林卫视"] = "jilin", ["宁夏卫视"] = "ningxia",
        ["内蒙古卫视"] = "neimenggu", ["云南卫视"] = "yunnan", ["青海卫视"] = "qinghai",
        ["西藏卫视"] = "xizang", ["新疆卫视"] = "xinjiang",
        // 北京/海南/东南（福建）/陕西/山西/CGTN/专项/地方台：官方接口无数据，不硬造（源码口径）
    };

    private const string UrlFmt = "https://api.cntv.cn/epg/epginfo?serviceId=tvcctv&c={0}&d={1}";

    /// <summary>壳层频道 → 央视网台号；键归一（库灌 ID c_cctv1 剥前缀；cctv5p 补全）后查表，映射外 null。</summary>
    public static string? CntvId(Channel ch)
    {
        var key = ch.Key;
        if (key.StartsWith("c_")) key = key[2..];
        if (key == "cctv5p") key = "cctv5plus";
        return key.Length > 0 && CntvIds.TryGetValue(key, out var byKey) ? byKey
             : CntvIds.TryGetValue(ch.Name, out var byName) ? byName
             : null;
    }

    private const string LogTag = "CntvEpg";

    /// <summary>拉取指定台今日节目单（当天全档）；映射外/失败/无数据 null。成败均留日志供云测取证。</summary>
    public static List<Entry>? Fetch(string cntvId)
    {
        var day = DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var url = string.Format(UrlFmt, cntvId, day);
        try
        {
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(6) };
            var body = http.GetStringAsync(url).ConfigureAwait(false).GetAwaiter().GetResult();
            var list = Parse(body, cntvId, DateTime.Now);
            Android.Util.Log.Info(LogTag, $"fetch ok {cntvId} entries={list?.Count ?? 0} bytes={body.Length}");
            return list;
        }
        catch (System.Exception ex)
        {
            Android.Util.Log.Warn(LogTag, $"fetch fail {cntvId} url={url} {ex.GetType().Name}: {ex.Message}");
            return null; // 失败静默：EPG 缺失不影响壳
        }
    }

    /// <summary>解析（源码 ParseWithKey 同口径）：响应形如 {&lt;台号&gt;:{program:[…]}}，按台号键取节点，开播时间排序返回全天档。</summary>
    public static List<Entry>? Parse(string body, string cntvId, DateTime now)
    {
        try
        {
            using var root = JsonDocument.Parse(body);
            if (!root.RootElement.TryGetProperty(cntvId, out var node)) return null;
            if (!node.TryGetProperty("program", out var program) || program.ValueKind != JsonValueKind.Array) return null;
            var entries = new List<Entry>();
            foreach (var e in program.EnumerateArray())
            {
                if (!e.TryGetProperty("t", out var tEl) || tEl.ValueKind != JsonValueKind.String) continue;
                if (!e.TryGetProperty("st", out var stEl) || !e.TryGetProperty("et", out var etEl)) continue;
                if (!stEl.TryGetInt64(out var st) || !etEl.TryGetInt64(out var et)) continue;
                if (et <= st) continue;
                entries.Add(new Entry(tEl.GetString()!,
                    DateTimeOffset.FromUnixTimeSeconds(st).LocalDateTime,
                    DateTimeOffset.FromUnixTimeSeconds(et).LocalDateTime));
            }
            entries.Sort((a, b) => a.Start.CompareTo(b.Start));
            return entries.Count == 0 ? null : entries;
        }
        catch
        {
            return null;
        }
    }
}
