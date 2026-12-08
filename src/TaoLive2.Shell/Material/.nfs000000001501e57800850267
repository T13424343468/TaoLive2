using Android.Content;

namespace TaoLive2.Shell.Material;

/// <summary>
/// 界面尺寸换算（2026-12-08 老板令「所有界面及其元素尺寸不能写死，应该按照设备屏幕尺寸换算，请参考源码实现」）：
/// 参考常规版 UiScale vc117 全元素比例换算令——所有界面元素（文字/间距/盒子/图标/圆角）统一按屏幕比例换算，
/// 短边像素对 390 基准：ScreenScale = 短边px / (390 × 密度)。纯分辨率比例，密度不进比例项。
/// 390dp 宽设备=1.0 原值直出；更窄/更宽的设备全元素等比跟随，防写死兼容性问题。
/// 首启装载一次（OnCreate 调 EnsureLoaded），整个生命周期用内存这份。
/// </summary>
public static class UiScale
{
    /// <summary>基准短边（dp）：常规版 vc117 口径 390。</summary>
    public const float DesignShortSideDp = 390f;

    /// <summary>屏幕比例项：短边px/(390×首启密度)。390dp 宽=1.0；装载前回落 1.0（装载后全元素跟屏）。</summary>
    public static float ScreenScale { get; private set; } = 1f;

    /// <summary>首启装载（整个生命周期只此一次）：短边像素取宽高较小者（竖屏手机=宽）。</summary>
    public static void EnsureLoaded(Context c)
    {
        var dm = c.Resources!.DisplayMetrics!;
        int shortPx = Math.Min(dm.WidthPixels, dm.HeightPixels);
        if (shortPx > 0 && dm.Density > 0f)
            ScreenScale = shortPx / (DesignShortSideDp * dm.Density);
    }

    /// <summary>裸 sp 字号随屏缩放：文字与间距同一套比例（vc117 统一口径）。</summary>
    public static float Sp(float v) => v * ScreenScale;
}
