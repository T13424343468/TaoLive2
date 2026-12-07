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
/// 页面：新主界面（页签+频道列表+收藏）/ 节目单 / 设置 / 录制任务 / 合集 / 播放页占位（IPlaybackHost 缝）。
/// 材质：水玻璃·瓷釉（InkGlass，原型 v3.3 口径）。
/// </summary>
[Activity(Label = "TaoLive 2.0", MainLauncher = true, Exported = true,
    LaunchMode = LaunchMode.SingleTask,
    ScreenOrientation = ScreenOrientation.Portrait,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden)]
public class MainActivity : Activity
{
    private FrameLayout _root = default!;
    private readonly Dictionary<string, View> _pages = new();
    private IReadOnlyList<Channel> _channels = [];
    private Favorites _favs = default!;
    private string _tab = "全部";

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        _channels = Catalog.Build();
        _favs = new Favorites(GetDir("data", FileCreationMode.Private)!.AbsolutePath);

        _root = new FrameLayout(this);
        InkGlass.ApplyPorcelainBackdrop(_root);
        SetContentView(_root, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        _pages["home"] = BuildHome();
        _pages["guide"] = BuildGuide();
        _pages["settings"] = BuildSettings();
        _pages["tasks"] = BuildTasks();
        _pages["albums"] = BuildAlbums();
        _pages["player"] = BuildPlayerPlaceholder();
        foreach (var p in _pages.Values)
        {
            p.Visibility = ViewStates.Gone;
            _root.AddView(p);
        }
        Show("home");
    }

    private void Show(string key)
    {
        foreach (var (k, v) in _pages) v.Visibility = k == key ? ViewStates.Visible : ViewStates.Gone;
    }

