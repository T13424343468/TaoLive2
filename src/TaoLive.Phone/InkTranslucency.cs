using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Widget;

namespace TaoLive.Phone;

/// <summary>
/// 全局透明化视觉基线（vc53 完整版整套搬运；v1.0.8 第15项，用户 23:25 拍板）：
/// - 所有焦点/确认选中效果按透明做——效果层=低透明度细边框+极淡底色，绝不复用旧实色高亮；
/// - 面板/列表底色同样极淡（播放画面可见），越透明越好；
/// - 底线：低配电视上肉眼可辨，不因过度透明看不见焦点；
/// - 统一一套参数，覆盖频道列表、分类树、设置面板、收藏排序、FlashInfo，与水墨主题一致。
/// vc53 增补（v1.0.9 第③项）：亮度自适应（暗房底色加深一档）、信息条/亮牌/当前台高亮独立档。
/// </summary>
public static class InkTranslucency
{
    // 水墨底色（与主题一致，只调透明度）
    public const byte InkR = 0x2B, InkG = 0x33, InkB = 0x3B;
    public const byte PaperR = 0xF7, PaperG = 0xF5, PaperB = 0xEE; // 效果层浅色（细边框/极淡底）
    // 强调色（水墨 Accent #8A5C3D）：当前台高亮底、可读性兜底共用
    public const byte AccentR = 0x8A, AccentG = 0x5C, AccentB = 0x3D;

    // —— 双主题账（2026-12-09 老板令「播放页也要都跟着统一，不要外面是白的里面是黑的」）：
    // 与壳层 InkGlass 同读一份偏好（taolive_prefs/shell_dark），播放页建树时装载；
    // 深色=原水墨深底白字（原样），浅色=瓷釉浅底黑字（与壳浅色同语言）。
    private static bool _dark = true;

    /// <summary>当前是否深色主题（水墨深底白字）。</summary>
    public static bool IsDark => _dark;

    /// <summary>主题装载（播放页 OnCreate 先于建树调用）：与壳层同读一份偏好。</summary>
    public static void LoadTheme(Context c) =>
        _dark = c.GetSharedPreferences("taolive_prefs", FileCreationMode.Private)!.GetBoolean("shell_dark", false);

    // 主题随动基色：深色=水墨（原值），浅色=瓷釉（与壳层浅色同源）
    public static byte PanelR => _dark ? InkR : (byte)0xF7;
    public static byte PanelG => _dark ? InkG : (byte)0xF6;
    public static byte PanelB => _dark ? InkB : (byte)0xF2;
    public static byte StrokeR => _dark ? PaperR : (byte)0x1A; // 细边框/描边：深色纸白、浅色墨黑
    public static byte StrokeG => _dark ? PaperG : (byte)0x1A;
    public static byte StrokeB => _dark ? PaperB : (byte)0x1A;

    /// <summary>面板/列表底色透明度：vc119 老板令（真机「透出太强」）76→208——压深保文字干净。
    /// 2026-12-09 高透实验（120）老板纠偏令收回：「不是让你改底板颜色，白色为主，按看得清去改」
    /// ——底板回 208 实验前口径，可读性走字色与强调色，不再动底板。</summary>
    public const int PanelAlpha = 208;

    /// <summary>播放页控制条底色透明度（2026-12-09 老板令「播放页透明度还是不够高」）：全局面板 208 偏实
    /// 压画面，播放页单独开高透档 120——白底 RGB 不变（「白色为主」），只降透明度透出画面；
    /// 文字可读性由可读性阴影兜底（「按看得清去改」），暗屏低亮度仍走 Boost 加深一档。</summary>
    public const int PlayerBarAlpha = 120;

    /// <summary>进阶调优页底色：加深一档，不跟画面亮度走（vc41 口径；vc119 老板令 232 压深保可读）。</summary>
    public const int PanelDeepAlpha = 232;

    /// <summary>焦点/确认效果层底色透明度：v1.0.9 第③项加深（40→64），高亮更醒目。</summary>
    public const int FocusFillAlpha = 64;

