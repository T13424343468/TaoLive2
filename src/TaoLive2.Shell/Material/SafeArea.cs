using Android.App;
using Android.Views;

namespace TaoLive2.Shell.Material;

/// <summary>
/// 顶部操作栏/孔区避让（2026-12-09 老板真机令「页面元素不避开状态栏孔区」收口）：
/// 算法整体移植常规版（taolive-src vc113/vc117/vc156/vc157 口径）——
/// 边到边绘制 + 挖孔 ShortEdges；顶距=挖孔/状态栏上沿最大值+8dp 呼吸边（SafeTopInset 口径）；
/// 底距=导航栏/挖孔底部+8dp（贴底弹层口径）；左右=挖孔左右+2dp（vc157「挖孔+2dp」统一口径）。
/// 实时监听 insets 重算由壳 MainActivity 的 SafeInsetListener 承担，值未变不调 SetPadding
/// （requestLayout 断根，零闪烁，vc156 纪律）。
/// </summary>
public static class SafeArea
{
    /// <summary>顶距（px）：挖孔/状态栏上沿最大值 + 8dp 呼吸边；API&lt;30 无 insets 口径返回 0（状态栏着色旧世界，内容不顶入）。</summary>
    public static int TopInsetPx(Activity a, WindowInsets ins)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30)) return 0;
        var cut = ins.GetInsets(WindowInsets.Type.DisplayCutout());
        var status = ins.GetInsets(WindowInsets.Type.StatusBars());
        return Math.Max(cut.Top, status.Top) + Px(a, 8);
    }

    /// <summary>底距（px）：导航栏/挖孔底部最大值 + 8dp 呼吸边（贴底弹层/页脚口径）。</summary>
    public static int BottomInsetPx(Activity a, WindowInsets ins)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30)) return 0;
        var cut = ins.GetInsets(WindowInsets.Type.DisplayCutout());
        var nav = ins.GetInsets(WindowInsets.Type.NavigationBars());
        return Math.Max(nav.Bottom, cut.Bottom) + Px(a, 8);
    }

    /// <summary>左右挖孔安全边（px，未含呼吸边；调用侧统一 +2dp）。</summary>
    public static (int Left, int Right) EdgeInsetPx(WindowInsets ins)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30)) return (0, 0);
        var cut = ins.GetInsets(WindowInsets.Type.DisplayCutout());
        return (cut.Left, cut.Right);
    }

    /// <summary>dp→px（UiScale 屏幕比例项进算，与全元素同一套换算）。</summary>
    public static int Px(Activity a, float dp) => (int)Math.Ceiling(InkGlass.Dp(a, dp));
}
