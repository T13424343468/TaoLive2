using Android.Graphics;

namespace TaoLive2.Shell.Data;

/// <summary>
/// 台标资源加载（2026-12-08 老板令「台标素材」）：LogoMap 命中的台加载真实 PNG（随包零网络依赖），
/// 映射外返回 -1 由界面降级首字占位（源码 v4 ChannelLogo 口径）。资源 Id 与解码位图均进程级缓存。
/// </summary>
public static class ChannelLogos
{
    private static readonly Dictionary<string, int> _idCache = new();
    private static readonly Dictionary<string, Bitmap?> _bmpCache = new();
    private static Android.Content.Res.Resources _res = default!;
    private static string _pkg = "";

    public static void Init(Android.Content.Context ctx)
    {
        _res = ctx.Resources!;
        _pkg = ctx.PackageName!;
    }

    /// <summary>台名 → drawable 资源 Id；映射外 -1。</summary>
    public static int Id(string channelName)
    {
        if (LogoMap.ResourceName(channelName) is not { } res) return -1;
        if (_idCache.TryGetValue(res, out var id)) return id;
        id = _res!.GetIdentifier(res, "drawable", _pkg);
        _idCache[res] = id;
        return id;
    }

    /// <summary>台名 → 解码位图；映射外/解码失败 null。</summary>
    public static Bitmap? Bitmap(string channelName)
    {
        int id = Id(channelName);
        if (id <= 0) return null;
        var key = id.ToString();
        if (_bmpCache.TryGetValue(key, out var bmp)) return bmp;
        try { bmp = BitmapFactory.DecodeResource(_res, id); }
        catch { bmp = null; }
        _bmpCache[key] = bmp;
        return bmp;
    }
}
