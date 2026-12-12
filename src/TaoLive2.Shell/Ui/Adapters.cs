using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using TaoLive2.Shell.Data;
using TaoLive2.Shell.Material;

namespace TaoLive2.Shell;

/// <summary>
/// 频道列表适配器（新主界面）：行序对齐原型/源码 BuildRowHolder——台标 → 台号（3 位宽）→ 星标 → 台名块（台名+N路）→ 正在播 → 节目单图标钮。
/// 页签过滤走 Catalog.Filter（源码 ListTabs 一比一口径），Refill() 按当前页签重灌；全部页签无信号分组置底带分组头。
/// </summary>
public sealed class ChannelAdapter : BaseAdapter<object>
{
    private sealed class Holder : Java.Lang.Object
    {
        public TextView Logo = default!, Num = default!, Name = default!, Sub = default!;
        public ImageView LogoImg = default!, Star = default!; // 星标矢量图标（老板令「软件内图标」）
        public LinearLayout LiveBox = default!;
        public View LiveDot = default!; // 绿点改固定尺寸圆点控件（2026-12-09 老板令「绿点和右侧文字还是没对齐」）
        public TextView LiveName = default!;
        public ImageView GuideBtn = default!; // 节目单矢量图标钮
        public Channel? Ch;
        public int Pos;   // 当前绑定行号（视图复用，拖动拿行必须跟绑定走）
    }

    private sealed class Row
    {
        public bool IsHeader;
        public string Header = "";
        public Channel? Ch;
    }

    private readonly Context _ctx;
    private readonly IReadOnlyList<Channel> _all;
    private readonly Favorites _favs;
    private readonly Func<string> _getTab;
    private readonly Action<Channel> _onOpen;
    private readonly Action<Channel> _onToggleFav;
    private readonly Action<Channel> _onGuide;
    private readonly ChannelListView _list;
    private List<Row> _rows = [];

    /// <summary>拖动排序开关（仅收藏页签开：长按已收藏台=拿起拖动，源码 vc146 口径）。</summary>
    public bool DragEnabled { get; set; }
    public Action<int, int>? OnMoveFav { get; set; }   // (from, to) 收藏顺序表换位
    public Action? DragStarted { get; set; }           // 拿起（收抽屉等壳层联动）
    public Action? DragFinished { get; set; }          // 落位/取消
    private int _dragPos = -1;
    private View? _dragView;

    public ChannelAdapter(Context ctx, IReadOnlyList<Channel> channels, Favorites favs,
        Func<string> getTab, Action<Channel> onOpen, Action<Channel> onToggleFav, Action<Channel> onGuide,
        ChannelListView list)
    {
        _ctx = ctx; _all = channels; _favs = favs;
        _getTab = getTab; _onOpen = onOpen; _onToggleFav = onToggleFav; _onGuide = onGuide;
        _list = list;
        Refill();
    }

    /// <summary>当前页签空态文案（原型口径：收藏空/海外空/分类空）。</summary>
    public string EmptyText => _getTab() switch
    {
        "收藏" => "收藏夹是空的，长按频道可收藏",
        "海外" => "「海外」页签暂无频道（专项台与海外台均归此页签，源库未灌入时不硬造）。",
        _ => "该分类暂无频道",
    };

    /// <summary>正式 EPG 正播行查表（官方数据已同步的台返回节目名；未同步回落演示档）。</summary>
    public Func<Channel, string?>? LiveLookup { get; set; }

    /// <summary>按当前页签重灌；收藏页签按 favoriteOrder 收藏先后顺次铺开（源码口径）。</summary>
    public void Refill()
    {
        var favSet = new HashSet<int>(_favs.Order);
        var filtered = Catalog.Filter(_all, _getTab(), favSet).ToList();
        if (_getTab() == "收藏")
        {
            var byOrder = new List<Channel>();
            foreach (var num in _favs.Order)
                foreach (var c in filtered)
                    if (c.Num == num && !byOrder.Contains(c)) { byOrder.Add(c); break; }
            filtered = byOrder;
        }
        _rows = [];
        bool deadHeadDone = false;
        foreach (var c in filtered)
        {
            if (_getTab() == "全部" && c.Dead && !deadHeadDone)
            {
                _rows.Add(new Row { IsHeader = true, Header = "── 无信号分组 ──" });
                deadHeadDone = true;
            }
            _rows.Add(new Row { Ch = c });
        }
        NotifyDataSetChanged();
    }

