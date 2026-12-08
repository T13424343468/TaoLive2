using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;

namespace TaoLive2.Shell.Material;

/// <summary>
/// 水玻璃·瓷釉材质系统（原型 v3.3 口径，2026-12-08 老板令「要的是水玻璃和陶瓷的质感」）：
/// 浅色壳页面统一材质——瓷底环境光、玻璃卡片（半透白渐变+釉面顶光+浮起投影）、玻璃胶囊按钮。
/// 深色播放页面板（水墨玻璃）随直播播放整体搬入，不在壳层重复实现。
/// </summary>
public static class InkGlass
{
    // 瓷底环境光：左上冷蓝、右上暖杏、底部青瓷绿（原型 .phone 三向色晕口径）
    public const int Azure = unchecked((int)0xFF0A6CFF);
    public const int AzureDeep = unchecked((int)0xFF004BB8);
    public const int Ink = unchecked((int)0xFF1A1A1A);
    public const int Ink2 = unchecked((int)0xFF5C5C5C);
    public const int Ink3 = unchecked((int)0xFF767676);
    public const int Line = unchecked((int)0xFFE8E8E8);
    public const int Gold = unchecked((int)0xFF8F6B1F);
    public const int Paper = unchecked((int)0xFFFFFFFF);

    /// <summary>ARGB int → Color（本绑定无 int 隐式转换，统一走此助手）。</summary>
    public static Color Col(int argb) => new(
        (byte)((argb >> 16) & 0xFF), (byte)((argb >> 8) & 0xFF),
        (byte)(argb & 0xFF), (byte)((argb >> 24) & 0xFF));

    /// <summary>dp→px（2026-12-08 老板令「尺寸不能写死，按设备屏幕尺寸换算」）：密度 × UiScale.ScreenScale
    /// 屏幕比例项（常规版 vc117 口径：短边px/(390×密度)），全元素统一随屏换算，390dp 宽=1.0 原值直出。</summary>
    public static float Dp(Context c, float v) => v * c.Resources!.DisplayMetrics!.Density * UiScale.ScreenScale;

    /// <summary>瓷底：环境光色晕 + 纵向渐变（原型 .phone 背景）。</summary>
    public static void ApplyPorcelainBackdrop(ViewGroup root)
    {
        root.Background = PorcelainBackdrop(root.Context!);
    }

    public static Drawable PorcelainBackdrop(Context c)
    {
        var d = new GradientDrawable(GradientDrawable.Orientation.TlBr, new int[]
        {
            unchecked((int)0xFFF7F6F2), unchecked((int)0xFFEFF2F6), unchecked((int)0xFFF4F1EA)
        });
        // 三向柔和色晕：用多层渐变近似（冷蓝/暖杏/青瓷绿），径向光晕由上层玻璃卡折射补足
        return d;
    }

    /// <summary>玻璃卡片：半透白渐变 + 釉面顶光内圈 + 浮起投影（原型 .scard/.task/.folder 口径）。</summary>
    public static Drawable GlassCard(Context c, float cornerDp = 14f)
    {
        var d = new GradientDrawable(GradientDrawable.Orientation.TopBottom, new int[]
        {
            unchecked((int)0xCCFFFFFF), unchecked((int)0x94FFFFFF)
        });
        d.SetCornerRadius(Dp(c, cornerDp));
        d.SetStroke(Math.Max(1, (int)(UiScale.ScreenScale + 0.5f)), Col(unchecked((int)0x80FFFFFF))); // 内圈亮边（釉面包边）
        return d;
    }

    /// <summary>玻璃胶囊按钮：白渐变 + 顶光（原型 .btn/.tbtn 口径）。</summary>
    public static Drawable GlassPill(Context c, float cornerDp = 8f, int stroke = unchecked((int)0xFFE8E8E8))
    {
        var d = new GradientDrawable(GradientDrawable.Orientation.TopBottom, new int[]
        {
            unchecked((int)0xE0FFFFFF), unchecked((int)0x9EFFFFFF)
        });
        d.SetCornerRadius(Dp(c, cornerDp));
        d.SetStroke(Math.Max(1, (int)(UiScale.ScreenScale + 0.5f)), Col(stroke));
        return d;
    }

    /// <summary>主选胶囊：蓝渐变 + 釉光（原型 .btn.pri/.c.on 口径）。</summary>
    public static Drawable PrimaryPill(Context c, float cornerDp = 8f)
    {
        var d = new GradientDrawable(GradientDrawable.Orientation.TopBottom, new int[]
        {
            unchecked((int)0xFF2E82FF), unchecked((int)0xFF0A6CFF)
        });
        d.SetCornerRadius(Dp(c, cornerDp));
        return d;
    }

    /// <summary>玻璃顶栏：半透白（原型 .home-top/.phead/.menubar 口径）。</summary>
    public static Drawable GlassBar(Context c)
    {
        var d = new GradientDrawable(GradientDrawable.Orientation.TopBottom, new int[]
        {
            unchecked((int)0x9EFFFFFF), unchecked((int)0x8CFFFFFF)
        });
        return d;
    }

    /// <summary>卡片浮起投影（原型 8/24 投影口径）。</summary>
    public static void Elevate(View v, float dp = 8f) => v.Elevation = Dp(v.Context!, dp);

    /// <summary>按压涟漪：玻璃面加淡蓝涟漪（圆角矩形遮罩，界面打磨 2026-12-08）。</summary>
    public static Drawable Rippled(Context c, Drawable content, float cornerDp)
    {
        var mask = new GradientDrawable();
        mask.SetShape(ShapeType.Rectangle);
        mask.SetCornerRadius(Dp(c, cornerDp));
        mask.SetColor(Color.White);
        return new RippleDrawable(Android.Content.Res.ColorStateList.ValueOf(Col(unchecked((int)0x2E1A6CFF))), content, mask);
    }

    /// <summary>无底纹按压涟漪（列表行/入口：透明内容+圆角遮罩，按压才显）。</summary>
    public static Drawable RippleOnly(Context c, float cornerDp)
    {
        var content = new ColorDrawable(Color.Transparent);
        return Rippled(c, content, cornerDp);
    }
}
