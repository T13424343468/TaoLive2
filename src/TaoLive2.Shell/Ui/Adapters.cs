using Android.Content;
using Android.Views;
using Android.Widget;
using TaoLive2.Shell.Data;
using TaoLive2.Shell.Material;

namespace TaoLive2.Shell;

/// <summary>
/// 频道列表适配器（新主界面）：行内 台号 / 星标（金色实心=已收藏）/ 台名 / N路 / 正播文案。
/// 页签过滤走 Catalog.Filter（源码 ListTabs 一比一口径），Refill() 按当前页签重灌。
/// </summary>
public sealed class ChannelAdapter : BaseAdapter<Channel>
{
    private sealed class Holder : Java.Lang.Object
    {
        public TextView Num = default!, Star = default!, Name = default!, Routes = default!, Live = default!;
        public Channel? Ch;
    }

    private readonly Context _ctx;
    private readonly IReadOnlyList<Channel> _all;
    private readonly Favorites _favs;
    private readonly Func<string> _getTab;
    private readonly Action<Channel> _onOpen;
    private readonly Action<Channel> _onToggleFav;
    private List<Channel> _rows = [];

    public ChannelAdapter(Context ctx, IReadOnlyList<Channel> channels, Favorites favs,
        Func<string> getTab, Action<Channel> onOpen, Action<Channel> onToggleFav)
    {
        _ctx = ctx; _all = channels; _favs = favs;
        _getTab = getTab; _onOpen = onOpen; _onToggleFav = onToggleFav;
        Refill();
    }

    /// <summary>按当前页签重灌；收藏页签按 favoriteOrder 收藏先后顺次铺开（源码口径）。</summary>
    public void Refill()
    {
        var favSet = new HashSet<string>(_favs.Order);
        var filtered = Catalog.Filter(_all, _getTab(), favSet).ToList();
        if (_getTab() == "收藏")
        {
            var byOrder = new List<Channel>();
            foreach (var name in _favs.Order)
                foreach (var c in filtered)
                    if (c.Name == name && !byOrder.Contains(c)) { byOrder.Add(c); break; }
            _rows = byOrder;
        }
        else _rows = filtered;
        NotifyDataSetChanged();
    }

    public override Channel this[int position] => _rows[position];
    public override int Count => _rows.Count;
    public override long GetItemId(int position) => _rows[position].Num;

    public override View GetView(int position, View? convertView, ViewGroup? parent)
    {
        var ch = _rows[position];
        LinearLayout row;
        Holder h;
        if (convertView is LinearLayout reuse && reuse.Tag is Holder ho)
        {
            row = reuse; h = ho;
        }
        else
        {
            row = CreateRow(out h);
            row.Tag = h;
            row.Click += (_, _) => { if (h.Ch is not null) _onOpen(h.Ch); };
            h.Star.Click += (_, _) => { if (h.Ch is not null) _onToggleFav(h.Ch); };
        }
        h.Ch = ch;

        h.Num.Text = ch.Num.ToString();
        bool fav = _favs.IsFav(ch.Name);
        h.Star.Text = fav ? "★" : "☆";
        h.Star.SetTextColor(InkGlass.Col(fav ? InkGlass.Gold : InkGlass.Ink3));
        h.Name.Text = ch.Name;
        h.Routes.Text = ch.Dead ? ch.Quality : $"{ch.Sources.Length}路";
        h.Live.Text = string.IsNullOrEmpty(ch.LiveText) ? "正播" : ch.LiveText;
        h.Live.SetTextColor(InkGlass.Col(ch.Dead ? InkGlass.Ink3 : InkGlass.Azure));
        return row;
    }

