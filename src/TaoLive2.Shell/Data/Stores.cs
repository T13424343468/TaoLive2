using System.Text.Json;

namespace TaoLive2.Shell.Data;

/// <summary>
/// 收藏账本（2026-12-08 老板令「全部真实接入」：壳收藏与播放页收藏两套账合并）——
/// 与播放页同一 SharedPreferences「favorites」：ids=频道 ID 集（播放页收藏判定键），
/// order=逗号编号串（vc53 收藏先后顺次）。favorites.json 台名旧账一次性迁移后退役。
/// </summary>
public sealed class Favorites
{
    private const string Prefs = "favorites";
    private readonly Android.Content.ISharedPreferences _p;
    private List<int> _order = [];
    private readonly Func<int, string?> _idOf;   // 台号 → 频道 ID（播放页 ids 集合同步用）

    public Favorites(Android.Content.ISharedPreferences prefs, IReadOnlyList<Channel> channels, string legacyDir)
    {
        _p = prefs;
        _idOf = num => channels.FirstOrDefault(c => c.Num == num)?.Key;
        Restore(_p.GetString("order", null));
        MigrateLegacy(channels, legacyDir);
    }

    public IReadOnlyList<int> Order => _order;
    public bool IsFav(int num) => _order.Contains(num);

    public void Toggle(int num)
    {
        if (!_order.Remove(num)) _order.Add(num);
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

    /// <summary>favorites.json 台名旧账一次性迁移：台名归一匹配频道 → 编号入账，迁移后旧文件退役。</summary>
    private void MigrateLegacy(IReadOnlyList<Channel> channels, string legacyDir)
    {
        if (_p.GetBoolean("migrated", false)) return;
        try
        {
            var path = Path.Combine(legacyDir, "favorites.json");
            if (File.Exists(path))
            {
                var legacy = JsonSerializer.Deserialize<LegacyFile>(File.ReadAllText(path))?.Order ?? [];
                foreach (var name in legacy)
                {
                    var hit = channels.FirstOrDefault(c => Norm(c.Name) == Norm(name));
                    if (hit is not null && !_order.Contains(hit.Num)) _order.Add(hit.Num);
                }
                File.Move(path, path + ".migrated", overwrite: true);
            }
        }
        catch { /* 迁移失败不挡壳，下次启动重试 */ }
        Save();
        _p.Edit()!.PutBoolean("migrated", true)!.Apply();
    }

    private static string Norm(string s) => string.Concat([.. s.ToLowerInvariant().Where(char.IsLetterOrDigit)]);

    private void Restore(string? state)
    {
        _order = [];
        if (string.IsNullOrWhiteSpace(state)) return;
        foreach (var p in state.Split(',')) if (int.TryParse(p, out var n)) _order.Add(n);
    }

    private void Save()
    {
        try
        {
            var ids = new List<string>();
            foreach (var n in _order)
            {
                var id = _idOf(n);
                if (id is not null) ids.Add(id);
            }
            _p.Edit()!
                .PutString("order", string.Join(",", _order))!
                .PutStringSet("ids", ids)!
                .Apply();
        }
        catch { /* 存储异常不致壳崩溃，下次变更重试 */ }
    }

    private sealed class LegacyFile { public List<string> Order { get; set; } = []; }
}

/// <summary>当天节目单档（正式 EPG 口径：官方数据灌入；预约按档口 epoch 落账）。</summary>
public static class Epg
{
    public sealed class Item
    {
        public string Time { get; set; } = "";   // 开档 HH:mm
        public string End { get; set; } = "";    // 落档 HH:mm
        public string Name { get; set; } = "";
        public long StartEpoch { get; set; }     // 开档 Unix 秒（预约落账用）
        public long EndEpoch { get; set; }       // 落档 Unix 秒
        public string Range => $"{Time} – {End}";
        // 正播按当前时刻实时判定（2026-12-12 老板截图实锤：IsLive 在取单时算死存进缓存/落盘，
        // 16:50 进页还标着凌晨 01:44 的档——节目单当天只取一次，标记必须随看随算）
        public bool IsLiveNow()
        {
            long n = DateTimeOffset.Now.ToUnixTimeSeconds();
            return StartEpoch <= n && n < EndEpoch;
        }
        public bool Bookable => !IsLiveNow() && EndEpoch > DateTimeOffset.Now.ToUnixTimeSeconds(); // 未播且未过档可预约
    }

    /// <summary>官方节目单条目 → 壳层节目单档（正播由 IsLiveNow 随看随算；epoch 随档携带供预约落账）。</summary>
    public static List<Item> FromCntv(string channel, IReadOnlyList<CntvEpg.Entry> entries)
    {
        return [.. entries.Select(e => new Item
        {
            Time = e.Start.ToString("HH:mm"),
            End = e.End.ToString("HH:mm"),
            Name = e.Title,
            StartEpoch = new DateTimeOffset(e.Start).ToUnixTimeSeconds(),
            EndEpoch = new DateTimeOffset(e.End).ToUnixTimeSeconds(),
        })];
    }
}