    /// <summary>焦点细边框透明度：v1.0.9 第③项加深（104→160），低配电视肉眼清晰可辨。</summary>
    public const int FocusStrokeAlpha = 160;

    /// <summary>FlashInfo/信息条底色透明度：#66 老板令 2026-11-15 起改按系统亮度连续自适应——
    /// 原固定 200 过闷；亮屏（亮画面上白字需深底托住）取 152、暗房取 88 高透，中间线性插值，
    /// 文字清晰由可读性阴影兜底。范围钳制 64–200。</summary>
    public const int InfoAlphaBright = 152;
    public const int InfoAlphaDark = 88;

    /// <summary>起播亮牌底色透明度（vc119 口径 216，2026-12-09 高透实验收回）。</summary>
    public const int LoadingAlpha = 216;

    /// <summary>当前台高亮底色透明度：v1.0.9 第③项新增，强调色半透明底，一眼认出正在看的台。</summary>
    public const int CurrentFillAlpha = 76;

    /// <summary>次要文字色：v1.0.9 第③项提亮（原 #7C8894 偏灰看不清）。双主题随动：深色浅灰蓝、浅色墨灰。</summary>
    public static string TextSecondary => _dark ? "#D8E2EC" : "#5C5C5C";

    // —— 辅色/强调色看得清账（2026-12-09 老板令「白色为主，强调色辅色可以改，按照看得清去改」）：
    // 底板不动（白为主），辅色按白底对比度加深、深底提亮，双主题各取可读档。

    /// <summary>收藏星/当前源强调金：深色亮金（深底醒目），浅色加深（白底 #F0C563 对比不足看不清）。</summary>
    public static string StarColor => _dark ? "#F0C563" : "#A87B1F";

    /// <summary>健康点检测中/未探灰：深色浅灰、浅色加深（白底浅灰点看不清）。</summary>
    public static string DotIdleColor => _dark ? "#B5C4D0" : "#7A8794";

    /// <summary>日志时间戳灰：浅色加深保白底可读。</summary>
    public static string LogTimestampColor => _dark ? "#8A97A5" : "#6B7683";

    /// <summary>日志级别色（信息/警告/错误）：浅色换深档（白底原浅蓝/浅金/浅橙看不清）。</summary>
    public static string LogLevelInfo => _dark ? "#5E9EDE" : "#3D6E9E";
    public static string LogLevelWarn => _dark ? "#C9A86A" : "#8A6D3B";
    public static string LogLevelError => _dark ? "#E07856" : "#B04A2E";

    /// <summary>分隔线/线框底色（原 #3A444D 直配收口）：深色墨灰、浅色浅灰（与壳层 Line 同源）。</summary>
    public static string LineColor => _dark ? "#3A444D" : "#E8E8E8";

    /// <summary>输入提示文字色（原 #8894A0 直配收口）。</summary>
    public static string HintColor => _dark ? "#8894A0" : "#999999";

    /// <summary>缩略图/占位底色（原 #3A4750 直配收口）。</summary>
    public static string PlaceholderColor => _dark ? "#3A4750" : "#D5DAE1";

    /// <summary>纸色文字（原 #F7F5EE 直配收口）：深色纸白、浅色墨黑。</summary>
    public static string PaperToken => _dark ? "#F7F5EE" : "#1A1A1A";

    /// <summary>纸色 20% 透明胶囊底（原 #33D8E2EC 直配收口）：浅色改墨色 20%。</summary>
    public static string PaperPillBg => _dark ? "#33D8E2EC" : "#331A1A1A";

    /// <summary>开关轨道关色（原 #3A444D 直配收口）：与壳层 GlassSwitch 同口径。</summary>
    public static string SwitchOffColor => _dark ? "#3A444D" : "#D5DAE1";