    public override object this[int position] => _rows[position];
    public override int Count => _rows.Count;
    public override long GetItemId(int position) => position;

    /// <summary>行号→频道（节目单随屏拉取用；表头行/越界返回 null）。</summary>
    public Channel? ChannelAt(int position) => position >= 0 && position < _rows.Count ? _rows[position].Ch : null;

    public override View GetView(int position, View? convertView, ViewGroup? parent)
    {
        var row = _rows[position];
        if (row.IsHeader)
        {
            var h = convertView as TextView;
            if (h is null || h.Id != 1)
            {
                h = new TextView(_ctx) { Id = 1 };
                h.SetTextSize(Android.Util.ComplexUnitType.Sp, UiScale.Sp(12));
                h.SetTextColor(InkGlass.Col(InkGlass.Ink3));
                h.SetPadding((int)InkGlass.Dp(_ctx, 4), (int)InkGlass.Dp(_ctx, 10), 0, (int)InkGlass.Dp(_ctx, 4));
            }
            h.Text = row.Header;
            return h;
        }

        var ch = row.Ch!;
        LinearLayout v;
        Holder ho;
        if (convertView is LinearLayout reuse && reuse.Id == 2 && reuse.Tag is Holder hold)
        {
            v = reuse; ho = hold;
        }
        else
        {
            v = CreateRow(out ho);
            v.Id = 2;
            v.Tag = ho;
            v.Click += (_, _) => { if (ho.Ch is not null) _onOpen(ho.Ch); };
            v.LongClick += (_, e) =>
            {
                // 源码口径：长按频道可收藏（600ms 系统长按）；已收藏长按=拿起拖动（vc146）
                if (ho.Ch is null) { e.Handled = true; return; }
                if (DragEnabled && _getTab() == "收藏" && _favs.IsFav(ho.Ch.Num))
                {
                    StartDrag(ho.Pos, v);
                }
                else if (!_favs.IsFav(ho.Ch.Num))
                {
                    _onToggleFav(ho.Ch);
                }
                e.Handled = true;
            };
            ho.Star.Click += (_, _) => { if (ho.Ch is not null) _onToggleFav(ho.Ch); };
            ho.GuideBtn.Click += (_, _) => { if (ho.Ch is not null) _onGuide(ho.Ch); };
        }
        ho.Ch = ch;
        ho.Pos = position;

        bool dead = ch.Dead;
        bool fav = _favs.IsFav(ch.Num);
        // 真实台标（LogoMap 命中=随包 PNG；映射外=首字占位，源码 v4 口径）
        var bmp = dead ? null : ChannelLogos.Bitmap(ch.Name);
        if (bmp is not null)
        {
            ho.LogoImg.Visibility = ViewStates.Visible;
            ho.Logo.Visibility = ViewStates.Gone; // Gone 不占位：占位块与真台标同宽同位，行头不错位（真机 025/026 vs 028/029 错位实锤）
            ho.LogoImg.SetImageBitmap(bmp);
        }
        else
        {
            ho.LogoImg.Visibility = ViewStates.Gone;
            ho.Logo.Visibility = dead ? ViewStates.Invisible : ViewStates.Visible;
            ho.Logo.Text = dead ? "" : ch.Name[..1].ToString();
        }
        ho.Num.Text = ch.Num.ToString("D3");
        SetStar(ho.Star, fav); // 矢量星标（老板令「软件内图标」）
        ho.Name.Text = ch.Name;
        ho.Sub.Text = dead ? "无信号" : $"{ch.Sources.Length}路";
        ho.LiveBox.Visibility = dead ? ViewStates.Gone : ViewStates.Visible;
        if (!dead)
        {
            // 正式 EPG（老板令「全部真实接入」）：官方数据已同步的台出节目名；未同步不硬造，出重试提示
            var official = LiveLookup?.Invoke(ch);
            ho.LiveName.Text = official ?? "⟳ 节目单暂时没取到 · 点重试";
            ho.LiveName.SetTextColor(InkGlass.Col(official is null ? InkGlass.Azure : InkGlass.Ink2));
            // 绿点对齐随绑定即时重算（2026-12-09 老板令「首页列表绿点没对齐」）：回收行换文案但尺寸不变时
            // LayoutChange 不触发，残留上一行文案算出的平移=陈旧对齐「还差一点」实锤；绑定后直接重对齐，
            // 新建行高度未定时此处早退，仍由 LayoutChange 兜底
            AlignDotToTextCenter(ho.LiveDot, ho.LiveName);
        }
        ho.GuideBtn.Visibility = dead ? ViewStates.Gone : ViewStates.Visible;
        return v;
    }