    private LinearLayout CreateRow(out Holder holder)
    {
        holder = new Holder();
        var row = new LinearLayout(_ctx) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetPadding((int)InkGlass.Dp(_ctx, 14), (int)InkGlass.Dp(_ctx, 11), (int)InkGlass.Dp(_ctx, 14), (int)InkGlass.Dp(_ctx, 11));
        row.Background = InkGlass.GlassCard(_ctx, 12);
        InkGlass.Elevate(row, 4);

        holder.Num = new TextView(_ctx) { TextSize = 13 };
        holder.Num.SetTextColor(InkGlass.Col(InkGlass.Ink3));
        holder.Num.SetPadding(0, 0, (int)InkGlass.Dp(_ctx, 10), 0);

        holder.Star = new TextView(_ctx) { Text = "☆", TextSize = 16 };
        holder.Star.SetTextColor(InkGlass.Col(InkGlass.Ink3));
        holder.Star.SetPadding(0, 0, (int)InkGlass.Dp(_ctx, 10), 0);

        holder.Name = new TextView(_ctx) { TextSize = 15 };
        holder.Name.SetTextColor(InkGlass.Col(InkGlass.Ink));
        holder.Name.SetSingleLine(true);
        holder.Name.Ellipsize = Android.Text.TextUtils.TruncateAt.End;

        holder.Routes = new TextView(_ctx) { TextSize = 12 };
        holder.Routes.SetTextColor(InkGlass.Col(InkGlass.Ink2));
        holder.Routes.SetPadding((int)InkGlass.Dp(_ctx, 8), 0, (int)InkGlass.Dp(_ctx, 8), 0);

        holder.Live = new TextView(_ctx) { TextSize = 12 };
        holder.Live.SetTextColor(InkGlass.Col(InkGlass.Azure));
        holder.Live.SetSingleLine(true);
        holder.Live.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        holder.Live.SetPadding((int)InkGlass.Dp(_ctx, 8), 0, 0, 0);

        row.AddView(holder.Num);
        row.AddView(holder.Star);
        row.AddView(holder.Name, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        row.AddView(holder.Routes);
        row.AddView(holder.Live);
        return row;
    }
}

/// <summary>节目单适配器（频道节目单页）：行内 时间 / 节目名 / 时段。Refill(channel) 换频道重灌。</summary>
public sealed class GuideAdapter : BaseAdapter<Epg.Item>
{
    private sealed class Holder : Java.Lang.Object
    {
        public TextView Time = default!, Name = default!, Range = default!;
    }

    private readonly Context _ctx;
    private List<Epg.Item> _items;

    public GuideAdapter(Context ctx, List<Epg.Item> items)
    {
        _ctx = ctx; _items = items;
    }

    public void Refill(Channel channel)
    {
        _items = Epg.Demo(channel.Name);
        NotifyDataSetChanged();
    }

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
            row = new LinearLayout(_ctx) { Orientation = Orientation.Horizontal };
            row.SetGravity(GravityFlags.CenterVertical);
            row.SetPadding((int)InkGlass.Dp(_ctx, 14), (int)InkGlass.Dp(_ctx, 10), (int)InkGlass.Dp(_ctx, 14), (int)InkGlass.Dp(_ctx, 10));
            row.Background = InkGlass.GlassCard(_ctx, 12);
            InkGlass.Elevate(row, 4);

            h.Time = new TextView(_ctx) { TextSize = 13 };
            h.Time.SetTextColor(InkGlass.Col(InkGlass.Azure));
            h.Time.SetPadding(0, 0, (int)InkGlass.Dp(_ctx, 12), 0);
            h.Name = new TextView(_ctx) { TextSize = 14 };
            h.Name.SetTextColor(InkGlass.Col(InkGlass.Ink));
            h.Name.SetSingleLine(true);
            h.Name.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
            h.Range = new TextView(_ctx) { TextSize = 12 };
            h.Range.SetTextColor(InkGlass.Col(InkGlass.Ink3));
            h.Range.SetPadding((int)InkGlass.Dp(_ctx, 10), 0, 0, 0);

            row.AddView(h.Time);
            row.AddView(h.Name, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            row.AddView(h.Range);
            row.Tag = h;
        }
        h.Time.Text = it.Time;
        h.Name.Text = it.Name;
        h.Range.Text = it.Range;
        return row;
    }
}
