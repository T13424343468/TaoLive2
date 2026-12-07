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
    ScreenOrientation = ScreenOrientation.Portrait,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden)]
public class MainActivity : Activity
{
    private FrameLayout _root = default!;
    private readonly Dictionary<string, View> _pages = new();
    private IReadOnlyList<Channel> _channels = [];
    private Favorites _favs = default!;
    private string _tab = "全部";
    private readonly ISet<string> _booked = new HashSet<string>();
    private readonly ISet<string> _expanded = new HashSet<string>();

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

    private void Show(string key)
    {
        foreach (var (k, v) in _pages) v.Visibility = k == key ? ViewStates.Visible : ViewStates.Gone;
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
        t.SetTextSize(Android.Util.ComplexUnitType.Sp, sizeSp);
        t.SetTextColor(InkGlass.Col(color));
        if (bold) t.SetTypeface(t.Typeface, TypefaceStyle.Bold);
        return t;
    }

    private TextView Pill(string label, Action onClick, float sizeSp = 12)
    {
        var b = Text(label, sizeSp, InkGlass.Azure);
        b.SetPadding((int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 6), (int)InkGlass.Dp(this, 10), (int)InkGlass.Dp(this, 6));
        b.Background = InkGlass.GlassPill(this, 10);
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
    private ListView _list = default!;
    private ListView? _guideList;
    private TextView? _guideTitle;
    private TextView? _guideSub;
    private Channel? _guideChannel;
    private LinearLayout? _emptyBox;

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

        // 频道列表（双入口：点行=播放；行尾节目单图标=进节目单）
        _list = new ListView(this) { Divider = null };
        _list.Adapter = new ChannelAdapter(this, _channels, _favs, () => _tab,
            ch => Show("player"),
            ch => { _favs.Toggle(ch.Name); RefillMain(); },
            ch => { _guideChannel = ch; OpenGuide(ch); });
        // 空态
        _emptyBox = new LinearLayout(this) { Orientation = Orientation.Vertical };
        _emptyBox.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 24), (int)InkGlass.Dp(this, 16), 0);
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
        if (empty) ((TextView)_emptyBox!.GetChildAt(0)!).Text = ad.EmptyText;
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
        }
    }

    // ---------- 节目单（频道子级：入口=首页频道行尾节目单图标，进该台；只出当天） ----------
    private void OpenGuide(Channel ch)
    {
        _guideTitle!.Text = "频道节目单 · " + ch.Name;
        _guideSub!.Text = $"当前频道的当天（{DateTime.Now:MM-dd}）节目（节目单是频道的子级数据）";
        ((GuideAdapter)_guideList!.Adapter!).Refill(ch);
        Show("guide");
    }

    private View BuildGuide()
    {
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var head = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        head.SetGravity(GravityFlags.CenterVertical);
        head.SetPadding((int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 14), (int)InkGlass.Dp(this, 16), (int)InkGlass.Dp(this, 12));
        head.Background = InkGlass.GlassBar(this);
        var back = Text("‹ 返回", 14, InkGlass.Azure);
        back.SetPadding(0, 0, (int)InkGlass.Dp(this, 10), 0);
        back.Click += (_, _) => Show("home");
        head.AddView(back);
        var tt = new LinearLayout(this) { Orientation = Orientation.Vertical };
        _guideTitle = Text("频道节目单 · CCTV-1 综合", 18, InkGlass.Ink, bold: true);
        _guideSub = Text("", 12, InkGlass.Ink3);
        tt.AddView(_guideTitle);
        tt.AddView(_guideSub);
        head.AddView(tt);
        page.AddView(head, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        _guideList = new ListView(this) { Divider = null };
        _guideList.Adapter = new GuideAdapter(this, Epg.Demo("CCTV-1 综合"),
            it => Show("player"),
            it =>
            {
                if (_booked.Remove(it.Time)) ShowToast(this, "已取消预约");
                else { _booked.Add(it.Time); ShowToast(this, "已预约录制 · " + it.Name); }
                ((GuideAdapter)_guideList!.Adapter!).NotifyDataSetChanged();
            });
        page.AddView(_guideList, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));
        return page;
    }

    private static void ShowToast(Context c, string msg) => Android.Widget.Toast.MakeText(c, msg, ToastLength.Short)!.Show();

    // ---------- 设置 ----------
    private View BuildSettings()
    {
        return PageShell("设置", "手势版：系统侧滑返回关闭本页", body =>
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

            // 卡3 运维入口
            var c3 = GlassCard();
            AddEntryRow(c3, "运行统计", null, () => ShowToast(this, "原型演示：打开运行统计（起播窗卡顿/视频停滞/换源恢复出画等聚合台账）"));
            AddEntryRow(c3, "诊断日志", "运行台账 · 崩溃日志 · 自诊断", () => Show("diag"));
            AddEntryRow(c3, "进阶调优", null, () => ShowToast(this, "原型演示：打开进阶调优（内核开关与阈值）"));
            AddEntryRow(c3, "关于·开源许可", null, () => ShowToast(this, "原型演示：打开关于·开源许可"));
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
        row.AddView(new Switch(this) { Checked = true });
        card.AddView(row);
    }

    private void AddStepperRow(LinearLayout card, string a, string b, int init, Func<int, string> fmt, int min, int max)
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
        minus.SetPadding((int)InkGlass.Dp(this, 8), 0, (int)InkGlass.Dp(this, 8), 0);
        minus.Click += (_, _) => { if (val > min) { val -= 15; vLabel.Text = fmt(val); } };
        var plus = Text("＋", 16, InkGlass.Azure, bold: true);
        plus.SetPadding((int)InkGlass.Dp(this, 8), 0, (int)InkGlass.Dp(this, 8), 0);
        plus.Click += (_, _) => { if (val < max) { val += 15; vLabel.Text = fmt(val); } };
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
                    var barBg = new View(this) { Background = InkGlass.GlassPill(this, 4) };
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
                    play.SetPadding((int)InkGlass.Dp(this, 12), 0, (int)InkGlass.Dp(this, 4), 0);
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

    // ---------- 录制回放（v3.0 独立设计；v3.1 完整本地回放——壳层先落结构，交互随细化轮补齐） ----------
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

            // 控制行
            var ctrl = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            ctrl.SetGravity(GravityFlags.CenterVertical);
            ctrl.SetPadding(0, (int)InkGlass.Dp(this, 8), 0, 0);
            ctrl.AddView(Pill("⏮", () => ShowToast(this, "上一条")));
            ctrl.AddView(Pill("⏪", () => ShowToast(this, "后退10秒")));
            ctrl.AddView(Pill("⏩", () => ShowToast(this, "前进10秒")));
            ctrl.AddView(Text("00:00", 12, InkGlass.Ink2));
            var bar = new View(this) { Background = InkGlass.GlassPill(this, 3) };
            ctrl.AddView(bar, new LinearLayout.LayoutParams(0, (int)InkGlass.Dp(this, 5), 1f));
            ctrl.AddView(Text("0:00:00", 12, InkGlass.Ink2));
            ctrl.AddView(Pill("1.0x", () => ShowToast(this, "倍速弹层（0.5/0.75/1.0/1.25/1.5/2.0/3.0）")));
            ctrl.AddView(Pill("⛶", () => ShowToast(this, "全屏/退出全屏")));
            body.AddView(ctrl);

            // 工具行
            var tools = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            tools.SetPadding(0, (int)InkGlass.Dp(this, 6), 0, 0);
            tools.AddView(Pill("上一条", () => ShowToast(this, "上一条（同目录连播）")));
            tools.AddView(Pill("下一条", () => ShowToast(this, "下一条（同目录连播）")));
            tools.AddView(Pill("循环", () => ShowToast(this, "循环模式（单个循环/列表循环/播完停止）")));
            tools.AddView(Pill("比例", () => ShowToast(this, "画面比例（适应/拉伸/裁剪/16:9/4:3）")));
            tools.AddView(Pill("静音", () => ShowToast(this, "静音/取消静音")));
            tools.AddView(Pill("信息", () => ShowToast(this, "文件信息")));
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
            body.AddView(Text("打开文件先弹续播选择（记忆上次位置）；±10 秒、倍速、循环、比例弹层随交互细化轮补齐。", 12, InkGlass.Ink3));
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
        var wrap = new FrameLayout(this);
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
