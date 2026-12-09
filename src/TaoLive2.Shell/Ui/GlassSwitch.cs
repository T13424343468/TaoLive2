using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Views.Animations;
using TaoLive2.Shell.Material;

namespace TaoLive2.Shell;

/// <summary>
/// 自绘玻璃开关（2026-12-08 老板令「这个开关这么丑」）：替换系统老式 Switch——
/// 紧凑胶囊轨 + 白瓷圆钮，选中品牌蓝、未选中浅灰，圆钮带轻投影，150ms 缓动跟手。
/// 尺寸全走 InkGlass.Dp（随屏换算口径），材质与壳一致。
/// </summary>
public sealed class GlassSwitch : View
{
    private bool _checked = true;
    private float _pos = 1f; // 圆钮位置 0=关 1=开（动画插值）
    public event Action<bool>? CheckedChange;

    private readonly Paint _track = new Paint { AntiAlias = true };
    private readonly Paint _thumb = new Paint { AntiAlias = true };
    private readonly float _trackW;
    private readonly float _trackH;
    private readonly float _pad;

    public GlassSwitch(Context c) : base(c)
    {
        // 尺寸随屏换算（Run#24 实锤：字段初始化器拿不到上下文，空引用启动即崩——移到构造器内换算）
        _trackW = InkGlass.Dp(c, 46);
        _trackH = InkGlass.Dp(c, 26);
        _pad = InkGlass.Dp(c, 2);
        _thumb.Color = InkGlass.Col(InkGlass.Paper);
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
            _thumb.SetShadowLayer(InkGlass.Dp(c, 2), 0, InkGlass.Dp(c, 1), unchecked((int)0x33000000));
        Click += (_, _) =>
        {
            _checked = !_checked;
            CheckedChange?.Invoke(_checked);
            AnimateTo(_checked ? 1f : 0f);
        };
    }

    public bool Checked => _checked;

    public void SetChecked(bool v, bool animate = true)
    {
        if (_checked == v) return;
        _checked = v;
        CheckedChange?.Invoke(v);
        if (animate) AnimateTo(v ? 1f : 0f);
        else { _pos = v ? 1f : 0f; Invalidate(); }
    }

    private void AnimateTo(float target)
    {
        var anim = Android.Animation.ValueAnimator.OfFloat(_pos, target);
        anim!.SetDuration(150);
        anim.SetInterpolator(new DecelerateInterpolator());
        anim.AddUpdateListener(new UpdateListener(this));
        anim.Start();
    }

    /// <summary>动画取值监听（接口口径，绕开事件参数绑定差异）。</summary>
    private sealed class UpdateListener : Java.Lang.Object, Android.Animation.ValueAnimator.IAnimatorUpdateListener
    {
        private readonly GlassSwitch _s;
        public UpdateListener(GlassSwitch s) { _s = s; }
        public void OnAnimationUpdate(Android.Animation.ValueAnimator animation)
        {
            _s._pos = (float)animation.AnimatedValue!;
            _s.Invalidate();
        }
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        SetMeasuredDimension((int)_trackW, (int)_trackH);
    }

    protected override void OnDraw(Canvas? canvas)
    {
        if (canvas is null) return;
        float r = _trackH / 2f;
        // 轨道：开=品牌蓝，关=随主题（浅色浅灰 / 深色墨灰，双主题 2026-12-09 反馈批）
        _track.Color = InkGlass.Col(_pos > 0.5f ? InkGlass.Azure : InkGlass.IsDark ? unchecked((int)0xFF3A3F46) : unchecked((int)0xFFD5DAE1));
        _track.SetStyle(Paint.Style.Fill);
        canvas.DrawRoundRect(0, 0, _trackW, _trackH, r, r, _track);
        // 圆钮：白瓷，轻投影，随 _pos 滑动
        float d = _trackH - _pad * 2;
        float cx = _pad + d / 2f + _pos * (_trackW - d - _pad * 2);
        canvas.DrawCircle(cx, _trackH / 2f, d / 2f, _thumb);
    }
}