    /// <summary>播放页根底色（原 #2B333B 直配收口）：深色水墨深底、浅色瓷釉浅底（与壳层瓷底同源）。</summary>
    public static string RootBackdrop => _dark ? "#2B333B" : "#F7F6F2";

    // ── 瓷釉令牌（2026-12-02 老板拍板：手机+TV 界面元素瓷釉质感，与排源同包交付）──
    // 瓷釉管「边和体积」（暗包边+沉投影+极轻釉面高光），透明管「底色透多少光」，两维度可叠加；
    // 底色透明度原样保留，全走语义令牌，纯静态图层不用实时模糊。
    /// <summary>暗包边色：墨色再深一档（釉口压边）。</summary>
    public const byte GlazeEdgeR = 0x14, GlazeEdgeG = 0x1A, GlazeEdgeB = 0x20;

    /// <summary>暗包边透明度。</summary>
    public const int GlazeEdgeAlpha = 150;

    /// <summary>釉面高光峰值透明度（极轻，只给有底元素；全透明皮不加，避免画面蒙白雾）。</summary>
    public const int GlazeGlossAlpha = 14;

    /// <summary>瓷釉皮：暗包边一圈 + 极轻釉面高光，叠在内层皮外；内层底色与透明度原样保留。
    /// 圆角半径按像素给（与内层皮同口径）；gloss=false 用于全透明皮（无底无体积，只包边）。</summary>
    public static Drawable Porcelainify(Drawable inner, float cornerRadiusPx, bool gloss = true)
    {
        float r = Math.Max(1f, cornerRadiusPx);
        var edge = new GradientDrawable();
        edge.SetShape(ShapeType.Rectangle);
        edge.SetColor(Color.Argb(GlazeEdgeAlpha, GlazeEdgeR, GlazeEdgeG, GlazeEdgeB));
        edge.SetCornerRadius(r + UiScale.Px(1));
        var layers = gloss
            ? new Drawable[] { edge, inner, GlossLayer(r) }
            : new Drawable[] { edge, inner };
        var ld = new LayerDrawable(layers);
        int inset = Math.Max(1, UiScale.Px(1)); // 内层缩进，露出暗包边一圈
        ld.SetLayerInset(1, inset, inset, inset, inset);
        if (gloss) ld.SetLayerInset(2, inset, inset, inset, inset);
        return ld;
    }

    /// <summary>瓷釉皮（贴底面板专用）：底部两角自长圆角的同构暗包边——圆角数组逐角 +1px，
    /// 与 PanelBgWithBottomCorner 同构；gloss=false 用于全透明皮。</summary>
    public static Drawable Porcelainify(Drawable inner, float[] cornerRadiiPx, bool gloss = true)
    {
        var edge = new GradientDrawable();
        edge.SetShape(ShapeType.Rectangle);
        edge.SetColor(Color.Argb(GlazeEdgeAlpha, GlazeEdgeR, GlazeEdgeG, GlazeEdgeB));
        var edgeRadii = new float[cornerRadiiPx.Length];
        for (int i = 0; i < cornerRadiiPx.Length; i++) edgeRadii[i] = cornerRadiiPx[i] + UiScale.Px(1);
        edge.SetCornerRadii(edgeRadii);
        var layers = gloss
            ? new Drawable[] { edge, inner, GlossLayer(0f, cornerRadiiPx) }
            : new Drawable[] { edge, inner };
        var ld = new LayerDrawable(layers);
        int inset = Math.Max(1, UiScale.Px(1));
        ld.SetLayerInset(1, inset, inset, inset, inset);
        if (gloss) ld.SetLayerInset(2, inset, inset, inset, inset);
        return ld;
    }

    /// <summary>釉面高光层：顶部极轻白渐变→透明（静态渐变，非实时模糊）。</summary>
    private static GradientDrawable GlossLayer(float cornerRadiusPx, float[]? cornerRadiiPx = null)
    {
        var gl = new GradientDrawable(GradientDrawable.Orientation.TopBottom,
            new int[] { Color.Argb(GlazeGlossAlpha, 255, 255, 255), Color.Transparent });
        gl.SetShape(ShapeType.Rectangle);
        if (cornerRadiiPx != null) gl.SetCornerRadii(cornerRadiiPx);
        else gl.SetCornerRadius(Math.Max(0f, cornerRadiusPx));
        return gl;
    }

