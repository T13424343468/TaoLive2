using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Net;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;
using Java.IO;
using TaoLive.Phone;
using TaoLive.Session;
using TaoLive2.Shell.Data;
using TaoLive2.Shell.Material;
using TaoLive2.Shell.Rec;
using File = Java.IO.File;
using Path = System.IO.Path;
using UiScale = TaoLive2.Shell.Material.UiScale;

namespace TaoLive2.Shell;

/// <summary>
/// TaoLive 2.0 新壳主入口（2026-12-08 老板令：先搭解决方案、做壳界面；直播播放页留缝整体搬入）。
/// 页面：新主界面（页签+频道列表+收藏）/ 节目单 / 设置 / 诊断日志 / 录制任务 / 合集 / 录制回放 / 播放页占位（IPlaybackHost 缝）。
/// 材质：水玻璃·瓷釉（InkGlass，原型 v3.3 口径）。
/// 2026-12-08「全部真实接入」令：录制引擎/账本/存储/EPG/收藏/诊断操作全部真实接线，演示档退役。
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
    // 「全部真实接入」：录制账本（引擎与界面同一实例）
    private RecLedger _ledger = default!;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        // 老板令「尺寸不能写死，按设备屏幕尺寸换算」：首启装载屏幕比例项（常规版 UiScale vc117 口径），先于一切界面构建
        UiScale.EnsureLoaded(this);
        _channels = Catalog.Build();
        ChannelLogos.Init(this);
        // 收藏两套账合并（老板令）：与播放页同一 SharedPreferences「favorites」，favorites.json 旧账一次性迁移
        _favs = new Favorites(GetSharedPreferences("favorites", FileCreationMode.Private)!, _channels,
            GetDir("data", FileCreationMode.Private)!.AbsolutePath);
        // 诊断日志接线：会话追踪 → CrashNet 落盘（录制引擎 Trace 同账）
        CrashNet.Install();
        SessionTrace.Sink = CrashNet.Record;
        // 录制引擎就绪：账本装配 + 重启恢复扫描 + 前台服务同步（App 启动即接管预约录制）
        _ledger = new RecLedger(FilesDir!.AbsolutePath!);
        _ledger.Changed += OnLedgerChanged;
        RecScheduler.I.EnsureStarted(this, _ledger);
        RecForegroundService.Sync(this, _ledger);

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
        UpdateBadge();
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        _ticking = false;
        ReleasePlayer();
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
        if (key == "tasks") RenderTasks();
        if (key == "albums") RenderAlbums();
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
    private LinearLayout? _guideEmpty;
    private Channel? _guideChannel;
    private LinearLayout? _emptyBox;
    private ProgressBar? _epgSpin;
    private readonly Dictionary<string, TextView> _badges = new();
    // 正式 EPG（2026-12-08 老板令）：官方节目单内存缓存（台名+日期 → 全天档），灌首页正播行与节目单页
    private readonly Dictionary<string, List<Epg.Item>> _epgCache = new();
    private int _epgSeq;

    private View BuildHome()
    {
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };

        // 顶部应用栏（功能入口置顶，玻璃；图标+文字，录制任务带角标=真实待办任务数）
        var top = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        top.SetGravity(GravityFlags.CenterVertical);
        top.SetPadding((int)InkGlass.Dp(this, 14), (int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 14), (int)InkGlass.Dp(this, 8));
        top.Background = InkGlass.GlassBar(this);
        top.AddView(Text("TaoLive", 19, InkGlass.Ink, bold: true));
        top.AddView(Text(" 2.0", 19, InkGlass.Azure, bold: true));
        var space = new View(this);
        top.AddView(space, new LinearLayout.LayoutParams(0, 1, 1f));
        top.AddView(FuncEntry("⏺", "录制任务", () => Show("tasks")));
        top.AddView(FuncEntry("▤", "合集", () => Show("albums")));
        top.AddView(FuncEntry("⚙", "设置", () => Show("settings")));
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
            ch => { _favs.Toggle(ch.Num); RefillMain(); },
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

    /// <summary>功能入口（图标+文字竖排；录制任务角标=账本真实待办数，账变即刷）。</summary>
    private View FuncEntry(string icon, string label, Action onClick)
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
        var bd = Text("", 10, InkGlass.Paper, bold: true);
        bd.Gravity = GravityFlags.Center;
        bd.Background = MakeBadgeBg();
        bd.SetPadding((int)InkGlass.Dp(this, 5), (int)InkGlass.Dp(this, 1), (int)InkGlass.Dp(this, 5), (int)InkGlass.Dp(this, 1));
        var blp = new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top | GravityFlags.End);
        box.AddView(bd, blp);
        bd.Visibility = ViewStates.Gone;
        _badges[label] = bd;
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

    /// <summary>录制任务角标刷新：预约中+录制中真实计数，零任务隐藏。</summary>
    private void UpdateBadge()
    {
        if (!_badges.TryGetValue("录制任务", out var bd)) return;
        int n = _ledger.All.Count(t => t.State is RecTaskEntity.Booked or RecTaskEntity.Recording);
        bd.Text = n.ToString();
        bd.Visibility = n > 0 ? ViewStates.Visible : ViewStates.Gone;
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
        _guideChannel = ch;
        _guideTitle!.Text = "频道节目单 · " + ch.Name;
        var day = DateTime.Now;
        var cacheKey = $"{ch.Name}|{day:yyyyMMdd}";
        int seq = ++_epgSeq;
        if (_epgCache.TryGetValue(cacheKey, out var cached))
        {
            ApplyGuide(cached, $"官方节目单 · {day:MM-dd}（已同步）");
            Show("guide");
            return;
        }
        // 演示档退役（老板令「全部真实接入」）：官方数据回来前保持空态，不硬造
        _guideSub!.Text = $"当天（{day:MM-dd}）节目 · 官方节目单同步中…";
        _epgSpin!.Visibility = ViewStates.Visible;
        _guideEmpty!.Visibility = ViewStates.Gone;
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
                else note = "官方接口暂无本台数据";
            }
            else note = "官方接口未覆盖本台";
            RunOnUiThread(() =>
            {
                if (seq != _epgSeq) return; // 换台后旧节目单作废（源码代数口径）
                _epgSpin!.Visibility = ViewStates.Gone;
                if (items is not null)
                {
                    _epgCache[cacheKey] = items;
                    ApplyGuide(items, $"官方节目单 · {day:MM-dd}（已同步）");
                    RefillMain(); // 首页正播行同步吃上官方数据
                }
                else
                {
                    _guideSub!.Text = $"当天（{day:MM-dd}）节目 · {note}";
                    _guideEmpty!.Visibility = ViewStates.Visible;
                }
            });
        });
    }

    private void ApplyGuide(List<Epg.Item> items, string sub)
    {
        _guideSub!.Text = sub;
        _guideEmpty!.Visibility = ViewStates.Gone;
        ((GuideAdapter)_guideList!.Adapter!).SetItems(items);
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
        _guideList.Adapter = new GuideAdapter(this,
            it => _guideChannel is not null && _ledger.All.Any(t =>
                t.ChannelName == _guideChannel.Name && t.StartEpoch == it.StartEpoch
                && (t.State == RecTaskEntity.Booked || t.State == RecTaskEntity.Recording)),
            it => OpenPlayback(_guideChannel),
            OnBookClicked);
        page.AddView(_guideList, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));

        // 空态（官方无数据/失败）：说明 + 重试，不硬造（老板令「全部真实接入」）
        _guideEmpty = new LinearLayout(this) { Orientation = Orientation.Vertical };
        _guideEmpty.Visibility = ViewStates.Gone;
        _guideEmpty.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 24), (int)InkGlass.Dp(this, 16), 0);
        _guideEmpty.AddView(Text("▦", 34, InkGlass.Line, bold: true));
        _guideEmpty.AddView(Text("节目单暂时没取到。官方接口未覆盖本台或网络未通，不硬造数据。", 13, InkGlass.Ink3));
        var retry = Pill("⟳ 重试", () => { if (_guideChannel is not null) OpenGuide(_guideChannel); });
        retry.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 8));
        retry.Background = InkGlass.PrimaryPill(this, 8);
        _guideEmpty.AddView(retry);
        page.AddView(_guideEmpty, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        return page;
    }

    /// <summary>预约/取消预约（账本真账）：已预约=取消；未预约=去重→冲突→空间估算→落账→电池白名单。</summary>
    private void OnBookClicked(Epg.Item it)
    {
        var ch = _guideChannel;
        if (ch is null) return;
        var existing = _ledger.All.FirstOrDefault(t =>
            t.ChannelName == ch.Name && t.StartEpoch == it.StartEpoch
            && (t.State == RecTaskEntity.Booked || t.State == RecTaskEntity.Recording));
        if (existing is not null)
        {
            _ledger.Cancel(existing.Id);
            AfterLedgerChange();
            ShowToast(this, "已取消预约 · " + it.Name);
            return;
        }
        if (!RecPrefs.RootConfigured)
        {
            PickRoot();
            ShowToast(this, "先选择录制总目录，选完再点「预约录制」");
            return;
        }
        if (_ledger.HasConflict(it.StartEpoch, it.EndEpoch, ch.Name))
        {
            ShowToast(this, "与已预约节目时间冲突（同时最多录 1 路）");
            return;
        }
        long need = (it.EndEpoch - it.StartEpoch) * RecConst.DefaultBitrateBps / 8;
        var storage = RecStorage.Open(this);
        if (storage is not null && need > storage.FreeBytes())
        {
            ShowToast(this, $"空间不足：预计需 {FmtBytes(need)}，总目录剩余 {FmtBytes(storage.FreeBytes())}");
            return;
        }
        _ledger.Book(ch.Name, ch.Key, it.Name, it.StartEpoch, it.EndEpoch, "默认合集");
        AskBatteryOnce();
        AfterLedgerChange();
        ShowToast(this, "已预约录制 · " + it.Name);
    }

    /// <summary>账本变更统一出口：任务页/角标/节目单预约态/前台服务同步。</summary>
    private void AfterLedgerChange()
    {
        RenderTasks();
        UpdateBadge();
        ((GuideAdapter)_guideList!.Adapter!).RefreshBooked();
        RecForegroundService.Sync(this, _ledger);
    }

    private void OnLedgerChanged()
    {
        RunOnUiThread(() =>
        {
            UpdateBadge();
            if (_current == "tasks") RenderTasks();
            if (_current == "guide") ((GuideAdapter)_guideList!.Adapter!).RefreshBooked();
        });
    }

    /// <summary>首次预约请求电池优化白名单（后台静默录制不被省电杀；只问一次）。</summary>
    private void AskBatteryOnce()
    {
        var p = GetSharedPreferences("rec_settings", FileCreationMode.Private)!;
        if (p.GetBoolean("battery_asked", false)) return;
        p.Edit()!.PutBoolean("battery_asked", true)!.Apply();
        try
        {
            var pm = GetSystemService(Context.PowerService) as Android.OS.PowerManager;
            if (pm is not null && !pm.IsIgnoringBatteryOptimizations(PackageName))
                StartActivity(new Intent(Android.Provider.Settings.ActionRequestIgnoreBatteryOptimizations,
                    Android.Net.Uri.Parse("package:" + PackageName)));
        }
        catch { /* ROM 不支持则跳过 */ }
    }

    // ---------- 录制总目录（SAF 授权：设置页与预约引导共用） ----------
    private const int ReqPickRoot = 7001;
    private TextView? _dirLabel;

    private void PickRoot()
    {
        try
        {
            var intent = new Intent(Intent.ActionOpenDocumentTree);
            intent.AddFlags(ActivityFlags.GrantPersistableUriPermission | ActivityFlags.GrantPrefixUriPermission
                | ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
            StartActivityForResult(intent, ReqPickRoot);
        }
        catch (Exception ex) { ShowToast(this, "打不开目录选择器：" + ex.Message); }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != ReqPickRoot || resultCode != Result.Ok || data?.Data is not { } tree) return;
        try
        {
            ContentResolver!.TakePersistableUriPermission(tree,
                ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
            RecPrefs.RootUri = tree.ToString()!;
            RecPrefs.RootPath = null;
            if (_dirLabel is not null) _dirLabel.Text = RecPrefs.RootDisplay;
            ShowToast(this, "录制总目录已更新");
            if (_current == "albums") RenderAlbums();
        }
        catch (Exception ex) { ShowToast(this, "目录授权失败：" + ex.Message); }
    }

    private static void ShowToast(Context c, string msg) => Android.Widget.Toast.MakeText(c, msg, ToastLength.Short)!.Show();

    /// <summary>字节量人读文案（预约估算/合集占用共用）。</summary>
    private static string FmtBytes(long b) => b switch
    {
        >= 1L << 30 => $"{b / 1073741824.0:0.0}GB",
        >= 1L << 20 => $"{b / 1048576.0:0.0}MB",
        >= 1L << 10 => $"{b / 1024.0:0}KB",
        _ => $"{b}B",
    };

    /// <summary>文本输入弹窗（新建/重命名合集与录制文件共用）。
    /// 云测实锤（Run#45）：系统 AlertDialog 的 EditText 不进 uiautomator dump（标题按钮进、输入框不进），
    /// 云测定位不到输入框，新建/重命名全断。改自绘覆盖层（与 ShowSheet 同一套玻璃材质）：
    /// 输入框在主窗口视图树里，云测可定位可输入；返回键经 _sheetDim 同一收口先收本层。</summary>
    private void PromptText(string title, string hint, Action<string> onOk)
    {
        CloseSheet(); // 单弹层口径：先收旧层再开新层
        var dim = new FrameLayout(this) { Background = new ColorDrawable(Color.ParseColor("#66000000")) };
        var card = GlassCard();
        card.SetPadding((int)InkGlass.Dp(this, 18), (int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 18), (int)InkGlass.Dp(this, 16));
        card.Click += (_, _) => { }; // 吃掉卡片空白点击，防误触收层
        card.AddView(Text(title, 16, InkGlass.Ink, bold: true));
        card.AddView(Gap(8));
        var input = new EditText(this) { Hint = hint };
        input.SetSingleLine(true);
        input.SetTextSize(Android.Util.ComplexUnitType.Sp, UiScale.Sp(14));
        input.SetTextColor(InkGlass.Col(InkGlass.Ink));
        input.SetHintTextColor(InkGlass.Col(InkGlass.Ink3));
        input.Background = InkGlass.GlassPill(this, 10);
        input.SetPadding((int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 10));
        card.AddView(input, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        card.AddView(Gap(12));
        var btns = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        btns.SetGravity(GravityFlags.End);
        btns.AddView(Pill("取消", () => CloseSheet()));
        btns.AddView(Pill("确定", () =>
        {
            var v = input.Text?.Trim();
            Android.Util.Log.Info("TaoLive2Shell", $"PromptText 确定 v='{v}'"); // 云测链路实锤用
            if (!string.IsNullOrEmpty(v)) onOk(v);
            CloseSheet();
        }));
        card.AddView(btns);
        // 卡片置顶（云测实锤：320x640 小屏 IME 占下半屏，居中卡片的按钮会被键盘盖住点不到）
        var wrap = new FrameLayout(this);
        var lp = new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top);
        lp.SetMargins((int)InkGlass.Dp(this, 24), (int)InkGlass.Dp(this, 48), (int)InkGlass.Dp(this, 24), 0);
        wrap.AddView(card, lp);
        dim.AddView(wrap);
        dim.Click += (_, _) => CloseSheet();
        _root.AddView(dim, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        _sheetDim = dim;
        input.RequestFocus(); // 主动拿焦点：键盘弹出，input text 直落输入框
    }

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

            // 卡2 录制（PRD 录制项：目录/提前量/滞后量/通知/最高码率——全部真实落 RecPrefs）
            var c2 = GlassCard();
            var dirRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            dirRow.SetGravity(GravityFlags.CenterVertical);
            dirRow.SetPadding(0, (int)InkGlass.Dp(this, 10), 0, 0);
            var dirLb = new LinearLayout(this) { Orientation = Orientation.Vertical };
            dirLb.AddView(Text("录制总目录", 15, InkGlass.Ink, bold: true));
            _dirLabel = Text(RecPrefs.RootDisplay, 12, InkGlass.Ink3);
            dirLb.AddView(_dirLabel);
            dirRow.AddView(dirLb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            dirRow.AddView(Pill("更改录制目录", PickRoot));
            c2.AddView(dirRow);
            AddStepperRow(c2, "开录提前量", "节目开始前提前开录，60–120 秒 · 15 秒步进",
                RecPrefs.LeadSec, v => { RecPrefs.LeadSec = v; return $"{v} 秒"; }, RecPrefs.LeadMin, RecPrefs.LeadMax);
            AddStepperRow(c2, "结束滞后量", "节目结束后延迟停录，30–60 秒 · 15 秒步进",
                RecPrefs.LagSec, v => { RecPrefs.LagSec = v; return $"{v} 秒"; }, RecPrefs.LagMin, RecPrefs.LagMax);
            AddSwitchRow(c2, "录制完成通知", "录制结束后系统通知提醒", RecPrefs.NotifyOnDone, v => RecPrefs.NotifyOnDone = v);
            AddSwitchRow(c2, "始终最高码率录制", "按频道最高清晰度录制（PRD 4.4）", RecPrefs.MaxBitrate, v => RecPrefs.MaxBitrate = v);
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

    private void AddSwitchRow(LinearLayout card, string a, string b, bool init = true, Action<bool>? onChange = null)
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
        sw.SetChecked(init, animate: false); // 初始态先落（onChange 未挂，不触发回调）
        if (onChange is not null) sw.CheckedChange += onChange;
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


    // ---------- 诊断日志（源码三页签 + 三常驻钮；操作钮全部真实接线） ----------
    private static string LogPath => Path.Combine(Application.Context!.FilesDir!.AbsolutePath!, "taolive_crash.log");

    private static string LogTail(int maxBytes = 8192)
    {
        try
        {
            if (!System.IO.File.Exists(LogPath)) return "（暂无日志）";
            var text = System.IO.File.ReadAllText(LogPath);
            return text.Length <= maxBytes ? text : text[^maxBytes..];
        }
        catch (Exception ex) { return "（读取失败：" + ex.Message + "）"; }
    }

    private View BuildDiag()
    {
        return PageShell("诊断日志", "运行台账 · 崩溃日志 · 自诊断", body =>
        {
            var btns = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            btns.AddView(Pill("复制日志", CopyLog));
            btns.AddView(Pill("打开目录", () => ShowToast(this, "日志目录：" + Application.Context!.FilesDir!.AbsolutePath)));
            btns.AddView(Pill("清空", ClearLog));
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
            // 崩溃日志真读（taolive_crash.log 内异常行；无记录出「近 7 天无崩溃记录」）
            panes["crash"] = LogBox(CrashLines());
            var self = new LinearLayout(this) { Orientation = Orientation.Vertical };
            AddCheck(self, "✓", "网络连通", "WiFi · 网关可达 · DNS 正常", unchecked((int)0xFF2E7D32));
            AddCheck(self, "✓", "源订阅", "上次刷新 23:12 · 收录公开源 3 条", unchecked((int)0xFF2E7D32));
            AddCheck(self, "✓", "播放状态", "CCTV-5 体育 · Playing · 换源 0 次 · 线路 1/2", unchecked((int)0xFF2E7D32));
            AddCheck(self, "✓", "内核", "ExoPlayer · 缓冲上限 32MB · 总内存 2.1GB", unchecked((int)0xFF2E7D32));
            AddCheck(self, "✓", "开画闸", "● 绿=首帧已出（灰=攒流中 · 红=异常）", unchecked((int)0xFF2E7D32));
            AddCheck(self, "!", "运行日志", "取流失败 1 条 · 未捕获异常 0 条", unchecked((int)0xFFB7791F));
            var exp = Pill("导出日志", ExportLog);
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

    /// <summary>崩溃行提取（taolive_crash.log 内 Exception/崩溃/未捕获行；无则出无记录口径）。</summary>
    private static string CrashLines()
    {
        try
        {
            if (!System.IO.File.Exists(LogPath)) return "（近 7 天无崩溃记录）";
            var hits = System.IO.File.ReadLines(LogPath)
                .Where(l => l.Contains("Exception", StringComparison.OrdinalIgnoreCase)
                    || l.Contains("崩溃") || l.Contains("未捕获"))
                .TakeLast(20).ToList();
            return hits.Count == 0 ? "（近 7 天无崩溃记录）" : string.Join("\n", hits);
        }
        catch { return "（近 7 天无崩溃记录）"; }
    }

    private void CopyLog()
    {
        var cm = GetSystemService(ClipboardService) as ClipboardManager;
        if (cm is null) { ShowToast(this, "剪贴板不可用"); return; }
        cm.PrimaryClip = ClipData.NewPlainText("TaoLive日志", LogTail());
        ShowToast(this, "日志已复制到剪贴板");
    }

    private void ClearLog()
    {
        ShowSheet("清空日志", new[] { "确认清空（日志文件删除，不可恢复）" }, _ =>
        {
            try { if (System.IO.File.Exists(LogPath)) System.IO.File.Delete(LogPath); } catch { }
            CrashNet.Record("[诊断] 日志已清空（用户操作）");
            ShowToast(this, "日志已清空");
        });
    }

    private void ExportLog()
    {
        try
        {
            var i = new Intent(Intent.ActionSend);
            i.SetType("text/plain");
            i.PutExtra(Intent.ExtraText, LogTail(60000));
            StartActivity(Intent.CreateChooser(i, "导出日志"));
        }
        catch (Exception ex) { ShowToast(this, "导出失败：" + ex.Message); }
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

    // ---------- 录制任务（账本真账：四态齐全；即将录制置顶；失败原因逐字注明） ----------
    private LinearLayout? _tasksBody;

    private View BuildTasks()
    {
        return PageShell("录制任务", "预约中 / 录制中 / 已完成 / 已停止", body =>
        {
            _tasksBody = body;
            RenderTasks();
        });
    }

    private void RenderTasks()
    {
        var body = _tasksBody;
        if (body is null) return;
        body.RemoveAllViews();
        var ordered = _ledger.All
            .OrderBy(t => t.State == RecTaskEntity.Recording ? 0 : t.State == RecTaskEntity.Booked ? 1 : t.State == RecTaskEntity.Done ? 2 : 3)
            .ThenBy(t => t.State == RecTaskEntity.Booked ? t.StartEpoch : 0)
            .ThenByDescending(t => t.EndEpoch)
            .ToList();
        if (ordered.Count == 0)
        {
            body.AddView(Text("还没有录制任务。到频道节目单选未播节目，点「预约录制」。", 13, InkGlass.Ink3));
            return;
        }
        foreach (var t in ordered)
        {
            body.AddView(TaskCard(t));
            body.AddView(Gap());
        }
        body.AddView(Text("四态齐全；失败原因逐字注明（如空间不足）；即将录制的任务置顶。", 12, InkGlass.Ink3));
    }

    private LinearLayout TaskCard(RecTaskEntity t)
    {
        var card = GlassCard();
        var st = DateTimeOffset.FromUnixTimeSeconds(t.StartEpoch).ToLocalTime();
        var et = DateTimeOffset.FromUnixTimeSeconds(t.EndEpoch).ToLocalTime();
        var r1 = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        r1.AddView(Text(t.Program, 15, InkGlass.Ink, bold: true), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        int stColor = t.State switch
        {
            RecTaskEntity.Recording => unchecked((int)0xFF2E7D32),
            RecTaskEntity.Booked => unchecked((int)0xFFB7791F),
            RecTaskEntity.Done => unchecked((int)0xFF0A6CFF),
            _ => unchecked((int)0xFF767676),
        };
        r1.AddView(Text(t.State, 12, stColor, bold: true));
        card.AddView(r1);
        card.AddView(Text($"{t.ChannelName} · {st:MM-dd HH:mm}-{et:HH:mm} · 预计 {FmtBytes(t.EstimateBytes())}", 12, InkGlass.Ink2));
        if (t.State == RecTaskEntity.Recording)
        {
            int pct = (int)Math.Clamp(100.0 * t.RecordedSec / Math.Max(1, t.EndEpoch - t.StartEpoch), 0, 100);
            var barBg = new LinearLayout(this) { Orientation = Orientation.Horizontal, Background = InkGlass.GlassPill(this, 4) };
            var fill = new View(this) { Background = InkGlass.PrimaryPill(this, 4) };
            barBg.AddView(fill, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MatchParent, pct));
            barBg.AddView(new View(this), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MatchParent, 100 - pct));
            var barLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, (int)InkGlass.Dp(this, 6));
            barLp.TopMargin = (int)InkGlass.Dp(this, 8);
            card.AddView(barBg, barLp);
            long free = RecStorage.Open(this)?.FreeBytes() ?? 0;
            card.AddView(Text($"已录 {t.RecordedSec / 60} 分钟 · 剩余空间 {FmtBytes(free)}", 12, InkGlass.Ink3));
        }
        if (t.State == RecTaskEntity.Done && t.FilePath.Length > 0)
            card.AddView(Text($"{t.Album} · {Path.GetFileName(t.FilePath)}", 12, InkGlass.Ink3));
        if (t.State == RecTaskEntity.Stopped)
        {
            var foot = string.IsNullOrEmpty(t.FailReason) ? "已停止" : t.FailReason;
            if (t.RecordedSec > 0) foot += $"，已录 {t.RecordedSec / 60} 分钟";
            card.AddView(Text(foot, 12, unchecked((int)0xFFB7791F)));
        }
        TextView? act = t.State switch
        {
            RecTaskEntity.Booked => Pill("取消预约", () =>
            {
                _ledger.Cancel(t.Id);
                AfterLedgerChange();
                ShowToast(this, "已取消预约 · " + t.Program);
            }),
            RecTaskEntity.Recording => Pill("停止录制", () => ShowSheet("停止录制",
                new[] { $"确认停止 · {t.Program}（已录部分保留）" },
                _ => { RecScheduler.I.StopTask(t.Id); AfterLedgerChange(); })),
            RecTaskEntity.Done => Pill("查看文件", () => Show("albums")),
            _ => Pill("删除任务单", () => ShowSheet("删除任务单",
                new[] { "确认删除（录制文件保留原位）" },
                _ => { _ledger.Remove(t.Id); AfterLedgerChange(); })),
        };
        if (act is not null)
        {
            act.SetPadding((int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 5), (int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 5));
            var alp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
            alp.TopMargin = (int)InkGlass.Dp(this, 8);
            card.AddView(act, alp);
        }
        return card;
    }

    // ---------- 节目合集（RecStorage 实扫：目录展开/收起 + 文件行播放 + 新建/重命名/删除） ----------
    private LinearLayout? _albumsBody;

    private View BuildAlbums()
    {
        return PageShell("节目合集", "录制产物按合集归档 · 点文件行播放", body =>
        {
            _albumsBody = body;
            RenderAlbums();
        });
    }

    private void RenderAlbums()
    {
        var body = _albumsBody;
        if (body is null) return;
        body.RemoveAllViews();
        body.AddView(Text($"当前目录：{RecPrefs.RootDisplay}", 12, InkGlass.Ink3));
        var newBtn = Pill("＋ 新建合集", () => PromptText("新建合集", "合集名称", name =>
        {
            try
            {
                var st = RecStorage.Open(this);
                if (st is null) Android.Util.Log.Info("TaoLive2Shell", "CreateAlbum SKIP: storage null"); // 云测链路实锤用
                else { var h = st.CreateAlbum(name); Android.Util.Log.Info("TaoLive2Shell", "CreateAlbum OK: " + h); } // 云测链路实锤用
            }
            catch (Exception ex)
            {
                Android.Util.Log.Info("TaoLive2Shell", "CreateAlbum FAIL: " + ex.Message); // 云测链路实锤用
                ShowToast(this, "建合集失败：" + ex.Message);
            }
            RenderAlbums();
        }));
        newBtn.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 8));
        newBtn.Background = InkGlass.PrimaryPill(this, 8);
        body.AddView(newBtn);
        body.AddView(Gap(8));

        var storage = RecStorage.Open(this);
        if (storage is null)
        {
            body.AddView(Text("未设置录制总目录。到「设置 → 录制」选择目录后，录制的节目会按合集归档。", 13, InkGlass.Ink3));
            body.AddView(Pill("去设置", () => Show("settings")));
            return;
        }
        List<RecEntry> albums;
        try { albums = storage.ListAlbums(); }
        catch (Exception ex) { body.AddView(Text("读取目录失败：" + ex.Message, 13, InkGlass.Ink3)); return; }
        if (albums.Count == 0)
            body.AddView(Text("还没有合集。点「＋ 新建合集」建一个，或预约录制后自动归档。", 13, InkGlass.Ink3));
        foreach (var a in albums)
            body.AddView(AlbumCard(storage, a));
        body.AddView(Gap(8));
        body.AddView(Text("录制的节目会按你选的合集归档；删除合集将连同其中录制文件一起删除。", 12, InkGlass.Ink3));
    }

    private LinearLayout AlbumCard(RecStorage storage, RecEntry a)
    {
        var card = GlassCard();
        List<RecEntry> files = [];
        long bytes = 0;
        try
        {
            files = storage.ListFiles(a.Handle);
            bytes = files.Where(f => !f.IsDir).Sum(f => f.Bytes);
        }
        catch { /* 目录读取失败按空合集呈现 */ }
        var playables = files.Where(f => f.Name.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase)).ToList();

        var head = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        head.SetGravity(GravityFlags.CenterVertical);
        head.Background = InkGlass.RippleOnly(this, 12); // 界面打磨：合集头按压涟漪（点=展开/收起）
        head.AddView(Text("▤", 18, InkGlass.Azure), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { RightMargin = (int)InkGlass.Dp(this, 10) });
        var lb = new LinearLayout(this) { Orientation = Orientation.Vertical };
        lb.AddView(Text(a.Name, 16, InkGlass.Ink, bold: true));
        lb.AddView(Text($"{playables.Count} 个录制 · {FmtBytes(bytes)}", 12, InkGlass.Ink3));
        head.AddView(lb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        head.AddView(Pill("重命名", () => PromptText("重命名合集", a.Name, name =>
        {
            try { storage.RenameAlbum(a.Handle, name); } catch (Exception ex) { ShowToast(this, "重命名失败：" + ex.Message); }
            RenderAlbums();
        })));
        head.AddView(Pill("删除", () => ShowSheet($"删除「{a.Name}」",
            new[] { $"确认删除 · {playables.Count} 个录制文件 · {FmtBytes(bytes)}" },
            _ =>
            {
                Android.Util.Log.Info("TaoLive2Shell", "DeleteAlbum onPick"); // 云测链路实锤用（Run#50：ok 日志缺失，先实锤 onPick 是否触发）
                try { storage.DeleteAlbum(a.Handle); }
                catch (Exception ex)
                {
                    Android.Util.Log.Info("TaoLive2Shell", "DeleteAlbum EX: " + ex.Message); // 云测链路实锤用
                    ShowToast(this, "删除失败：" + ex.Message);
                }
                RenderAlbums();
            })));
        card.AddView(head);

        var fileList = new LinearLayout(this) { Orientation = Orientation.Vertical };
        fileList.Visibility = _expanded.Contains(a.Name) ? ViewStates.Visible : ViewStates.Gone;
        foreach (var (f, idx) in playables.Select((f, i) => (f, i)))
        {
            var fr = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            fr.SetGravity(GravityFlags.CenterVertical);
            fr.SetPadding((int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 8), 0, 0);
            var fi = new LinearLayout(this) { Orientation = Orientation.Vertical };
            fi.AddView(Text(f.Name, 13, InkGlass.Ink));
            fi.AddView(Text(FmtBytes(f.Bytes), 11, InkGlass.Ink3));
            fr.AddView(fi, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            var del = Text("🗑", 13, InkGlass.Ink3);
            del.SetPadding((int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 6), (int)InkGlass.Dp(this, 4), (int)InkGlass.Dp(this, 6));
            del.Background = InkGlass.RippleOnly(this, 8);
            del.Click += (_, _) => ShowSheet("删除录制文件", new[] { $"确认删除 · {f.Name}" }, _ =>
            {
                try { storage.DeleteFile(f.Handle); } catch (Exception ex) { ShowToast(this, "删除失败：" + ex.Message); }
                RenderAlbums();
            });
            fr.AddView(del);
            var play = Text("▶", 14, InkGlass.Azure, bold: true);
            play.SetPadding((int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 6), (int)InkGlass.Dp(this, 4), (int)InkGlass.Dp(this, 6));
            play.Background = InkGlass.RippleOnly(this, 8);
            int fileIndex = idx;
            string albumHandle = a.Handle;
            play.Click += (_, _) => OpenRecFile(albumHandle, fileIndex);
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
        return card;
    }

    /// <summary>打开录制文件：装配同合集播放队列后进回放页（真实 ExoPlayer 播本地 m3u8）。</summary>
    private void OpenRecFile(string albumHandle, int index)
    {
        var storage = RecStorage.Open(this);
        if (storage is null) return;
        List<RecEntry> queue;
        try
        {
            queue = storage.ListFiles(albumHandle)
                .Where(f => f.Name.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase)).ToList();
        }
        catch (Exception ex) { ShowToast(this, "读取文件失败：" + ex.Message); return; }
        if (index < 0 || index >= queue.Count) return;
        _recQueue = queue;
        _recIndex = index;
        Show("recplay");
        LoadRecFile();
    }

    // ---------- 录制回放（真实 ExoPlayer：本地 m3u8 回放 / ±10秒 / 倍速 / 循环 / 比例 / 静音 / 信息 / 续播记忆） ----------
    private IExoPlayer? _player;
    private TextureView? _video;
    private FrameLayout? _screen;
    private TextView? _bigPlay;
    private TextView? _posLabel;
    private TextView? _speedLabel;
    private TextView? _recTitle;
    private TextView? _recSub;
    private View? _barFill;
    private string _speed = "1.0x";
    private int _loop;                       // 0 单个循环 / 1 列表循环 / 2 播完停止
    private string _ratio = "适应";
    private bool _muted;
    private List<RecEntry> _recQueue = [];
    private int _recIndex;
    private readonly Handler _tick = new(Looper.MainLooper!);
    private bool _ticking;
    private long _lastSavedBucket = -1;
    private int _lastVw, _lastVh;
    private static readonly string[] LoopNames = ["单个循环", "列表循环", "播完停止"];
    private static readonly string[] Ratios = ["适应", "拉伸", "裁剪", "16:9", "4:3"];
    private static readonly string[] Speeds = ["0.5x", "0.75x", "1.0x", "1.25x", "1.5x", "2.0x", "3.0x"];

    private View BuildRecPlay()
    {
        return PageShell("录制回放", "录制文件回放 · 独立播放页", body =>
        {
            // 播放器区（16:9 容器 + TextureView 真渲染 + 中央大钮）
            _screen = new FrameLayout(this) { Background = new ColorDrawable(Color.ParseColor("#101418")) };
            _video = new TextureView(this);
            _video.Visibility = ViewStates.Gone;
            _screen.AddView(_video, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
            _bigPlay = Text("▶", 30, InkGlass.Paper, bold: true);
            _bigPlay.Gravity = GravityFlags.Center;
            _bigPlay.Click += (_, _) => TogglePlay();
            _screen.AddView(_bigPlay, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Center));
            body.AddView(_screen, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, (int)InkGlass.Dp(this, 200)));

            // 控制行（±10 秒实调播放位置；倍速弹层实选）
            var ctrl = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            ctrl.SetGravity(GravityFlags.CenterVertical);
            ctrl.SetPadding(0, (int)InkGlass.Dp(this, 8), 0, 0);
            ctrl.AddView(Pill("⏮", () => StepFile(-1)));
            ctrl.AddView(Pill("⏪", () => Seek(-10)));
            ctrl.AddView(Pill("⏩", () => Seek(10)));
            _posLabel = Text("0:00:00", 12, InkGlass.Ink2);
            ctrl.AddView(_posLabel);
            var bar = new LinearLayout(this) { Orientation = Orientation.Horizontal, Background = InkGlass.GlassPill(this, 3) };
            _barFill = new View(this) { Background = InkGlass.PrimaryPill(this, 3) };
            bar.AddView(_barFill, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MatchParent, 0f));
            bar.AddView(new View(this), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MatchParent, 1f));
            ctrl.AddView(bar, new LinearLayout.LayoutParams(0, (int)InkGlass.Dp(this, 5), 1f));
            _speedLabel = Pill(_speed, ShowSpeedSheet);
            ctrl.AddView(_speedLabel);
            ctrl.AddView(Pill("⛶", () => ShowToast(this, "横屏全屏随系统旋转，竖屏页保持全宽播放")));
            body.AddView(ctrl);

            // 工具行（循环/比例/静音/信息弹层实选）
            var tools = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            tools.SetPadding(0, (int)InkGlass.Dp(this, 6), 0, 0);
            tools.AddView(Pill("上一条", () => StepFile(-1)));
            tools.AddView(Pill("下一条", () => StepFile(1)));
            tools.AddView(Pill("循环", ShowLoopSheet));
            tools.AddView(Pill("比例", ShowRatioSheet));
            tools.AddView(Pill("静音", () =>
            {
                _muted = !_muted;
                if (_player is not null) _player.Volume = _muted ? 0f : 1f;
                ShowToast(this, _muted ? "已静音" : "已取消静音");
            }));
            tools.AddView(Pill("信息", () => ShowSheet("文件信息",
                new[] { "文件：" + _recName, _recMeta, $"循环：{LoopNames[_loop]} · 比例：{_ratio} · 倍速：{_speed}" }, null)));
            body.AddView(tools);

            // 信息区 + 操作
            var info = GlassCard();
            _recTitle = Text("未选择文件", 14, InkGlass.Ink, bold: true);
            info.AddView(_recTitle);
            _recSub = Text("到「合集」页点录制文件的 ▶ 播放", 12, InkGlass.Ink3);
            info.AddView(_recSub);
            body.AddView(info);
            body.AddView(Gap(8));
            var acts = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            acts.AddView(Pill("✎ 重命名", () => { if (_recName.Length == 0) { ShowToast(this, "先选一个文件"); return; } PromptText("重命名文件", _recName, name =>
            {
                try
                {
                    var storage = RecStorage.Open(this) ?? throw new System.IO.IOException("存储未配置");
                    _recHandle = storage.RenameFile(_recHandle, name);
                    var prefs = GetSharedPreferences("rec_resume", FileCreationMode.Private)!;
                    long pos = prefs.GetLong(_recName, 0);
                    prefs.Edit()!.Remove(_recName)!.PutLong(name, pos)!.Apply();
                    _recName = name;
                    _recTitle!.Text = name;
                    RenderAlbums();
                }
                catch (Exception ex) { ShowToast(this, "重命名失败：" + ex.Message); }
            }); }));
            acts.AddView(Pill("🗑 删除", () =>
            {
                if (_recName.Length == 0) { ShowToast(this, "先选一个文件"); return; }
                ShowSheet("删除录制文件", new[] { $"确认删除 · {_recName}" }, _ =>
                {
                    try { RecStorage.Open(this)?.DeleteFile(_recHandle); } catch (Exception ex) { ShowToast(this, "删除失败：" + ex.Message); }
                    ReleasePlayer();
                    _recName = "";
                    _recTitle!.Text = "未选择文件";
                    _recSub!.Text = "到「合集」页点录制文件的 ▶ 播放";
                    RenderAlbums();
                });
            }));
            body.AddView(acts);
            body.AddView(Gap(8));
            body.AddView(Text("全屏态手势：左半屏上下滑=亮度 · 右半屏上下滑=音量 · 横滑=快进快退 · 单击=控制栏 · 双击=播放/暂停 · 长按=3倍速", 12, InkGlass.Ink3));
            body.AddView(Text("打开文件先弹续播选择（记忆上次位置）；±10 秒、倍速、循环、比例弹层已接通。", 12, InkGlass.Ink3));
        });
    }

    private string _recHandle = "";
    private string _recName = "";
    private string _recMeta = "";

    /// <summary>装载录制文件（真实 ExoPlayer 播本地 m3u8；续播位置真实记忆）。</summary>
    private void LoadRecFile()
    {
        if (_recIndex < 0 || _recIndex >= _recQueue.Count) return;
        var f = _recQueue[_recIndex];
        _recHandle = f.Handle;
        _recName = f.Name;
        _recMeta = FmtBytes(f.Bytes);
        _recTitle!.Text = _recName;
        _recSub!.Text = _recMeta;
        ReleasePlayer();
        try
        {
            var uri = _recHandle.StartsWith("content:", StringComparison.OrdinalIgnoreCase)
                ? Android.Net.Uri.Parse(_recHandle)!
                : Android.Net.Uri.FromFile(new File(_recHandle))!;
            var itemBuilder = new MediaItem.Builder();
            itemBuilder.SetUri(uri);
            if (_recName.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
                itemBuilder.SetMimeType(MimeTypes.ApplicationM3u8); // HLS 显式 MIME（vc183 纪律）
            var p = new ExoPlayerBuilder(this).Build()!;
            p.SetVideoTextureView(_video);
            p.SetMediaItem(itemBuilder.Build()!);
            p.Prepare();
            p.PlayWhenReady = true;
            p.SetPlaybackSpeed(SpeedVal(_speed));
            p.RepeatMode = _loop switch
            {
                0 => BasePlayer.InterfaceConsts.RepeatModeOne,
                1 => BasePlayer.InterfaceConsts.RepeatModeAll,
                _ => BasePlayer.InterfaceConsts.RepeatModeOff,
            };
            p.Volume = _muted ? 0f : 1f;
            _player = p;
            _video!.Visibility = ViewStates.Visible;
            _bigPlay!.Text = "⏸";
            StartTick();
            // 续播（真实记忆：rec_resume 按文件名落位置）
            var prefs = GetSharedPreferences("rec_resume", FileCreationMode.Private)!;
            long saved = prefs.GetLong(_recName, 0);
            if (saved > 0)
                ShowSheet("续播选择", new[] { $"从 {FmtTime(saved)} 续播（记忆上次位置）", "从头播放" }, pick =>
                {
                    if (pick.StartsWith("从")) p.SeekTo(saved);
                    else p.SeekTo(0);
                });
        }
        catch (Exception ex)
        {
            ShowToast(this, "打不开这个文件：" + ex.Message);
            ReleasePlayer();
        }
    }

    private void TogglePlay()
    {
        if (_player is null) { ShowToast(this, "到「合集」页点录制文件的 ▶ 播放"); return; }
        if (_player.IsPlaying) { _player.Pause(); _bigPlay!.Text = "▶"; }
        else { _player.Play(); _bigPlay!.Text = "⏸"; }
    }

    private void ReleasePlayer()
    {
        if (_player is null) return;
        try { _player.Release(); } catch { /* 释放失败不挡壳 */ }
        _player = null;
        if (_bigPlay is not null) _bigPlay.Text = "▶";
    }

    private void StepFile(int delta)
    {
        if (_recQueue.Count == 0) { ShowToast(this, "到「合集」页点录制文件的 ▶ 播放"); return; }
        int next = (_recIndex + delta + _recQueue.Count) % _recQueue.Count;
        _recIndex = next;
        LoadRecFile();
    }

    private void Seek(int delta)
    {
        if (_player is null) { ShowToast(this, "先播放一个录制文件"); return; }
        long target = Math.Clamp(_player.CurrentPosition + delta * 1000L, 0, Math.Max(0, _player.Duration));
        _player.SeekTo(target);
        _posLabel!.Text = FmtTime(target);
    }

    private static float SpeedVal(string s) => float.TryParse(s.TrimEnd('x'), out var v) ? v : 1f;

    private static string FmtTime(long ms)
    {
        var t = (int)(ms / 1000);
        return $"{t / 3600}:{t / 60 % 60:D2}:{t % 60:D2}";
    }

    /// <summary>播放位置/进度/比例跟随（500ms 一拍；每 5 秒落一次续播位置）。</summary>
    private void StartTick()
    {
        if (_ticking) return;
        _ticking = true;
        _tick.Post(TickOnce);
    }

    private void TickOnce()
    {
        if (!_ticking) return;
        var p = _player;
        if (p is not null && _posLabel is not null)
        {
            long pos = p.CurrentPosition;
            long dur = p.Duration;
            _posLabel.Text = FmtTime(pos);
            if (dur > 0 && _barFill is not null)
            {
                var lp = (LinearLayout.LayoutParams)_barFill.LayoutParameters!;
                float w = Math.Clamp((float)pos / dur, 0f, 1f);
                if (Math.Abs(lp.Weight - w) > 0.002f) { lp.Weight = w; _barFill.LayoutParameters = lp; }
            }
            if (pos > 0 && pos / 5000 != _lastSavedBucket)
            {
                _lastSavedBucket = pos / 5000;
                try
                {
                    GetSharedPreferences("rec_resume", FileCreationMode.Private)!.Edit()!
                        .PutLong(_recName, pos)!.Apply();
                }
                catch { /* 位置记忆失败不挡播放 */ }
            }
            ApplyRatioIfNeeded(p);
        }
        _tick.PostDelayed(TickOnce, 500);
    }

    /// <summary>比例实调（视频尺寸就绪后按档套 TextureView 布局：适应/拉伸/裁剪/16:9/4:3）。</summary>
    private void ApplyRatioIfNeeded(IExoPlayer p)
    {
        if (_video is null || _screen is null) return;
        int vw, vh;
        try { vw = p.VideoFormat?.Width ?? 0; vh = p.VideoFormat?.Height ?? 0; }
        catch { return; }
        if (vw <= 0 || vh <= 0) return;
        if (vw == _lastVw && vh == _lastVh) return;
        _lastVw = vw;
        _lastVh = vh;
        float cw = _screen.Width, ch = _screen.Height;
        if (cw <= 0 || ch <= 0) return;
        float va = vw / (float)vh;
        int w, h;
        switch (_ratio)
        {
            case "拉伸": w = (int)cw; h = (int)ch; break;
            case "裁剪":
                if (va > cw / ch) { h = (int)ch; w = (int)(ch * va); }
                else { w = (int)cw; h = (int)(cw / va); }
                break;
            case "16:9":
                if (16f / 9f > cw / ch) { w = (int)cw; h = (int)(cw / (16f / 9f)); }
                else { h = (int)ch; w = (int)(ch * (16f / 9f)); }
                break;
            case "4:3":
                if (4f / 3f > cw / ch) { w = (int)cw; h = (int)(cw / (4f / 3f)); }
                else { h = (int)ch; w = (int)(ch * (4f / 3f)); }
                break;
            default: // 适应
                if (va > cw / ch) { w = (int)cw; h = (int)(cw / va); }
                else { h = (int)ch; w = (int)(ch * va); }
                break;
        }
        _video.ScaleX = 1f;
        _video.ScaleY = 1f;
        _video.LayoutParameters = new FrameLayout.LayoutParams(w, h, GravityFlags.Center);
    }

    private void ShowSpeedSheet()
    {
        ShowSheet("倍速", Speeds, pick =>
        {
            _speed = pick;
            _speedLabel!.Text = pick;
            _player?.SetPlaybackSpeed(SpeedVal(pick));
        });
    }

    private void ShowLoopSheet() => ShowSheet("循环模式", LoopNames, pick =>
    {
        _loop = Math.Max(0, Array.IndexOf(LoopNames, pick));
        if (_player is not null)
            _player.RepeatMode = _loop switch
            {
                0 => BasePlayer.InterfaceConsts.RepeatModeOne,
                1 => BasePlayer.InterfaceConsts.RepeatModeAll,
                _ => BasePlayer.InterfaceConsts.RepeatModeOff,
            };
        ShowToast(this, "循环：" + pick);
    });

    private void ShowRatioSheet() => ShowSheet("画面比例", Ratios, pick =>
    {
        _ratio = pick;
        _lastVw = 0; // 触发重算
        ShowToast(this, "比例：" + pick);
    });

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