    // ---------- 拖动排序（vc146：拿起浮起/跟手/压位换位/贴缘自滚/松手落位） ----------
    private void StartDrag(int pos, View v)
    {
        _dragPos = pos;
        _dragView = v;
        Lift(v, true);
        v.PerformHapticFeedback(FeedbackConstants.LongPress);
        _list.DragMode = true;
        DragStarted?.Invoke();
    }

    /// <summary>拖动跟手：y → 目标行，压位实时换位；贴缘自滚。</summary>
    public bool DragMove(int y)
    {
        if (_dragPos < 0) return false;
        int edge = (int)InkGlass.Dp(_ctx, 48);
        if (y < edge) _list.SmoothScrollBy(-(int)InkGlass.Dp(_ctx, 14), (int)InkGlass.Dp(_ctx, 40));
        else if (y > _list.Height - edge) _list.SmoothScrollBy((int)InkGlass.Dp(_ctx, 14), (int)InkGlass.Dp(_ctx, 40));

        int target = _list.PointToPosition(_list.Width / 2, y);
        if (target == -1 || target == _dragPos) return false;
        OnMoveFav?.Invoke(_dragPos, target);
        _dragPos = target;
        // 换位重灌后重新拿起新位视图（丝滑落位由重绘承担）
        if (_dragView is not null) { _dragView.ScaleX = 1f; _dragView.ScaleY = 1f; _dragView.Elevation = 0; }
        var nv = _list.GetChildAt(target - _list.FirstVisiblePosition);
        if (nv is not null) { _dragView = nv; Lift(nv, true); }
        return true;
    }

    /// <summary>松手落位（不弹胶囊）：复位浮起；顺序表 Move 内已落盘。</summary>
    public void DragEnd()
    {
        if (_dragView is not null) Lift(_dragView, false);
        _dragView = null;
        _dragPos = -1;
        DragFinished?.Invoke();
    }

    private static void Lift(View v, bool on)
    {
        float s = on ? 1.06f : 1f;
        v.ScaleX = s;
        v.ScaleY = s;
        v.Elevation = on ? InkGlass.Dp(v.Context!, 8) : 0;
    }