    /// <summary>亮度自适应（v1.0.9 第③项）：系统亮度 ≤ 30% 视为夜间/暗房，底色再加深一档。</summary>
    public static bool IsLowBrightness(Context ctx)
    {
        try
        {
            var v = global::Android.Provider.Settings.System.GetInt(ctx.ContentResolver,
                global::Android.Provider.Settings.System.ScreenBrightness, 128);
            return v >= 0 && v <= 77; // 系统亮度 0-255，≤30% 视为低光
        }
        catch { return false; }
    }

    private static int Boost(Context ctx, int alpha) =>
        _dark && IsLowBrightness(ctx) ? System.Math.Min(255, alpha + 32) : alpha;

    /// <summary>自适应面板/列表底色：暗屏时加深一档，文字更容易看清。</summary>
    public static Color PanelColor(Context ctx) =>
        Color.Argb(Boost(ctx, PanelAlpha), PanelR, PanelG, PanelB);

    /// <summary>进阶调优页底色：固定加深一档，不跟画面亮度走（vc41 口径）。</summary>
    public static Color PanelColorDeep(Context ctx) => Color.Argb(PanelDeepAlpha, PanelR, PanelG, PanelB);

    /// <summary>vc119 丝滑过渡令：贴底面板背景——同 PanelColor 底色，底部两角自长圆角（半径=系统圆角），
    /// 弧线贴合屏幕角落；内容不再整体上移避让，圆角处由背景顺过去。
    /// 瓷釉令（2026-12-02）：外包暗包边一圈+顶部釉面高光，底色透明度原样保留。
    /// 2026-12-09 老板令「播放页透明度还是不够高」：可选 alphaOverride——播放页控制条传 PlayerBarAlpha
    /// 高透档，其余调用不传维持全局面板口径。</summary>
    public static Android.Graphics.Drawables.Drawable PanelBgWithBottomCorner(Context ctx, int bottomRadiusPx, int? alphaOverride = null)
    {
        var d = new Android.Graphics.Drawables.GradientDrawable();
        d.SetColor(Color.Argb(Boost(ctx, alphaOverride ?? PanelAlpha), PanelR, PanelG, PanelB));
        d.SetCornerRadii(new float[] { 0f, 0f, 0f, 0f, bottomRadiusPx, bottomRadiusPx, bottomRadiusPx, bottomRadiusPx });
        return Porcelainify(d, new float[] { 0f, 0f, 0f, 0f, bottomRadiusPx, bottomRadiusPx, bottomRadiusPx, bottomRadiusPx });
    }

    /// <summary>近实色水墨面板底（手机版整改令 2026-11-27；2026-12-09 高透实验收回回 232）：
    /// 抽屉/设置面板近实色，浅色主题=白为主，文字可读性由令牌字色兜底。</summary>
    public static Color PanelSolidColor(Context ctx) => Color.Argb(232, PanelR, PanelG, PanelB);

    /// <summary>#66 提示底自适应透明度：按系统亮度 0–255 连续插值——亮屏取 InfoAlphaBright（亮画面上
    /// 白字需深底托住），暗房取 InfoAlphaDark（高透），中间线性过渡；钳制 64–200。</summary>
    private static int HintAlphaFor(Context ctx)
    {
        int bright = 128;
        try { bright = global::Android.Provider.Settings.System.GetInt(ctx.ContentResolver,
            global::Android.Provider.Settings.System.ScreenBrightness, 128); } catch { }
        float t = Math.Clamp(bright / 255f, 0f, 1f);
        return Math.Clamp((int)(InfoAlphaDark + (InfoAlphaBright - InfoAlphaDark) * t + 0.5f), 64, 200);
    }