    private LinearLayout PageShell(string title, string subtitle, Action<LinearLayout> buildBody, bool withBack = true)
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
            back.SetPadding(0, 0, (int)InkGlass.Dp(this, 10), 0);
            back.Click += (_, _) => Show("home");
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
        page.AddView(body, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));
        return page;
    }

    private TextView Text(string s, float sizeSp, int color, bool bold = false)
    {
        var t = new TextView(this) { Text = s };
        t.SetTextSize(Android.Util.ComplexUnitType.Sp, sizeSp);
        t.SetTextColor(InkGlass.Col(color));
        if (bold) t.SetTypeface(t.Typeface, TypefaceStyle.Bold);
        return t;
    }

    // ---------- 新主界面 ----------
    private View BuildHome()
    {
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };

        // 顶部应用栏（功能入口置顶，玻璃）
        var top = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        top.SetGravity(GravityFlags.CenterVertical);
        top.SetPadding((int)InkGlass.Dp(this, 14), (int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 14), (int)InkGlass.Dp(this, 8));
        top.Background = InkGlass.GlassBar(this);
        top.AddView(Text("TaoLive", 19, InkGlass.Ink, bold: true));
        top.AddView(Text(" 2.0", 19, InkGlass.Azure, bold: true));
        var space = new View(this) { };
        top.AddView(space, new LinearLayout.LayoutParams(0, 1, 1f));
        foreach (var (label, key) in new[] { ("录制任务", "tasks"), ("合集", "albums"), ("设置", "settings") })
        {
            var b = Text(label, 12, InkGlass.Azure);
            b.SetPadding((int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 6), (int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 6));
            b.Background = InkGlass.GlassPill(this, 10);
            string target = key;
            b.Click += (_, _) => Show(target);
            top.AddView(b);
        }
        page.AddView(top, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // 页签行（源码 ListTabs 口径：全部/收藏/央视/卫视/地方台/海外）
        var tabsRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        tabsRow.SetGravity(GravityFlags.CenterVertical);
        tabsRow.SetPadding((int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 6), (int)InkGlass.Dp(this, 8), (int)InkGlass.Dp(this, 6));
        tabsRow.Background = InkGlass.GlassBar(this);
        var tabViews = new List<TextView>();
        foreach (var t in new[] { "全部", "收藏", "央视", "卫视", "地方台", "海外" })
        {
            var tv = Text(t, 13, InkGlass.Ink2);
            tv.Gravity = GravityFlags.Center;
            tv.SetPadding(0, (int)InkGlass.Dp(this, 8), 0, (int)InkGlass.Dp(this, 8));
            string tabName = t;
            tv.Click += (_, _) => { _tab = tabName; RenderTabs(tabViews); ((ChannelAdapter)_list.Adapter!).Refill(); };
            tabsRow.AddView(tv, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            tabViews.Add(tv);
        }
        RenderTabs(tabViews);
        page.AddView(tabsRow, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // 频道列表
        _list = new ListView(this) { Divider = null };
        _list.Adapter = new ChannelAdapter(this, _channels, _favs, () => _tab,
            ch => { ((GuideAdapter)_guideList!.Adapter!).Refill(ch); Show("guide"); },
            ch => { _favs.Toggle(ch.Name); ((ChannelAdapter)_list.Adapter!).Refill(); });
        page.AddView(_list, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));
        return page;
    }

    private ListView _list = default!;
    private ListView? _guideList;

    private void RenderTabs(List<TextView> tabViews)
    {
        foreach (var tv in tabViews)
        {
            bool on = tv.Text == _tab;
            tv.SetTextColor(InkGlass.Col(on ? InkGlass.Azure : InkGlass.Ink2));
            tv.Paint!.FakeBoldText = on;
        }
    }

    // ---------- 节目单 ----------
    private View BuildGuide()
    {
        _guideList = new ListView(this) { Divider = null };
        _guideList.Adapter = new GuideAdapter(this, Epg.Demo("CCTV-1 综合"));
        return PageShell("频道节目单", "当前频道的当天节目（节目单是频道的子级数据）", body =>
        {
            body.RemoveAllViews();
            body.AddView(_guideList, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        });
    }

    // ---------- 设置 ----------
    private View BuildSettings()
    {
        return PageShell("设置", "手势版：系统侧滑返回本页", body =>
        {
            body.AddView(Card("通用", ("开机自启", "默认开启 · 长按跳系统自启管理"), ("预检握手", "起播前先验线路可用，减少黑屏等待"), ("源订阅", "自动收录公开源 · 长按立即刷新")));
            body.AddView(Card("录制", ("开录提前量", "节目开始前提前开录，60–120 秒 · 15 秒步进"), ("结束后后置", "节目结束后延迟停录，30–60 秒 · 15 秒步进")));
            var dirCard = GlassRow("录制总目录", "/storage/emulated/0/TaoLive录制/");
            var btn = Text("更改录制目录", 13, InkGlass.Azure);
            btn.SetPadding((int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 6), (int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 6));
            btn.Background = InkGlass.GlassPill(this, 8);
            dirCard.AddView(btn);
            body.AddView(dirCard);
        });
    }

    private LinearLayout Card(string title, params (string a, string b)[] rows)
    {
        var card = new LinearLayout(this) { Orientation = Orientation.Vertical };
        card.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 12));
        card.Background = InkGlass.GlassCard(this);
        InkGlass.Elevate(card);
        card.AddView(Text(title, 15, InkGlass.Ink, bold: true));
        foreach (var (a, b) in rows)
        {
            var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            row.SetGravity(GravityFlags.CenterVertical);
            row.SetPadding(0, (int)InkGlass.Dp(this, 10), 0, 0);
            var lb = new LinearLayout(this) { Orientation = Orientation.Vertical };
            lb.AddView(Text(a, 15, InkGlass.Ink, bold: true));
            lb.AddView(Text(b, 12, InkGlass.Ink3));
            row.AddView(lb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            var sw = new Switch(this) { Checked = true };
            row.AddView(sw);
            card.AddView(row);
        }
        return card;
    }

    private LinearLayout GlassRow(string a, string b)
    {
        var card = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        card.SetGravity(GravityFlags.CenterVertical);
        card.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 12));
        card.Background = InkGlass.GlassCard(this);
        InkGlass.Elevate(card);
        var lb = new LinearLayout(this) { Orientation = Orientation.Vertical };
        lb.AddView(Text(a, 15, InkGlass.Ink, bold: true));
        lb.AddView(Text(b, 12, InkGlass.Ink3));
        card.AddView(lb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        return card;
    }

    // ---------- 录制任务 ----------
    private View BuildTasks()
    {
        return PageShell("录制任务", "预约中 / 录制中 / 已完成 / 已停止", body =>
        {
            foreach (var t in TaskSeed.Demo())
            {
                var card = new LinearLayout(this) { Orientation = Orientation.Vertical };
                card.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 12), (int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 12));
                card.Background = InkGlass.GlassCard(this);
                InkGlass.Elevate(card);
                var r1 = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                r1.SetGravity(GravityFlags.CenterVertical);
                r1.AddView(Text(t.Name, 15, InkGlass.Ink, bold: true));
                var sp = new View(this);
                r1.AddView(sp, new LinearLayout.LayoutParams(0, 1, 1f));
                r1.AddView(Text(t.State, 12, t.State == "录制中" ? Color.ParseColor("#2E7D32") : InkGlass.Ink3, bold: true));
                card.AddView(r1);
                card.AddView(Text($"{t.Channel} · {t.Detail}", 12, InkGlass.Ink2));
                var gap = new View(this);
                body.AddView(card);
                body.AddView(gap, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, (int)InkGlass.Dp(this, 10)));
            }
        }, withBack: true);
    }

    // ---------- 合集 ----------
    private View BuildAlbums()
    {
        return PageShell("节目合集", "当前目录：/storage/emulated/0/TaoLive录制/", body =>
        {
            foreach (var a in AlbumSeed.Demo())
            {
                var card = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                card.SetGravity(GravityFlags.CenterVertical);
                card.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 14), (int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 14));
                card.Background = InkGlass.GlassCard(this);
                InkGlass.Elevate(card);
                var lb = new LinearLayout(this) { Orientation = Orientation.Vertical };
                lb.AddView(Text(a.Name, 16, InkGlass.Ink, bold: true));
                lb.AddView(Text($"{a.Files} 个文件 · {a.Size}", 12, InkGlass.Ink3));
                card.AddView(lb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
                card.AddView(Text("›", 20, InkGlass.Ink3));
                var gap = new View(this);
                body.AddView(card);
                body.AddView(gap, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, (int)InkGlass.Dp(this, 10)));
            }
        });
    }

    // ---------- 播放页占位（直播播放整体搬入的缝） ----------
    private View BuildPlayerPlaceholder()
    {
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };
        page.SetGravity(GravityFlags.Center);
        page.SetBackgroundColor(Color.Black);
        var tip = Text("直播播放页\n（底层与现有界面整体搬入，壳层不重复实现）", 15, Color.ParseColor("#5E6B78"));
        tip.Gravity = GravityFlags.Center;
        page.AddView(tip);
        var back = Text("‹ 返回", 14, Color.ParseColor("#8AB4FF"));
        back.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 24), 0, 0);
        back.Click += (_, _) => Show("home");
        var wrap = new FrameLayout(this) { };
        wrap.AddView(back, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top));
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