    private LinearLayout CreateRow(out Holder holder)
    {
        holder = new Holder();
        var row = new LinearLayout(_ctx) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.BaselineAligned = false; // 对齐修（2026-12-09 老板令「图标和文字没对齐」）：横向行基线对齐会把小字号子项抬高，改整行垂直居中
        row.SetPadding((int)InkGlass.Dp(_ctx, 12), (int)InkGlass.Dp(_ctx, 10), (int)InkGlass.Dp(_ctx, 12), (int)InkGlass.Dp(_ctx, 10));
        row.Background = InkGlass.RippleOnly(_ctx, 10); // 界面打磨：整行按压涟漪

        // 台标（真实台标 PNG；映射外首字占位块，源码 v4 口径）。
        // 白底可读衬底（2026-12-09 老板令「白色底板上频道图标看不清楚」）：台标多为白底设计贴白玻璃板即糊，
        // 台标统一垫水墨墨色小圆角衬底，不换主题大方向，浅深两主题下都看得清
        holder.Logo = new TextView(_ctx) { TextSize = UiScale.Sp(11), Gravity = GravityFlags.Center };
        holder.Logo.SetTextColor(InkGlass.Col(unchecked((int)0xFFD8DEE9)));
        holder.Logo.Background = InkChip(_ctx, 6);
        holder.Logo.SetSingleLine(true);
        var logoLp = new LinearLayout.LayoutParams((int)InkGlass.Dp(_ctx, 29), (int)InkGlass.Dp(_ctx, 20));
        logoLp.MarginEnd = (int)InkGlass.Dp(_ctx, 6);
        row.AddView(holder.Logo, logoLp);
        holder.LogoImg = new ImageView(_ctx);
        holder.LogoImg.SetAdjustViewBounds(true);
        holder.LogoImg.SetScaleType(ImageView.ScaleType.FitCenter);
        holder.LogoImg.Background = InkChip(_ctx, 6);
        holder.LogoImg.SetPadding((int)InkGlass.Dp(_ctx, 2), (int)InkGlass.Dp(_ctx, 2), (int)InkGlass.Dp(_ctx, 2), (int)InkGlass.Dp(_ctx, 2));
        var imgLp = new LinearLayout.LayoutParams((int)InkGlass.Dp(_ctx, 29), (int)InkGlass.Dp(_ctx, 20));
        imgLp.MarginEnd = (int)InkGlass.Dp(_ctx, 6);
        row.AddView(holder.LogoImg, imgLp);

        // 台号：整表顺序 1 起，右对齐 3 位宽，次色
        holder.Num = new TextView(_ctx) { TextSize = UiScale.Sp(12), Gravity = GravityFlags.Center };
        holder.Num.SetTextColor(InkGlass.Col(InkGlass.Ink3));
        var numLp = new LinearLayout.LayoutParams((int)InkGlass.Dp(_ctx, 30), ViewGroup.LayoutParams.WrapContent);
        numLp.MarginEnd = (int)InkGlass.Dp(_ctx, 6);
        row.AddView(holder.Num, numLp);

        // 星标（矢量图标：实心=已收藏金色，空心=未收藏次色）
        holder.Star = new ImageView(_ctx);
        SetStar(holder.Star, false);
        var starLp = new LinearLayout.LayoutParams((int)InkGlass.Dp(_ctx, 18), (int)InkGlass.Dp(_ctx, 18));
        starLp.MarginEnd = (int)InkGlass.Dp(_ctx, 8);
        row.AddView(holder.Star, starLp);

        // 台名块：台名 + N路副标题
        var cn = new LinearLayout(_ctx) { Orientation = Orientation.Vertical };
        holder.Name = new TextView(_ctx) { TextSize = UiScale.Sp(15) };
        holder.Name.SetTextColor(InkGlass.Col(InkGlass.Ink));
        holder.Name.SetSingleLine(true);
        holder.Name.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        holder.Sub = new TextView(_ctx) { TextSize = UiScale.Sp(12) };
        holder.Sub.SetTextColor(InkGlass.Col(InkGlass.Ink3));
        cn.AddView(holder.Name);
        cn.AddView(holder.Sub);
        // 界面打磨三轮：权重再平衡——台名块 1.4f，正播行 1.2f（小屏台名不再被截成「CCT…」）
        row.AddView(cn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1.4f));