    /// <summary>自适应信息条底色：#66 起改高透+按系统亮度连续自适应（亮屏深托字、暗房高透），文字由可读性阴影兜底。</summary>
    public static Color InfoColor(Context ctx) => Color.Argb(HintAlphaFor(ctx), PanelR, PanelG, PanelB);

    /// <summary>vc116 提示胶囊皮（界面元素统一皮口径）：全透明填充 + 胶囊描边（纸白 FocusStrokeAlpha），
    /// 去水墨实底——提示条不再自带深底，可读性由文字投影兜底。每次亮条重取。
    /// 瓷釉令（2026-12-02）：外圈暗包边一圈（无底无体积，不加釉光防画面蒙白雾）。</summary>
    public static Android.Graphics.Drawables.Drawable PillBackground(Context ctx)
    {
        var d = new GradientDrawable(GradientDrawable.Orientation.LeftRight, new int[] { 0, 0 });
        d.SetColor(Color.Transparent);
        d.SetStroke(Math.Max(1, UiScale.Px(1)), Color.Argb(FocusStrokeAlpha, StrokeR, StrokeG, StrokeB)); // vc134 统一换算令：细线也跟档（基准≈1px 观感不变）
        d.SetCornerRadius(999f); // 胶囊
        return Porcelainify(d, 999f, gloss: false);
    }

    /// <summary>提示胶囊皮（vc132 老板令「圆角弧度不用那么大」）：指定圆角半径（dp）的胶囊描边——
    /// 横屏竖放胶囊收小弧度用；传大值即全胶囊形。
    /// vc134 统一换算令（2026-11-28 老板拍板「统一」）：圆角改走 UiScale.Dp 统一口径——
    /// 原 cornerDp×Density 少乘字号档，切字号档圆角不跟；并入后与间距/文字同一套比例。</summary>
    public static Android.Graphics.Drawables.Drawable PillBackground(Context ctx, float cornerDp)
    {
        // 瓷釉令：按指定圆角重取内层胶囊（避免在带包边的 LayerDrawable 上改圆角），外包边同构
        var inner = new GradientDrawable(GradientDrawable.Orientation.LeftRight, new int[] { 0, 0 });
        inner.SetColor(Color.Transparent);
        inner.SetStroke(Math.Max(1, UiScale.Px(1)), Color.Argb(FocusStrokeAlpha, StrokeR, StrokeG, StrokeB));
        inner.SetCornerRadius(UiScale.Dp(cornerDp));
        return Porcelainify(inner, UiScale.Dp(cornerDp), gloss: false);
    }

    /// <summary>vc116 界面元素统一线框皮：全透明填充 + 圆角方形描边（纸白，透明度入参）——
    /// 控制条按钮/页头 ⟳✕ 钮/筛选框统一用皮；按压态传高透明度即强描边版。
    /// 瓷釉令（2026-12-02）：外圈暗包边一圈（无底无体积，不加釉光防画面蒙白雾）。</summary>
    public static Android.Graphics.Drawables.Drawable OutlineBox(Context ctx, float cornerDp, int strokeAlpha)
    {
        var d = new GradientDrawable(GradientDrawable.Orientation.LeftRight, new int[] { 0, 0 });
        d.SetColor(Color.Transparent);
        d.SetCornerRadius(UiScale.Dp(cornerDp)); // vc134 统一换算令：与胶囊皮同口径，补齐字号档
        d.SetStroke(Math.Max(1, UiScale.Px(1)), Color.Argb(strokeAlpha, StrokeR, StrokeG, StrokeB));
        return Porcelainify(d, UiScale.Dp(cornerDp), gloss: false);
    }

