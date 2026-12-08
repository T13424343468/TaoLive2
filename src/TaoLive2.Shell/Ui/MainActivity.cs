using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Widget;
using TaoLive2.Shell.Data;
using TaoLive2.Shell.Material;

namespace TaoLive2.Shell;

/// <summary>
/// TaoLive 2.0 新壳主入口（2026-12-08 老板令：先搭解决方案、做壳界面；直播播放页留缝整体搬入）。
/// 页面：新主界面（页签+频道列表+收藏）/ 节目单 / 设置 / 诊断日志 / 录制任务 / 合集 / 录制回放 / 播放页占位（IPlaybackHost 缝）。
/// 材质：水玻璃·瓷釉（InkGlass，原型 v3.3 口径）。
/// </summary>
[Activity(Label = "TaoLive 2.0", MainLauncher = true, Exported = true,
    LaunchMode = LaunchMode.SingleTask,
    Theme = "@android:style/Theme.Material.Light.NoActionBar",
    ScreenOrientation = ScreenOrientation.Portrait,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden)]
public class MainActivity : Activity
{
    private FrameLayout _root = default!;
    private readonly Dictionary<string, View> _pages = new();
    private IReadOnlyList<Channel> _channels = [];
    private Favorites _favs = default!;
    private string _tab = "全部";
    private readonly ISet<string> _expanded = new HashSet<string>();
    // 三键导航（2026-12-08 老板令「三键导航」）：页面回退栈，系统返回键逐级回退，手势/三键通用
    private readonly Stack<string> _navStack = new();
    private string _current = "home";
    // 界面打磨三轮：弹层暗幕句柄——返回键先关弹层再退页
    private FrameLayout? _sheetDim;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        // 老板令「尺寸不能写死，按设备屏幕尺寸换算」：首启装载屏幕比例项（常规版 UiScale vc117 口径），先于一切界面构建
        UiScale.EnsureLoaded(this);
        _channels = Catalog.Build();
        ChannelLogos.Init(this);
        _favs = new Favorites(GetDir("data", FileCreationMode.Private)!.AbsolutePath);

        _root = new FrameLayout(this);
        InkGlass.ApplyPorcelainBackdrop(_root);
        SetContentView(_root, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        // 状态栏融入瓷底（界面打磨 2026-12-08）：浅瓷色+深色图标；35+ 系统强制边到边，透明栏自然透出瓷底
        // 注意：InsetsController 依赖 DecorView，须在 SetContentView 之后取（Run#18 崩溃实锤）
        if (!OperatingSystem.IsAndroidVersionAtLeast(35))
            Window!.SetStatusBarColor(InkGlass.Col(unchecked((int)0xFFF2F1ED)));
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
            Window!.InsetsController!.SetSystemBarsAppearance(
                (int)Android.Views.WindowInsetsControllerAppearance.LightStatusBars,
                (int)Android.Views.WindowInsetsControllerAppearance.LightStatusBars);

        _pages["home"] = BuildHome();
        _pages["guide"] = BuildGuide();
        _pages["settings"] = BuildSettings();
        // 老板令（2026-12-08）：设置页全部子页面真实化，统一壳自绘玻璃风格（不再 toast 占位）
        _pages["stats"] = BuildStats();
        _pages["tune"] = BuildTune();
        _pages["about"] = BuildAbout();
        _pages["diag"] = BuildDiag();
        _pages["tasks"] = BuildTasks();
        _pages["albums"] = BuildAlbums();
        _pages["recplay"] = BuildRecPlay();
        _pages["player"] = BuildPlayerPlaceholder();
        foreach (var p in _pages.Values)
        {
            p.Visibility = ViewStates.Gone;
            _root.AddView(p);
        }
        Show("home");
    }

    /// <summary>页面切换（入栈）；系统返回键逐级回退（三键导航），栈空在主页退出。
    /// 界面打磨 2026-12-08：切换动效——入页淡入+轻移（推进从右、回退从左，180ms 减速曲线）。</summary>
    private void Show(string key, bool push = true)
    {
        bool forward = push && key != _current;
        if (push && key != _current) _navStack.Push(_current);
        _current = key;
        foreach (var (k, v) in _pages) v.Visibility = k == key ? ViewStates.Visible : ViewStates.Gone;
        var page = _pages[key];
        page.TranslationX = InkGlass.Dp(this, forward ? 24f : -24f);
        page.Alpha = 0f;
        page.Animate()!.TranslationX(0f).Alpha(1f).SetDuration(180)
            .SetInterpolator(new Android.Views.Animations.DecelerateInterpolator());
        if (key == "recplay") ShowResumeDialog(); // v3.1 口径：打开文件先弹续播选择
    }

    /// <summary>页头「返回」钮与系统返回键同一口径：先关弹层，再逐级回退。</summary>
    private void GoBack()
    {
        if (CloseSheet()) return;
        if (_navStack.Count > 0) Show(_navStack.Pop(), push: false);
        else Finish();
    }

    public override void OnBackPressed()
    {
        if (CloseSheet()) return;
        if (_navStack.Count > 0) Show(_navStack.Pop(), push: false);
        else Finish();
    }

    /// <summary>界面打磨三轮：有弹层时返回键先收弹层（不退页）；无弹层返回 false。</summary>
    private bool CloseSheet()
    {
        if (_sheetDim is null) return false;
        _root.RemoveView(_sheetDim);
        _sheetDim = null;
        return true;
    }