        // 正在播：绿点 + 节目名（当天节目表连播表口径）。
        // 对齐修（2026-12-09 老板令「绿点和右侧没对齐」）：关基线对齐改垂直居中——小字号绿点按基线
        // 对齐 13sp 文字会被抬到字头，改整盒垂直居中后绿点与节目名、行尾节目单钮同一水平线
        holder.LiveBox = new LinearLayout(_ctx) { Orientation = Orientation.Horizontal };
        holder.LiveBox.SetGravity(GravityFlags.CenterVertical);
        holder.LiveBox.BaselineAligned = false;
        // 对齐修（2026-12-09 老板令「绿点和右侧文字还是没对齐」）：字符点「●」的视觉中心跟字体度量走
        // （9sp 行框里字符偏上半格），怎么设对齐都有半拍误差——改固定尺寸圆形色块控件，随 LiveBox
        // 垂直居中物理对中，与节目名、行尾节目单钮同一水平线，任何字体主题下都不漂
        holder.LiveDot = new View(_ctx);
        var dotBg = new Android.Graphics.Drawables.GradientDrawable();
        dotBg.SetShape(Android.Graphics.Drawables.ShapeType.Oval);
        dotBg.SetColor(Android.Graphics.Color.ParseColor("#2E7D32"));
        holder.LiveDot.Background = dotBg;
        var dotLp = new LinearLayout.LayoutParams((int)InkGlass.Dp(_ctx, 7), (int)InkGlass.Dp(_ctx, 7));
        dotLp.MarginEnd = (int)InkGlass.Dp(_ctx, 5);
        holder.LiveBox.AddView(holder.LiveDot, dotLp);
        holder.LiveName = new TextView(_ctx) { TextSize = UiScale.Sp(13) };
        holder.LiveName.SetTextColor(InkGlass.Col(InkGlass.Ink2));
        holder.LiveName.SetSingleLine(true);
        holder.LiveName.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        // 对齐修三轮（2026-12-09 老板令「中心点对齐明白吗」）：行框几何居中≠视觉居中——行框下延留白把
        // 几何中心压低，圆点按行框居中看着偏下；改按字体度量算文字视觉中心点（基线-字面高/2，字面高取
        // 实测字面框），圆点平移对齐该点，字体度量怎么变都钉在文字中心
        var h = holder;   // out 参数不可入 lambda（CS1628），落局部再挂监听
        holder.LiveName.LayoutChange += (_, _) => AlignDotToTextCenter(h.LiveDot, h.LiveName);
        holder.LiveBox.AddView(holder.LiveName);
        var liveLp = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1.2f);
        liveLp.MarginEnd = (int)InkGlass.Dp(_ctx, 6);
        row.AddView(holder.LiveBox, liveLp);

        // 节目单图标钮（行尾双入口：点行=播放，行尾节目单=进节目单；矢量图标）
        holder.GuideBtn = new ImageView(_ctx);
        var gd = _ctx.Resources!.GetDrawable(Resource.Drawable.ic_menu, _ctx.Theme)!.Mutate()!;
        gd.SetTint(InkGlass.Col(InkGlass.Azure));
        holder.GuideBtn.SetImageDrawable(gd);
        holder.GuideBtn.SetScaleType(ImageView.ScaleType.FitCenter);
        holder.GuideBtn.ContentDescription = "☰"; // 无障碍+云测定位（同星标口径）
        var gLp = new LinearLayout.LayoutParams((int)InkGlass.Dp(_ctx, 34), (int)InkGlass.Dp(_ctx, 34));
        row.AddView(holder.GuideBtn, gLp);
        return row;
    }

    /// <summary>星标图标切换（矢量图标版）：实心=已收藏金色，空心=未收藏次色。</summary>
    private void SetStar(ImageView iv, bool fav)
    {
        var d = _ctx.Resources!.GetDrawable(fav ? Resource.Drawable.ic_star_filled : Resource.Drawable.ic_star_outline, _ctx.Theme)!.Mutate()!;
        d.SetTint(InkGlass.Col(fav ? InkGlass.Gold : InkGlass.Ink3));
        iv.SetImageDrawable(d);
        iv.ContentDescription = "☆"; // 无障碍+云测定位（图标批后字符钮退役，云测按描述找星标）
    }

    /// <summary>绿点中心点对齐（2026-12-09 老板令「中心点对齐明白吗」）：按字体度量算节目名首行
    /// 视觉中心点，圆点中心平移到该点。四轮修（2026-12-09 老板令「我的视觉还是差一点」）：
    /// 原基线用 -fm.Ascent 推算，漏掉 TextView 默认字面顶留白（includeFontPadding，首行基线实为
    /// -fm.Top）——圆点整体偏高几像素=「还差一点」实锤；改读布局真实首行基线（GetLineBaseline，
    /// 含内边距与字面顶留白），字面框改量实际文案（混合中英时取并集视觉中心，空文案退「节」）。
    /// 五轮修（2026-12-09 老板令「首页列表绿点没对齐」）：对齐只挂 LayoutChange，回收行换文案而
    /// 尺寸不变时该沿不触发，残留上一行文案的平移=陈旧对齐；GetView 绑定文案后即时重算（高度未定
    /// 早退，LayoutChange 兜底），基线换算补计 PaddingTop。异常不外溢（对齐是打磨不是功能，失败退回几何居中）。</summary>
    private static void AlignDotToTextCenter(View? dot, TextView? text)
    {
        try
        {
            if (dot is null || text is null || text.Height <= 0 || text.Paint is null) return;
            var layout = text.Layout;
            if (layout is null || layout.LineCount <= 0) return;
            // 布局坐标原点在视图内边距之后：视图系基线=PaddingTop+行基线（主题带内边距时漏加即整体偏高）
            float baseline = text.PaddingTop + layout.GetLineBaseline(0); // 首行真实基线（视图顶为原点，含内边距与字面顶留白）
            var glyph = new Android.Graphics.Rect();
            // 代表字量心（2026-12-09 老板令「绿点和其右侧元素没有对齐」）：整串并集墨迹框会被回退字体
            // 字符（如 ⟳）抬高中心——圆点对的是正文汉字的视觉中心，不是混排并集。取文案首个 CJK 字
            // 实测（EPG 未同步提示「⟳ 节目单…」跳过 ⟳ 取「节」），无 CJK 退「节」兜底，量心不随
            // 文案字符集漂移（纯西文节目名同口径）。
            var probe = text.Text;
            if (string.IsNullOrEmpty(probe)) probe = "节";
            int cjk = -1;
            for (int i = 0; i < probe.Length; i++)
                if (probe[i] >= 0x4E00 && probe[i] <= 0x9FFF) { cjk = i; break; }
            var probeChar = cjk >= 0 ? probe[cjk].ToString() : "节";
            text.Paint.GetTextBounds(probeChar, 0, probeChar.Length, glyph); // 代表字字面框（相对基线）
            float opticalCenter = baseline + (glyph.Top + glyph.Bottom) / 2f;
            // 视觉补偿（12-11 老板令「绿点还是偏上」）：真机截图实测绿点/蓝字/⟳/菜单钮四方墨迹中心偏差
            // ≤1px，几何已齐仍觉点偏高——小实心圆挨着文字的错觉，人眼把字行中心读得比墨迹心低半拍；
            // 按圆点直径 15%（约 1dp）下移补偿，密度无关；未布局时退字号 8% 估径
            float dotSize = dot.Width > 0 ? dot.Width : text.Paint.TextSize * 0.55f;
            dot.TranslationY = opticalCenter - text.Height / 2f + dotSize * 0.15f;
        }
        catch { /* 对齐失败退回几何居中，不外溢 */ }
    }

    /// <summary>台标墨色衬底（2026-12-09 老板令「白色底板上频道图标看不清楚」）：台标多为白底设计，
    /// 贴白玻璃板即糊——统一垫水墨墨色小圆角衬底，白标可读；深色主题下同色系不突兀，不改大方向主题。</summary>
    private static Android.Graphics.Drawables.Drawable InkChip(Context c, float cornerDp)
    {
        var d = new Android.Graphics.Drawables.GradientDrawable();
        d.SetShape(Android.Graphics.Drawables.ShapeType.Rectangle);
        d.SetColor(Android.Graphics.Color.Argb(235, 30, 34, 42));
        d.SetCornerRadius(InkGlass.Dp(c, cornerDp));
        return d;
    }
}