    /// <summary>信息条完整皮：自适应水墨底 + 纸白细边框圆角（同 FocusDrawable 效果层同构），
    /// #66 风格统一口径——画面上的提示与面板/焦点效果同一套水墨语言。每次亮条重取，亮度变化即生效。
    /// 瓷釉令（2026-12-02）：外圈暗包边+顶部釉面高光，水墨底透明度原样保留。</summary>
    public static Android.Graphics.Drawables.Drawable HintBackground(Context ctx)
    {
        var d = new GradientDrawable(GradientDrawable.Orientation.LeftRight, new int[] { 0, 0 });
        d.SetColor(InfoColor(ctx));
        d.SetStroke(Math.Max(1, UiScale.Px(1)), Color.Argb(FocusStrokeAlpha, StrokeR, StrokeG, StrokeB));
        d.SetCornerRadius(UiScale.Dp(3)); // vc134 统一换算令：原 8 裸像素≈3dp，改走统一口径随档缩放，观感不变
        return Porcelainify(d, UiScale.Dp(3));
    }

    /// <summary>自适应亮牌底色：暗屏时加深一档。</summary>
    public static Color LoadingColor(Context ctx) => Color.Argb(Boost(ctx, LoadingAlpha), PanelR, PanelG, PanelB);

    /// <summary>换台遮罩底色：固定不透明水墨深底（真机反馈批#2 修 2026-11-15，vc53「铺干净底色遮住旧内容」
    /// SwitchRevealPolicy 口径）——亮牌底 216 仍透旧画面，盖不住 GPU 残留；遮罩盖底不跟亮度走。</summary>
    public static Color SwitchVeilColor() => Color.Argb(255, PanelR, PanelG, PanelB);

    /// <summary>当前台高亮底色：强调色半透明底，一眼认出正在看的台，暗屏时略加深。</summary>
    public static Color CurrentRowFill(Context ctx) =>
        Color.Argb(Boost(ctx, CurrentFillAlpha), AccentR, AccentG, AccentB);

    /// <summary>主文字色（v1.0.9 第③项「亮度自适应」）：暗屏（夜间/暗房）自动提到纯白。</summary>
    public static Color TextPrimary(Context ctx) =>
        !_dark ? Color.Argb(255, 0x1A, 0x1A, 0x1A)
            : IsLowBrightness(ctx) ? Color.White : Color.Argb(255, PaperR, PaperG, PaperB);

    /// <summary>可读性兜底：文字加深色投影，亮暗底上都清晰（标准 TextView API，全机型可用）。</summary>
    public static void ApplyReadabilityShadow(TextView tv) =>
        tv.SetShadowLayer(2f, 0, 1f, Color.Argb(180, 0x1A, 0x1F, 0x24));

    /// <summary>焦点/确认效果层：极淡底 + 细边框圆角（统一一套，面板行/按钮全局复用）。</summary>
    public static GradientDrawable FocusDrawable()
    {
        var d = new GradientDrawable(GradientDrawable.Orientation.LeftRight, new int[] { 0, 0 });
        d.SetColor(Color.Argb(FocusFillAlpha, StrokeR, StrokeG, StrokeB));
        d.SetStroke(Math.Max(1, UiScale.Px(1)), Color.Argb(FocusStrokeAlpha, StrokeR, StrokeG, StrokeB));
        d.SetCornerRadius(UiScale.Dp(3)); // vc134 统一换算令：原 8 裸像素≈3dp，改走统一口径随档缩放，观感不变
        return d;
    }

    /// <summary>危险项/改动项聚焦效果层：朱砂细边框+朱砂极淡底（同 FocusDrawable 同构换色）。</summary>
    public static GradientDrawable AccentFocusDrawable()
    {
        var d = new GradientDrawable(GradientDrawable.Orientation.LeftRight, new int[] { 0, 0 });
        d.SetColor(Color.Argb(FocusFillAlpha, AccentR, AccentG, AccentB));
        d.SetStroke(Math.Max(1, UiScale.Px(1)), Color.Argb(FocusStrokeAlpha, AccentR, AccentG, AccentB));
        d.SetCornerRadius(UiScale.Dp(3)); // vc134 统一换算令：原 8 裸像素≈3dp，改走统一口径随档缩放，观感不变
        return d;
    }
}