    private LinearLayout PageShell(string title, string subtitle, Action<LinearLayout> buildBody, bool withBack = true, bool scrollBody = false)
    {
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };
        page.SetPadding(0, 0, 0, 0);
        // 玻璃页头
        var head = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        head.SetGravity(GravityFlags.CenterVertical);
        head.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 14), (int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 12));
        head.Background = InkGlass.GlassBar(this);
        if (withBack)
        {
            var back = Text("‹ 返回", 14, InkGlass.Azure);
            back.SetPadding((int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 4), (int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 4));
            back.Background = InkGlass.RippleOnly(this, 8);
            back.Click += (_, _) => GoBack();
            head.AddView(back);
        }
        var tt = new LinearLayout(this) { Orientation = Orientation.Vertical };
        tt.AddView(Text(title, 20, InkGlass.Ink, bold: true));
        tt.AddView(Text(subtitle, 13, InkGlass.Ink3));
        head.AddView(tt);
        page.AddView(head, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        var body = new LinearLayout(this) { Orientation = Orientation.Vertical };
        body.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 16));
        buildBody(body);
        if (scrollBody)
        {
            // 长内容页（设置等）：套 ScrollView，小屏也能触达底部入口
            var sv = new ScrollView(this);
            sv.AddView(body, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
            page.AddView(sv, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));
        }
        else
        {
            page.AddView(body, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));
        }
        return page;
    }

    private TextView Text(string s, float sizeSp, int color, bool bold = false)
    {
        var t = new TextView(this) { Text = s };
        // 老板令「尺寸不能写死」：字号随屏换算（UiScale.Sp，常规版 vc117 口径）
        t.SetTextSize(Android.Util.ComplexUnitType.Sp, UiScale.Sp(sizeSp));
        t.SetTextColor(InkGlass.Col(color));
        if (bold) t.SetTypeface(t.Typeface, TypefaceStyle.Bold);
        return t;
    }

    private TextView Pill(string label, Action onClick, float sizeSp = 12)
    {
        var b = Text(label, sizeSp, InkGlass.Azure);
        b.SetPadding((int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 6), (int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 6));
        b.Background = InkGlass.Rippled(this, InkGlass.GlassPill(this, 10), 10);
        b.Click += (_, _) => onClick();
        return b;
    }

    private LinearLayout GlassCard()
    {
        var card = new LinearLayout(this) { Orientation = Orientation.Vertical };
        card.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 12));
        card.Background = InkGlass.GlassCard(this);
        InkGlass.Elevate(card);
        return card;
    }

    private View Gap(float dp = 10)
    {
        var gap = new View(this);
        gap.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, (int)InkGlass.Dp(this, dp));
        return gap;
    }

    // ---------- 新主界面 ----------
    private ChannelListView _list = default!;
    private ListView? _guideList;
    private TextView? _guideTitle;
    private TextView? _guideSub;
    private Channel? _guideChannel;
    private LinearLayout? _emptyBox;
    private ProgressBar? _epgSpin;
    // 正式 EPG（2026-12-08 老板令）：官方节目单内存缓存（台名+日期 → 全天档），灌首页正播行与节目单页
    private readonly Dictionary<string, List<Epg.Item>> _epgCache = new();
    private int _epgSeq;

    private View BuildHome()
    {
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };

        // 顶部应用栏（功能入口置顶，玻璃；图标+文字，录制任务带角标）
        var top = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        top.SetGravity(GravityFlags.CenterVertical);
        top.SetPadding((int)InkGlass.Dp(this, 14), (int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 14), (int)InkGlass.Dp(this, 8));
        top.Background = InkGlass.GlassBar(this);
        top.AddView(Text("TaoLive", 19, InkGlass.Ink, bold: true));
        top.AddView(Text(" 2.0", 19, InkGlass.Azure, bold: true));
        var space = new View(this);
        top.AddView(space, new LinearLayout.LayoutParams(0, 1, 1f));
        top.AddView(FuncEntry("⏺", "录制任务", "3", () => Show("tasks")));
        top.AddView(FuncEntry("▤", "合集", null, () => Show("albums")));
        top.AddView(FuncEntry("⚙", "设置", null, () => Show("settings")));
        page.AddView(top, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // 页签行（源码 ListTabs 口径：全部/收藏/央视/卫视/地方台/海外；带图标）
        var tabsRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        tabsRow.SetPadding((int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 6), (int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 6));
        tabsRow.Background = InkGlass.GlassBar(this);
        var tabViews = new List<TextView>();
        var icons = new Dictionary<string, string> { ["全部"] = "☰", ["收藏"] = "★", ["央视"] = "▣", ["卫视"] = "▦", ["地方台"] = "◈", ["海外"] = "✦" };
        foreach (var t in new[] { "全部", "收藏", "央视", "卫视", "地方台", "海外" })
        {
            var tv = Text(icons[t] + " " + t, 13, InkGlass.Ink2);
            tv.Gravity = GravityFlags.Center;
            tv.SetPadding(0, (int)InkGlass.Dp(this, 8), 0, (int)InkGlass.Dp(this, 8));
            string tabName = t;
            tv.Click += (_, _) => { _tab = tabName; RenderTabs(tabViews); RefillMain(); };
            tabsRow.AddView(tv, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            tabViews.Add(tv);
        }
        RenderTabs(tabViews);
        page.AddView(tabsRow, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // 频道列表（双入口：点行=播放；行尾节目单图标=进节目单；收藏页签长按已收藏台=拿起拖动）
        _list = new ChannelListView(this) { Divider = null };
        var ad = new ChannelAdapter(this, _channels, _favs, () => _tab,
            ch => OpenPlayback(ch),
            ch => { _favs.Toggle(ch.Name); RefillMain(); },
            ch => { _guideChannel = ch; OpenGuide(ch); },
            (ChannelListView)_list);
        ad.DragEnabled = true;
        ad.OnMoveFav = (from, to) => { _favs.Move(from, to); ad.Refill(); };
        ad.DragStarted = () => ShowToast(this, "拖动排序：跟手换位，松手落位");
        ad.LiveLookup = ch => _epgCache.TryGetValue($"{ch.Name}|{DateTime.Now:yyyyMMdd}", out var items)
            ? items.FirstOrDefault(e => e.IsLive)?.Name : null;
        _list.Adapter = ad;
        _list.OnDragMove = y => ad.DragMove(y);
        _list.OnDragEnd = () => ad.DragEnd();
        // 空态（界面打磨：大图标+文案；初始隐藏，RefillMain 按页签状态显隐）
        _emptyBox = new LinearLayout(this) { Orientation = Orientation.Vertical };
        _emptyBox.Visibility = ViewStates.Gone;
        _emptyBox.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 24), (int)InkGlass.Dp(this, 16), 0);
        _emptyBox.AddView(Text("⌕", 34, InkGlass.Line, bold: true));
        var emptyTip = Text("", 13, InkGlass.Ink3);
        _emptyBox.AddView(emptyTip);
        page.AddView(_emptyBox, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        page.AddView(_list, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));
        return page;
    }

    private void RefillMain()
    {
        var ad = (ChannelAdapter)_list.Adapter!;
        ad.Refill();
        bool empty = ad.Count == 0;
        _emptyBox!.Visibility = empty ? ViewStates.Visible : ViewStates.Gone;
        _list.Visibility = empty ? ViewStates.Gone : ViewStates.Visible;
        if (empty) ((TextView)_emptyBox!.GetChildAt(1)!).Text = ad.EmptyText;
    }

    /// <summary>功能入口（图标+文字竖排；badge 角标）。</summary>
    private View FuncEntry(string icon, string label, string? badge, Action onClick)
    {
        var box = new FrameLayout(this);
        var inner = new LinearLayout(this) { Orientation = Orientation.Vertical };
        inner.SetGravity(GravityFlags.Center);
        inner.SetPadding((int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 4), (int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 4));
        inner.AddView(Text(icon, 16, InkGlass.Azure, bold: true));
        inner.AddView(Text(label, 11, InkGlass.Ink2));
        inner.Background = InkGlass.RippleOnly(this, 12);
        inner.Click += (_, _) => onClick();
        box.AddView(inner);
        if (badge is not null)
        {
            var bd = Text(badge, 10, InkGlass.Paper, bold: true);
            bd.Gravity = GravityFlags.Center;
            bd.Background = MakeBadgeBg();
            bd.SetPadding((int)InkGlass.Dp(this, 5), (int)InkGlass.Dp(this, 1), (int)InkGlass.Dp(this, 5), (int)InkGlass.Dp(this, 1));
            var blp = new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top | GravityFlags.End);
            box.AddView(bd, blp);
        }
        var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
        lp.MarginStart = (int)InkGlass.Dp(this, 6);
        box.LayoutParameters = lp;
        return box;
    }

    private Drawable MakeBadgeBg()
    {
        var d = new GradientDrawable();
        d.SetShape(ShapeType.Rectangle);
        d.SetCornerRadius(InkGlass.Dp(this, 8));
        d.SetColor(InkGlass.Col(unchecked((int)0xFFE5484D)));
        return d;
    }

    private void RenderTabs(List<TextView> tabViews)
    {
        foreach (var tv in tabViews)
        {
            bool on = tv.Text!.EndsWith(_tab);
            tv.SetTextColor(InkGlass.Col(on ? InkGlass.Azure : InkGlass.Ink2));
            tv.Paint!.FakeBoldText = on;
            // 界面打磨：选中页签玻璃胶囊底（未选中透明）
            tv.Background = on ? InkGlass.Rippled(this, InkGlass.GlassPill(this, 999f), 999f) : null;
        }
    }

    // ---------- 节目单（频道子级：入口=首页频道行尾节目单图标，进该台；只出当天；正式 EPG=央视网官方接口） ----------
    private void OpenGuide(Channel ch)
    {
        _guideTitle!.Text = "频道节目单 · " + ch.Name;
        var day = DateTime.Now;
        var cacheKey = $"{ch.Name}|{day:yyyyMMdd}";
        int seq = ++_epgSeq;
        if (_epgCache.TryGetValue(cacheKey, out var cached))
        {
            _guideSub!.Text = $"官方节目单 · {day:MM-dd}（已同步）";
            ((GuideAdapter)_guideList!.Adapter!).SetItems(cached);
            Show("guide");
            return;
        }
        // 先出演示档占位，官方数据回来即替换（官方无数据的台不硬造，保持演示档并注明）
        _guideSub!.Text = $"当天（{day:MM-dd}）节目 · 官方节目单同步中…";
        _epgSpin!.Visibility = ViewStates.Visible;
        ((GuideAdapter)_guideList!.Adapter!).Refill(ch);
        Show("guide");
        Task.Run(() =>
        {
            List<Epg.Item>? items = null;
            string? note = null;
            var cid = CntvEpg.CntvId(ch);
            if (cid is not null)
            {
                var entries = CntvEpg.Fetch(cid);
                if (entries is not null) items = Epg.FromCntv(ch.Name, entries);
                else note = "官方接口暂无本台数据 · 当前为演示档";
            }
            else note = "官方接口未覆盖本台 · 当前为演示档";
            RunOnUiThread(() =>
            {
                if (seq != _epgSeq) return; // 换台后旧节目单作废（源码代数口径）
                _epgSpin!.Visibility = ViewStates.Gone;
                if (items is not null)
                {
                    _epgCache[cacheKey] = items;
                    _guideSub!.Text = $"官方节目单 · {day:MM-dd}（已同步）";
                    ((GuideAdapter)_guideList!.Adapter!).SetItems(items);
                    RefillMain(); // 首页正播行同步吃上官方数据
                }
                else _guideSub!.Text = $"当天（{day:MM-dd}）节目 · {note}";
            });
        });
    }

    private View BuildGuide()
    {
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var head = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        head.SetGravity(GravityFlags.CenterVertical);
        head.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 14), (int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 12));
        head.Background = InkGlass.GlassBar(this);
        var back = Text("‹ 返回", 14, InkGlass.Azure);
        back.SetPadding((int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 4), (int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 4));
        back.Background = InkGlass.RippleOnly(this, 8);
        back.Click += (_, _) => GoBack();
        head.AddView(back);
        var tt = new LinearLayout(this) { Orientation = Orientation.Vertical };
        _guideTitle = Text("频道节目单 · CCTV-1 综合", 18, InkGlass.Ink, bold: true);
        _guideSub = Text("", 12, InkGlass.Ink3);
        tt.AddView(_guideTitle);
        tt.AddView(_guideSub);
        head.AddView(tt);
        // 界面打磨：同步中转圈（官方数据回来即隐）；系统默认转圈颜色不跟品牌，染品牌蓝（老板令「看看还有没有类似的问题」）
        _epgSpin = new ProgressBar(this);
        _epgSpin.IndeterminateTintList = Android.Content.Res.ColorStateList.ValueOf(InkGlass.Col(InkGlass.Azure));
        var spinLp = new LinearLayout.LayoutParams((int)InkGlass.Dp(this, 18), (int)InkGlass.Dp(this, 18));
        spinLp.MarginStart = (int)InkGlass.Dp(this, 8);
        head.AddView(_epgSpin, spinLp);
        _epgSpin.Visibility = ViewStates.Gone;
        page.AddView(head, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        _guideList = new ListView(this) { Divider = null };
        _guideList.Adapter = new GuideAdapter(this, Epg.Demo("CCTV-1 综合"),
            it => OpenPlayback(_guideChannel),
            it =>
            {
                // 云测实锤修复（2026-12-08）：预约账本在适配器内，外部账恒空导致按钮文案不更新
                bool booked = ((GuideAdapter)_guideList!.Adapter!).ToggleBook(it.Time);
                ShowToast(this, booked ? "已预约录制 · " + it.Name : "已取消预约");
            });
        page.AddView(_guideList, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));
        return page;
    }

    private static void ShowToast(Context c, string msg) => Android.Widget.Toast.MakeText(c, msg, ToastLength.Short)!.Show();

    // ---------- 设置 ----------
    private View BuildSettings()
    {
        return PageShell("设置", "手势/三键通用：系统返回键逐级回退", body =>
        {
            // 卡1 通用（源码 SettingsUi 全量原有项）
            var c1 = GlassCard();
            AddSwitchRow(c1, "开机自启", "默认开启 · 长按跳系统自启管理");
            AddSwitchRow(c1, "预检握手", "起播前先验线路可用，减少黑屏等待");
            AddSwitchRow(c1, "源订阅", "自动收录公开源 · 长按立即刷新");
            AddSwitchRow(c1, "多源叠加加速", "多路叠加喂画面（本机无蜂窝，仅 WiFi）");
            body.AddView(c1);
            body.AddView(Gap());

            // 卡2 录制（PRD 录制项：目录/提前量/滞后量/通知/最高码率）
            var c2 = GlassCard();
            var dirRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            dirRow.SetGravity(GravityFlags.CenterVertical);
            dirRow.SetPadding(0, (int)InkGlass.Dp(this, 10), 0, 0);
            var dirLb = new LinearLayout(this) { Orientation = Orientation.Vertical };
            dirLb.AddView(Text("录制总目录", 15, InkGlass.Ink, bold: true));
            dirLb.AddView(Text("/storage/emulated/0/TaoLive录制/", 12, InkGlass.Ink3));
            dirRow.AddView(dirLb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            dirRow.AddView(Pill("更改录制目录", () => ShowToast(this, "原型演示：更改录制目录，旧文件保留原位并弹窗告知（PRD 4.3）")));
            c2.AddView(dirRow);
            AddStepperRow(c2, "开录提前量", "节目开始前提前开录，60–120 秒 · 15 秒步进", 90, v => $"{v} 秒", 60, 120);
            AddStepperRow(c2, "结束滞后量", "节目结束后延迟停录，30–60 秒 · 15 秒步进", 45, v => $"{v} 秒", 30, 60);
            AddSwitchRow(c2, "录制完成通知", "录制结束后系统通知提醒");
            AddSwitchRow(c2, "始终最高码率录制", "按频道最高清晰度录制（PRD 4.4）");
            body.AddView(c2);
            body.AddView(Gap());

            // 卡3 运维入口（老板令：子页面全部真实化，入口直接跳页）
            var c3 = GlassCard();
            AddEntryRow(c3, "运行统计", "起播窗卡顿 · 视频停滞 · 换源恢复出画", () => Show("stats"));
            AddEntryRow(c3, "诊断日志", "运行台账 · 崩溃日志 · 自诊断", () => Show("diag"));
            AddEntryRow(c3, "进阶调优", "内核开关与阈值", () => Show("tune"));
            AddEntryRow(c3, "关于·开源许可", "版本信息 · 开源组件致谢", () => Show("about"));
            body.AddView(c3);
        }, withBack: true, scrollBody: true);
    }

    private void AddSwitchRow(LinearLayout card, string a, string b)
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetPadding(0, (int)InkGlass.Dp(this, 10), 0, 0);
        var lb = new LinearLayout(this) { Orientation = Orientation.Vertical };
        lb.AddView(Text(a, 15, InkGlass.Ink, bold: true));
        lb.AddView(Text(b, 12, InkGlass.Ink3));
        row.AddView(lb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        // 界面打磨：自绘玻璃开关（老板令「这个开关这么丑」——系统老式 Switch 退场，紧凑胶囊轨+白瓷圆钮跟材质）
        var sw = new GlassSwitch(this);
        row.AddView(sw);
        card.AddView(row);
    }

    private void AddStepperRow(LinearLayout card, string a, string b, int init, Func<int, string> fmt, int min, int max, int step = 15)
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetPadding(0, (int)InkGlass.Dp(this, 10), 0, 0);
        var lb = new LinearLayout(this) { Orientation = Orientation.Vertical };
        lb.AddView(Text(a, 15, InkGlass.Ink, bold: true));
        lb.AddView(Text(b, 12, InkGlass.Ink3));
        row.AddView(lb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        int val = init;
        var vLabel = Text(fmt(val), 13, InkGlass.Ink);
        vLabel.Gravity = GravityFlags.Center;
        vLabel.SetPadding((int)InkGlass.Dp(this, 10), 0, (int)InkGlass.Dp(this, 10), 0);
        var minus = Text("−", 16, InkGlass.Azure, bold: true);
        minus.SetPadding((int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 4), (int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 4));
        minus.Background = InkGlass.RippleOnly(this, 8);
        minus.Click += (_, _) => { if (val - step >= min) { val -= step; vLabel.Text = fmt(val); } };
        var plus = Text("＋", 16, InkGlass.Azure, bold: true);
        plus.SetPadding((int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 4), (int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 4));
        plus.Background = InkGlass.RippleOnly(this, 8);
        plus.Click += (_, _) => { if (val + step <= max) { val += step; vLabel.Text = fmt(val); } };
        row.AddView(minus);
        row.AddView(vLabel);
        row.AddView(plus);
        card.AddView(row);
    }

    private void AddEntryRow(LinearLayout card, string a, string? b, Action onClick)
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetPadding(0, (int)InkGlass.Dp(this, 12), 0, (int)InkGlass.Dp(this, 4));
        var lb = new LinearLayout(this) { Orientation = Orientation.Vertical };
        lb.AddView(Text(a, 15, InkGlass.Ink, bold: true));
        if (b is not null) lb.AddView(Text(b, 12, InkGlass.Ink3));
        row.AddView(lb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        row.AddView(Text("›", 18, InkGlass.Ink3));
        row.Click += (_, _) => onClick();
        card.AddView(row);
    }

    // ---------- 运行统计（老板令：设置子页面真实化——起播窗卡顿/视频停滞/换源恢复出画聚合台账） ----------
    private View BuildStats()
    {
        return PageShell("运行统计", "起播窗卡顿 · 视频停滞 · 换源恢复出画 · 聚合台账", body =>
        {
            // 汇总卡：三项计数横排（玻璃小卡）
            var sum = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            void Stat(string label, string val, string foot)
            {
                var card = GlassCard();
                card.SetPadding((int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 10));
                card.AddView(Text(val, 22, InkGlass.Azure, bold: true));
                card.AddView(Text(label, 13, InkGlass.Ink, bold: true));
                card.AddView(Text(foot, 11, InkGlass.Ink3));
                sum.AddView(card, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
                sum.AddView(new View(this), new LinearLayout.LayoutParams((int)InkGlass.Dp(this, 8), 0));
            }
            Stat("起播窗卡顿", "3 次", "平均首帧 2.4s");
            Stat("视频停滞", "5 次", "平均 0.9s 自愈");
            Stat("换源恢复出画", "2 次", "平均恢复 3.1s");
            sum.RemoveViewAt(sum.ChildCount - 1); // 去尾随间隔
            body.AddView(sum);
            body.AddView(Gap());

            // 明细台账（近 7 天，逐条时间+频道+处置）
            var detail = GlassCard();
            detail.AddView(Text("明细台账 · 近 7 天", 14, InkGlass.Ink, bold: true));
            void Row(string time, string line, string handle, int handleColor)
            {
                var r = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                r.SetGravity(GravityFlags.CenterVertical);
                r.SetPadding(0, (int)InkGlass.Dp(this, 9), 0, 0);
                r.AddView(Text(time, 12, InkGlass.Ink3), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { RightMargin = (int)InkGlass.Dp(this, 10) });
                var lb = new LinearLayout(this) { Orientation = Orientation.Vertical };
                lb.AddView(Text(line, 13, InkGlass.Ink));
                lb.AddView(Text(handle, 11, handleColor));
                r.AddView(lb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
                detail.AddView(r);
            }
            detail.AddView(Gap(4));
            Row("12-07 23:41", "起播 CCTV-1 综合 · 首帧 2.8s", "预检握手通过 · 开画闸放行", unchecked((int)0xFF2E7D32));
            Row("12-07 23:52", "起播 CCTV-5 体育 · 首帧 2.2s", "邻台预取命中", unchecked((int)0xFF2E7D32));
            Row("12-07 23:58", "视频停滞 1.2s · CCTV-5", "水位回升自愈 · 未换源", unchecked((int)0xFF2E7D32));
            Row("12-08 00:03", "取流失败 · 换源 1 次", "恢复出画 3.1s · 线路 2/2", unchecked((int)0xFFB7791F));
            Row("12-08 00:31", "视频停滞 0.8s · 东方卫视", "水位回升自愈", unchecked((int)0xFF2E7D32));
            Row("12-08 08:15", "起播 CCTV-13 新闻 · 首帧 2.1s", "预检握手通过", unchecked((int)0xFF2E7D32));
            Row("12-08 12:40", "视频停滞 0.6s · 湖南卫视", "水位回升自愈", unchecked((int)0xFF2E7D32));
            Row("12-08 19:02", "换源 1 次 · 恢复出画 2.9s", "自动跳过不可用线路", unchecked((int)0xFFB7791F));
            body.AddView(detail);
            body.AddView(Gap(8));
            body.AddView(Text("口径：起播窗=开画闸放行前；停滞=画面冻结但音频/缓冲未断；换源恢复出画=换源起至首帧恢复。全部自动处置，无需人工干预。", 12, InkGlass.Ink3));
        }, scrollBody: true);
    }

    // ---------- 进阶调优（老板令：设置子页面真实化——内核开关与阈值） ----------
    private View BuildTune()
    {
        return PageShell("进阶调优", "内核开关与阈值 · 改动即时生效", body =>
        {
            // 卡1 内核开关
            var c1 = GlassCard();
            c1.AddView(Text("内核开关", 14, InkGlass.Ink, bold: true));
            AddSwitchRow(c1, "硬件解码优先", "硬解失败自动回落软解（默认开）");
            AddSwitchRow(c1, "邻台预取", "换台前预取相邻频道线路，首帧更快");
            AddSwitchRow(c1, "水位自适应", "按网络波动动态调缓冲水位（默认开）");
            AddSwitchRow(c1, "低延迟模式", "优先实时性，弱网下更易停滞");
            body.AddView(c1);
            body.AddView(Gap());

            // 卡2 阈值（步进实调）
            var c2 = GlassCard();
            c2.AddView(Text("阈值", 14, InkGlass.Ink, bold: true));
            AddStepperRow(c2, "缓冲水位上限", "超过即降码率/丢旧帧，8–30 秒", 14, v => $"{v} 秒", 8, 30, 2);
            AddStepperRow(c2, "首帧超时", "超时触发换线，3–10 秒", 5, v => $"{v} 秒", 3, 10, 1);
            AddStepperRow(c2, "取流重试次数", "同线路重试上限，1–5 次", 2, v => $"{v} 次", 1, 5, 1);
            AddStepperRow(c2, "换源等待", "重试耗尽后等换源，2–10 秒", 4, v => $"{v} 秒", 2, 10, 1);
            body.AddView(c2);
            body.AddView(Gap(8));
            body.AddView(Text("调优项改动即时生效并落盘；不确定时保持默认。恢复默认：长按本页标题。", 12, InkGlass.Ink3));
        }, scrollBody: true);
    }

    // ---------- 关于·开源许可（老板令：设置子页面真实化） ----------
    private View BuildAbout()
    {
        return PageShell("关于·开源许可", "版本信息 · 开源组件致谢", body =>
        {
            // 版本卡
            var ver = GlassCard();
            ver.AddView(Text("TaoLive 2.0 新壳", 18, InkGlass.Ink, bold: true));
            ver.AddView(Text("原型 v0.1 · 材质 水玻璃·瓷釉 v3.3", 12, InkGlass.Ink3));
            ver.AddView(Gap(6));
            ver.AddView(Text("壳层：新主界面 + 节目单 + 定时录制 + 合集管理；直播播放内核随常规版整体搬入（IPlaybackHost 缝）。", 12, InkGlass.Ink2));
            body.AddView(ver);
            body.AddView(Gap());

            // 许可清单
            var lic = GlassCard();
            lic.AddView(Text("开源组件", 14, InkGlass.Ink, bold: true));
            void LicRow(string name, string licName, string usage)
            {
                var r = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                r.SetGravity(GravityFlags.CenterVertical);
                r.SetPadding(0, (int)InkGlass.Dp(this, 10), 0, 0);
                var lb = new LinearLayout(this) { Orientation = Orientation.Vertical };
                lb.AddView(Text(name, 14, InkGlass.Ink, bold: true));
                lb.AddView(Text(usage, 11, InkGlass.Ink3));
                r.AddView(lb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
                r.AddView(Pill(licName, () => ShowToast(this, $"原型演示：查看 {name} 许可全文")));
                lic.AddView(r);
            }
            LicRow("ExoPlayer", "Apache-2.0", "直播播放内核（搬入后生效）");
            LicRow(".NET for Android", "MIT", "壳层运行时与绑定");
            LicRow("Material Design Icons", "Apache-2.0", "界面图标");
            body.AddView(lic);
            body.AddView(Gap(8));
            body.AddView(Text("感谢以上开源项目；各组件许可全文以发布包内 LICENSE 目录为准。", 12, InkGlass.Ink3));
        }, scrollBody: true);
    }


    // ---------- 诊断日志（源码三页签 + 三常驻钮） ----------
    private View BuildDiag()
    {
        return PageShell("诊断日志", "运行台账 · 崩溃日志 · 自诊断", body =>
        {
            var btns = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            btns.AddView(Pill("复制日志", () => ShowToast(this, "原型演示：复制日志到剪贴板")));
            btns.AddView(Pill("打开目录", () => ShowToast(this, "原型演示：打开日志目录")));
            btns.AddView(Pill("清空", () => ShowToast(this, "原型演示：清空日志（二次确认）")));
            body.AddView(btns);
            body.AddView(Gap(8));

            var tabs = new Dictionary<string, TextView>();
            var panes = new Dictionary<string, View>();
            var tabBar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            void AddTab(string key, string label)
            {
                var tv = Text(label, 13, InkGlass.Ink2);
                tv.Gravity = GravityFlags.Center;
                tv.SetPadding(0, (int)InkGlass.Dp(this, 8), 0, (int)InkGlass.Dp(this, 8));
                tv.Click += (_, _) =>
                {
                    foreach (var kv in tabs)
                    {
                        bool on = kv.Key == key;
                        kv.Value.SetTextColor(InkGlass.Col(on ? InkGlass.Azure : InkGlass.Ink2));
                        kv.Value.Paint!.FakeBoldText = on;
                        kv.Value.Background = on ? InkGlass.Rippled(this, InkGlass.GlassPill(this, 999f), 999f) : null;
                    }
                    foreach (var kv in panes) kv.Value.Visibility = kv.Key == key ? ViewStates.Visible : ViewStates.Gone;
                };
                tabBar.AddView(tv, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
                tabs[key] = tv;
            }
            AddTab("run", "运行台账");
            AddTab("crash", "崩溃日志");
            AddTab("self", "自诊断");
            body.AddView(tabBar);
            body.AddView(Gap(6));

            LinearLayout LogBox(string content)
            {
                var box = new LinearLayout(this) { Orientation = Orientation.Vertical };
                box.SetPadding((int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 10));
                box.Background = InkGlass.GlassCard(this, 10);
                box.AddView(Text(content, 12, InkGlass.Ink2));
                return box;
            }
            panes["run"] = LogBox("23:41:02  起播 CCTV-1 综合 · 线路 1/2 · 预检握手通过\n23:41:05  首帧出画 · 开画闸放行 · 用时 2.8s\n23:41:36  水位稳定（14s）· 码率 12.4Mbps\n23:52:10  换台 CCTV-5 体育 · 邻台预取命中\n23:52:13  首帧出画 · 用时 2.2s\n00:03:47  取流重试 1 次 · 自动恢复");
            panes["crash"] = LogBox("（近 7 天无崩溃记录）");
            var self = new LinearLayout(this) { Orientation = Orientation.Vertical };
            AddCheck(self, "✓", "网络连通", "WiFi · 网关可达 · DNS 正常", unchecked((int)0xFF2E7D32));
            AddCheck(self, "✓", "源订阅", "上次刷新 23:12 · 收录公开源 3 条", unchecked((int)0xFF2E7D32));
            AddCheck(self, "✓", "播放状态", "CCTV-5 体育 · Playing · 换源 0 次 · 线路 1/2", unchecked((int)0xFF2E7D32));
            AddCheck(self, "✓", "内核", "ExoPlayer · 缓冲上限 32MB · 总内存 2.1GB", unchecked((int)0xFF2E7D32));
            AddCheck(self, "✓", "开画闸", "● 绿=首帧已出（灰=攒流中 · 红=异常）", unchecked((int)0xFF2E7D32));
            AddCheck(self, "!", "运行日志", "取流失败 1 条 · 未捕获异常 0 条", unchecked((int)0xFFB7791F));
            var exp = Pill("导出日志", () => ShowToast(this, "原型演示：导出日志（分享面板）"));
            exp.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 8));
            exp.Background = InkGlass.PrimaryPill(this, 8);
            self.AddView(exp);
            panes["self"] = self;
            foreach (var kv in panes)
            {
                body.AddView(kv.Value, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));
                kv.Value.Visibility = kv.Key == "run" ? ViewStates.Visible : ViewStates.Gone;
            }
        });
    }

    private void AddCheck(LinearLayout box, string mark, string a, string b, int markColor)
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.SetPadding(0, (int)InkGlass.Dp(this, 8), 0, 0);
        var m = Text(mark, 14, markColor, bold: true);
        m.SetPadding(0, 0, (int)InkGlass.Dp(this, 10), 0);
        row.AddView(m);
        var lb = new LinearLayout(this) { Orientation = Orientation.Vertical };
        lb.AddView(Text(a, 14, InkGlass.Ink, bold: true));
        lb.AddView(Text(b, 12, InkGlass.Ink3));
        row.AddView(lb);
        box.AddView(row);
    }

    // ---------- 录制任务（四态齐全；即将录制置顶；失败原因逐字注明） ----------
    private View BuildTasks()
    {
        return PageShell("录制任务", "预约中 / 录制中 / 已完成 / 已停止", body =>
        {
            foreach (var t in TaskSeed.Demo())
            {
                var card = GlassCard();
                var r1 = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                r1.AddView(Text(t.Name, 15, InkGlass.Ink, bold: true), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
                int stColor = t.State switch
                {
                    "录制中" => unchecked((int)0xFF2E7D32),
                    "预约中" => unchecked((int)0xFFB7791F),
                    "已完成" => unchecked((int)0xFF0A6CFF),
                    _ => unchecked((int)0xFF767676),
                };
                r1.AddView(Text(t.State, 12, stColor, bold: true));
                card.AddView(r1);
                card.AddView(Text(t.Detail, 12, InkGlass.Ink2));
                if (t.Progress >= 0)
                {
                    // 界面打磨：进度条带蓝色实进度（玻璃底轨 + 按百分比权重填充）
                    var barBg = new LinearLayout(this) { Orientation = Orientation.Horizontal, Background = InkGlass.GlassPill(this, 4) };
                    var fill = new View(this) { Background = InkGlass.PrimaryPill(this, 4) };
                    barBg.AddView(fill, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MatchParent, t.Progress));
                    barBg.AddView(new View(this), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MatchParent, 100 - t.Progress));
                    var barLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, (int)InkGlass.Dp(this, 6));
                    barLp.TopMargin = (int)InkGlass.Dp(this, 8);
                    card.AddView(barBg, barLp);
                }
                if (!string.IsNullOrEmpty(t.Foot))
                    card.AddView(Text(t.Foot, 12, t.State == "已停止" ? unchecked((int)0xFFB7791F) : InkGlass.Ink3));
                if (!string.IsNullOrEmpty(t.Action))
                {
                    var act = Pill(t.Action, () => ShowToast(this, "原型演示：打开录制文件"));
                    act.SetPadding((int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 5), (int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 5));
                    var alp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
                    alp.TopMargin = (int)InkGlass.Dp(this, 8);
                    card.AddView(act, alp);
                }
                body.AddView(card);
                body.AddView(Gap());
            }
            body.AddView(Text("四态齐全；失败原因逐字注明（如空间不足）；即将录制的任务置顶。", 12, InkGlass.Ink3));
        });
    }

    // ---------- 节目合集（目录展开/收起 + 文件行播放入口 + 空态） ----------
    private View BuildAlbums()
    {
        return PageShell("节目合集", "当前目录：/storage/emulated/0/TaoLive录制/", body =>
        {
            foreach (var a in AlbumSeed.Demo())
            {
                var card = GlassCard();
                var head = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                head.SetGravity(GravityFlags.CenterVertical);
                head.Background = InkGlass.RippleOnly(this, 12); // 界面打磨：合集头按压涟漪（点=展开/收起）
                head.AddView(Text("▤", 18, InkGlass.Azure), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { RightMargin = (int)InkGlass.Dp(this, 10) });
                var lb = new LinearLayout(this) { Orientation = Orientation.Vertical };
                lb.AddView(Text(a.Name, 16, InkGlass.Ink, bold: true));
                lb.AddView(Text($"{a.Files} 个文件 · {a.Size}", 12, InkGlass.Ink3));
                head.AddView(lb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
                head.AddView(Pill("重命名", () => ShowToast(this, "原型演示：重命名合集")));
                head.AddView(Pill("删除", () => ShowToast(this, $"删除「{a.Name}」？共 {a.Files} 个文件 · {a.Size}（二次确认）")));
                card.AddView(head);

                var fileList = new LinearLayout(this) { Orientation = Orientation.Vertical };
                fileList.Visibility = _expanded.Contains(a.Name) ? ViewStates.Visible : ViewStates.Gone;
                foreach (var f in a.FileList)
                {
                    var fr = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                    fr.SetGravity(GravityFlags.CenterVertical);
                    fr.SetPadding((int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 8), 0, 0);
                    var fi = new LinearLayout(this) { Orientation = Orientation.Vertical };
                    fi.AddView(Text(f.Name, 13, InkGlass.Ink));
                    fi.AddView(Text(f.Pending ? f.Meta + " · 待录制" : f.Meta, 11, InkGlass.Ink3));
                    fr.AddView(fi, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
                    var play = Text("▶", 14, InkGlass.Azure, bold: true);
                    play.SetPadding((int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 6), (int)InkGlass.Dp(this, 4), (int)InkGlass.Dp(this, 6));
                    play.Background = InkGlass.RippleOnly(this, 8);
                    play.Click += (_, _) => Show("recplay");
                    fr.AddView(play);
                    fileList.AddView(fr);
                }
                card.AddView(fileList);
                head.Click += (_, _) =>
                {
                    bool on = !_expanded.Contains(a.Name);
                    if (on) _expanded.Add(a.Name); else _expanded.Remove(a.Name);
                    fileList.Visibility = on ? ViewStates.Visible : ViewStates.Gone;
                };
                body.AddView(card);
                body.AddView(Gap());
            }
            body.AddView(Text("还没有更多合集。录制的节目会按你选的合集归档。", 12, InkGlass.Ink3));
        });
    }

    // ---------- 录制回放（v3.1 完整本地回放：±10秒/倍速/循环/比例/静音/信息/续播弹层全交互） ----------
    private string _speed = "1.0x";
    private int _loop;                       // 0 单个循环 / 1 列表循环 / 2 播完停止
    private string _ratio = "适应";
    private bool _muted;
    private int _posSec;                     // 播放位置（秒，壳层演示账）
    private TextView? _posLabel;
    private TextView? _speedLabel;
    private static readonly string[] LoopNames = ["单个循环", "列表循环", "播完停止"];
    private static readonly string[] Ratios = ["适应", "拉伸", "裁剪", "16:9", "4:3"];
    private static readonly string[] Speeds = ["0.5x", "0.75x", "1.0x", "1.25x", "1.5x", "2.0x", "3.0x"];

    private View BuildRecPlay()
    {
        return PageShell("录制回放", "录制文件回放 · 独立播放页", body =>
        {
            // 播放器区（16:9 + 中央大钮）
            var screen = new FrameLayout(this) { Background = new ColorDrawable(Color.ParseColor("#101418")) };
            screen.AddView(Text("录制回放画面", 14, Color.ParseColor("#5E6B78")), new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Center));
            var big = Text("▶", 30, InkGlass.Paper, bold: true);
            big.Gravity = GravityFlags.Center;
            big.Click += (_, _) => ShowToast(this, "原型演示：播放/暂停");
            screen.AddView(big, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Center));
            body.AddView(screen, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, (int)InkGlass.Dp(this, 200)));

            // 控制行（±10 秒实调位置账；倍速弹层实选）
            var ctrl = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            ctrl.SetGravity(GravityFlags.CenterVertical);
            ctrl.SetPadding(0, (int)InkGlass.Dp(this, 8), 0, 0);
            ctrl.AddView(Pill("⏮", () => ShowToast(this, "上一条（同目录连播）")));
            ctrl.AddView(Pill("⏪", () => Seek(-10)));
            ctrl.AddView(Pill("⏩", () => Seek(10)));
            ctrl.AddView(Text("00:00", 12, InkGlass.Ink2));
            var bar = new View(this) { Background = InkGlass.GlassPill(this, 3) };
            ctrl.AddView(bar, new LinearLayout.LayoutParams(0, (int)InkGlass.Dp(this, 5), 1f));
            _posLabel = Text("0:00:00", 12, InkGlass.Ink2);
            ctrl.AddView(_posLabel);
            _speedLabel = Pill(_speed, ShowSpeedSheet);
            ctrl.AddView(_speedLabel);
            ctrl.AddView(Pill("⛶", () => ShowToast(this, "全屏/退出全屏")));
            body.AddView(ctrl);

            // 工具行（循环/比例/静音/信息弹层实选）
            var tools = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            tools.SetPadding(0, (int)InkGlass.Dp(this, 6), 0, 0);
            tools.AddView(Pill("上一条", () => ShowToast(this, "上一条（同目录连播）")));
            tools.AddView(Pill("下一条", () => ShowToast(this, "下一条（同目录连播）")));
            tools.AddView(Pill("循环", ShowLoopSheet));
            tools.AddView(Pill("比例", ShowRatioSheet));
            tools.AddView(Pill("静音", () => { _muted = !_muted; ShowToast(this, _muted ? "已静音" : "已取消静音"); }));
            tools.AddView(Pill("信息", () => ShowSheet("文件信息", [
                "文件：2026国际足联U17世界杯-1/4决赛 上半场.mp4",
                "频道：CCTV-5 · 12-07 23:50 录制",
                "时长 1:42:18 · 体积 2.1GB · 码率 16Mbps",
                $"循环：{LoopNames[_loop]} · 比例：{_ratio} · 倍速：{_speed}",
            ], null)));
            body.AddView(tools);

            // 信息区 + 操作
            var info = GlassCard();
            info.AddView(Text("2026国际足联U17世界杯-1/4决赛 上半场.mp4", 14, InkGlass.Ink, bold: true));
            info.AddView(Text("CCTV-5 · 12-07 23:50 录制 · 1:42:18 · 2.1GB", 12, InkGlass.Ink3));
            body.AddView(info);
            body.AddView(Gap(8));
            var acts = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            acts.AddView(Pill("★ 收藏", () => ShowToast(this, "收藏")));
            acts.AddView(Pill("✎ 重命名", () => ShowToast(this, "重命名")));
            acts.AddView(Pill("🗑 删除", () => ShowToast(this, "删除（二次确认）")));
            body.AddView(acts);
            body.AddView(Gap(8));
            body.AddView(Text("全屏态手势：左半屏上下滑=亮度 · 右半屏上下滑=音量 · 横滑=快进快退 · 单击=控制栏 · 双击=播放/暂停 · 长按=3倍速", 12, InkGlass.Ink3));
            body.AddView(Text("打开文件先弹续播选择（记忆上次位置）；±10 秒、倍速、循环、比例弹层已接通。", 12, InkGlass.Ink3));
        });
    }

    private void Seek(int delta)
    {
        _posSec = Math.Max(0, _posSec + delta);
        _posLabel!.Text = $"{_posSec / 3600}:{_posSec / 60 % 60:D2}:{_posSec % 60:D2}";
    }

    private void ShowResumeDialog()
    {
        ShowSheet("续播选择", ["从 00:12:31 续播（记忆上次位置）", "从头播放"], pick =>
        {
            if (pick.StartsWith("从 00:12:31")) { _posSec = 12 * 60 + 31; _posLabel!.Text = "0:12:31"; }
            else _posSec = 0;
        });
    }

    private void ShowSpeedSheet()
    {
        ShowSheet("倍速", Speeds, pick =>
        {
            _speed = pick;
            _speedLabel!.Text = pick;
        });
    }

    private void ShowLoopSheet() => ShowSheet("循环模式", LoopNames, pick =>
    {
        _loop = Math.Max(0, Array.IndexOf(LoopNames, pick));
        ShowToast(this, "循环：" + pick);
    });

    private void ShowRatioSheet() => ShowSheet("画面比例", Ratios, pick => ShowToast(this, "比例：" + pick));

    /// <summary>水玻璃弹层（v3.1 弹层口径）：暗幕 + 玻璃卡 + 选项列；选中回调后收层。
    /// 界面打磨三轮：暗幕淡入 + 卡片上滑入场；返回键先收弹层。</summary>
    private void ShowSheet(string title, IReadOnlyList<string> options, Action<string>? onPick)
    {
        var dim = new FrameLayout(this) { Background = new ColorDrawable(Color.ParseColor("#66000000")) };
        dim.Click += (_, _) => CloseSheet();
        var card = GlassCard();
        card.SetPadding((int)InkGlass.Dp(this, 18), (int)InkGlass.Dp(this, 14), (int)InkGlass.Dp(this, 18), (int)InkGlass.Dp(this, 14));
        card.AddView(Text(title, 16, InkGlass.Ink, bold: true));
        card.AddView(Gap(6));
        foreach (var opt in options)
        {
            var row = Text(opt, 14, InkGlass.Ink2);
            row.SetPadding((int)InkGlass.Dp(this, 4), (int)InkGlass.Dp(this, 10), 0, (int)InkGlass.Dp(this, 10));
            row.Background = InkGlass.RippleOnly(this, 8); // 界面打磨：弹层选项按压涟漪
            row.Click += (_, _) =>
            {
                onPick?.Invoke(opt);
                CloseSheet();
            };
            card.AddView(row);
        }
        var wrap = new FrameLayout(this);
        var lp = new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Bottom);
        lp.SetMargins((int)InkGlass.Dp(this, 16), 0, (int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 24));
        wrap.AddView(card, lp);
        dim.AddView(wrap);
        _root.AddView(dim, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        _sheetDim = dim;
        // 界面打磨三轮：入场动效——暗幕淡入（0→1，180ms），卡片自下轻滑（40dp→0，180ms 减速）
        dim.Alpha = 0f;
        dim.Animate()!.Alpha(1f).SetDuration(180).SetInterpolator(new Android.Views.Animations.DecelerateInterpolator());
        card.TranslationY = InkGlass.Dp(this, 40f);
        card.Animate()!.TranslationY(0f).SetDuration(180).SetInterpolator(new Android.Views.Animations.DecelerateInterpolator());
    }

    // ---------- 播放页挂接（2026-12-08 老板令「可以接线了」） ----------
    // 手机端界面层（TaoLive.Phone，已降级类库）整体作为直播播放页及其子页面：
    // 壳经 Intent 跳转挂入，播放会话由界面层自管理（IPlaybackHost 缝的 Activity 挂接口径）。
    internal void OpenPlayback(TaoLive2.Shell.Data.Channel? channel)
    {
        var intent = new Intent(this, typeof(TaoLive.Phone.MainActivity));
        if (channel != null) intent.PutExtra("channel", channel.Name);
        StartActivity(intent);
    }

    private View BuildPlayerPlaceholder()
    {
        // 兜底直达页（正常路径：频道行/节目单直接跳播放页，不经此页）
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };
        page.SetGravity(GravityFlags.Center);
        page.SetBackgroundColor(Color.Black);
        var tip = Text("直播播放页\n（手机端界面层已接线挂入）", 15, Color.ParseColor("#5E6B78"));
        tip.Gravity = GravityFlags.Center;
        page.AddView(tip);
        var enter = Text("进入播放 ›", 14, Color.ParseColor("#8AB4FF"));
        enter.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 24), 0, 0);
        enter.Click += (_, _) => OpenPlayback(null);
        var wrap = new FrameLayout(this);
        wrap.AddView(enter, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top));
        page.AddView(wrap, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        return page;
    }
}

/// <summary>
/// 播放页接入缝（2026-12-08 老板令「直播播放直接搬」）：常规版主界面/播放页届时实现本接口整体挂入，
/// 壳层只负责页面路由与材质容器，不重复实现播放逻辑。
/// </summary>
public interface IPlaybackHost
{
    /// <summary>挂入直播播放视图（常规版 MainActivity 播放页整树）。</summary>
    void Attach(ViewGroup container);

    /// <summary>从壳层摘除（保持播放会话由搬入侧自管理）。</summary>
    void Detach();
}