/// <summary>节目单适配器（频道节目单页）：时间 / 节目名+正播标记 / 时段 / 正播「立即播放」/ 未播档「预约录制」。
/// 预约态走录制账本（RecLedger 真账，老板令「全部真实接入」）：isBooked 查账回调 + RefreshBooked 整列刷新。</summary>
public sealed class GuideAdapter : BaseAdapter<Epg.Item>
{
    private sealed class Holder : Java.Lang.Object
    {
        public TextView Time = default!, Name = default!, Range = default!;
        public LinearLayout Btns = default!;
        public TextView Play = default!, Book = default!;
        public Epg.Item? It;
    }

    private readonly Context _ctx;
    private List<Epg.Item> _items;
    private readonly Func<Epg.Item, bool> _isBooked;
    private readonly Action<Epg.Item> _onPlay;
    private readonly Action<Epg.Item> _onBook;

    public GuideAdapter(Context ctx, Func<Epg.Item, bool> isBooked, Action<Epg.Item> onPlay, Action<Epg.Item> onBook)
    {
        _ctx = ctx; _items = []; _isBooked = isBooked; _onPlay = onPlay; _onBook = onBook;
    }

    /// <summary>换频道清列（正式 EPG 由 SetItems 灌入；演示档已退役，官方数据回来前保持空态）。</summary>
    public void Refill(Channel channel)
    {
        _items = [];
        NotifyDataSetChanged();
    }

    /// <summary>外部灌入正式 EPG（CntvEpg 官方数据）。</summary>
    public void SetItems(List<Epg.Item> items)
    {
        _items = items;
        NotifyDataSetChanged();
    }

    /// <summary>预约账变更后整列刷新（预约态从账本重查）。</summary>
    public void RefreshBooked() => NotifyDataSetChanged();

    public override Epg.Item this[int position] => _items[position];
    public override int Count => _items.Count;
    public override long GetItemId(int position) => position;

    public override View GetView(int position, View? convertView, ViewGroup? parent)
    {
        var it = _items[position];
        LinearLayout row;
        Holder h;
        if (convertView is LinearLayout reuse && reuse.Tag is Holder ho)
        {
            row = reuse; h = ho;
        }
        else
        {
            h = new Holder();
            row = new LinearLayout(_ctx) { Orientation = Orientation.Vertical };
            row.SetPadding((int)InkGlass.Dp(_ctx, 14), (int)InkGlass.Dp(_ctx, 10), (int)InkGlass.Dp(_ctx, 14), (int)InkGlass.Dp(_ctx, 10));
            row.Background = InkGlass.Rippled(_ctx, InkGlass.GlassCard(_ctx, 12), 12); // 界面打磨：节目卡按压涟漪
            InkGlass.Elevate(row, 4);

            var line1 = new LinearLayout(_ctx) { Orientation = Orientation.Horizontal };
            line1.SetGravity(GravityFlags.CenterVertical);
            h.Time = new TextView(_ctx) { TextSize = UiScale.Sp(13) };
            h.Time.SetTextColor(InkGlass.Col(InkGlass.Azure));
            h.Time.SetPadding(0, 0, (int)InkGlass.Dp(_ctx, 12), 0);
            h.Name = new TextView(_ctx) { TextSize = UiScale.Sp(14) };
            h.Name.SetTextColor(InkGlass.Col(InkGlass.Ink));
            h.Name.SetSingleLine(true);
            h.Name.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
            line1.AddView(h.Time);
            line1.AddView(h.Name, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

            h.Range = new TextView(_ctx) { TextSize = UiScale.Sp(12) };
            h.Range.SetTextColor(InkGlass.Col(InkGlass.Ink3));
            h.Range.SetPadding(0, (int)InkGlass.Dp(_ctx, 2), 0, 0);

            h.Btns = new LinearLayout(_ctx) { Orientation = Orientation.Horizontal };
            h.Play = MakeBtn(Resource.Drawable.ic_play, "立即播放"); // 矢量图标（老板令「软件内图标」）
            h.Book = MakeBtn(Resource.Drawable.ic_rec, "预约录制");
            h.Btns.AddView(h.Play);
            h.Btns.AddView(h.Book);

            row.AddView(line1);
            row.AddView(h.Range);
            row.AddView(h.Btns);
            row.Tag = h;

            h.Play.Click += (_, _) => { if (h.It is not null) _onPlay(h.It); };
            h.Book.Click += (_, _) => { if (h.It is not null) _onBook(h.It); };
        }

        h.It = it;
        h.Time.Text = it.Time;
        bool live = it.IsLiveNow(); // 正播随看随算（缓存/落盘的档不再带死标记）
        bool aired = !live && it.EndEpoch <= DateTimeOffset.Now.ToUnixTimeSeconds(); // 已播完的档打标（老板 2026-12-12 令）
        h.Name.Text = it.Name + (live ? "  ● 正播" : (aired ? "  已播" : ""));
        h.Name.SetTextColor(InkGlass.Col(aired ? InkGlass.Ink3 : InkGlass.Ink)); // 已播档整行调灰（回收复用须重设色）
        h.Time.SetTextColor(InkGlass.Col(aired ? InkGlass.Ink3 : InkGlass.Azure));
        h.Range.Text = it.Range;
        bool showPlay = live;
        bool showBook = it.Bookable;
        h.Btns.Visibility = (showPlay || showBook) ? ViewStates.Visible : ViewStates.Gone;
        h.Play.Visibility = showPlay ? ViewStates.Visible : ViewStates.Gone;
        h.Book.Visibility = showBook ? ViewStates.Visible : ViewStates.Gone;
        bool booked = _isBooked(it);
        h.Book.Text = booked ? "已预约" : "预约录制";
        return row;
    }

    /// <summary>节目卡操作钮（老板令「看看还有没有类似的问题」：系统老式 Button 退场——默认阴影/最小尺寸与玻璃胶囊不搭，
    /// 改 TextView 玻璃胶囊，与壳 Pill 同一套材质；矢量图标前缀随文字色）。</summary>
    private TextView MakeBtn(int iconRes, string text)
    {
        var b = new TextView(_ctx) { Text = text };
        b.SetTextSize(Android.Util.ComplexUnitType.Sp, UiScale.Sp(12));
        b.SetTextColor(InkGlass.Col(InkGlass.Azure));
        var d = _ctx.Resources!.GetDrawable(iconRes, _ctx.Theme)!.Mutate()!;
        d.SetTint(InkGlass.Col(InkGlass.Azure));
        int s = (int)InkGlass.Dp(_ctx, 13);
        d.SetBounds(0, 0, s, s);
        b.SetCompoundDrawables(d, null, null, null);
        b.CompoundDrawablePadding = (int)InkGlass.Dp(_ctx, 4);
        b.Background = InkGlass.Rippled(_ctx, InkGlass.GlassPill(_ctx, 8), 8);
        b.SetPadding((int)InkGlass.Dp(_ctx, 12), (int)InkGlass.Dp(_ctx, 4), (int)InkGlass.Dp(_ctx, 12), (int)InkGlass.Dp(_ctx, 4));
        var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
        lp.MarginEnd = (int)InkGlass.Dp(_ctx, 8);
        lp.TopMargin = (int)InkGlass.Dp(_ctx, 6);
        b.LayoutParameters = lp;
        return b;
    }
}

/// <summary>
/// 频道列表视图（拖动排序载体，vc146）：拖动中接管触摸流——Move 跟手换位、Up/Cancel 落位，
/// 不与列表滚动互抢；非拖动态走 ListView 原生手势。
/// </summary>
public sealed class ChannelListView : ListView
{
    public bool DragMode { get; set; }
    public Func<int, bool>? OnDragMove { get; set; }
    public Action? OnDragEnd { get; set; }

    public ChannelListView(Context c) : base(c) { }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null) return base.OnTouchEvent(e);
        if (!DragMode) return base.OnTouchEvent(e);
        switch (e.Action)
        {
            case MotionEventActions.Move:
                OnDragMove?.Invoke((int)e.GetY());
                return true;
            case MotionEventActions.Up:
            case MotionEventActions.Cancel:
                DragMode = false;
                OnDragEnd?.Invoke();
                return true;
            default:
                return true;
        }
    }
}
