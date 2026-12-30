using Android.Animation;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Media;
using Android.Runtime;
using Android.Views;
using Android.Views.Animations;
using Android.Widget;
using Action = System.Action;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

/// <summary>A soft, fully rounded key. Touching it sinks it at once with a click; letting go springs it back.</summary>
internal sealed class PressButton : Button
{
    private const float Sunk = 0.95f;
    private readonly float _density, _lift;
    private readonly int _inset;
    private float _downX, _downY;
    private bool _dragging;

    public PressButton(Context context, string text, float textSize, KeyStyle style, bool raised = true, int insetDp = 0) : base(context)
    {
        ClickSound.Load(context);
        _density = context.Resources!.DisplayMetrics!.Density;
        _lift = raised ? 2 * _density : 0;
        _inset = (int)(insetDp * _density);
        Text = text;
        TextSize = textSize;
        SetAllCaps(false);
        SetMaxLines(2);
        SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), TypefaceStyle.Normal);
        SetMinWidth(0);
        SetMinimumWidth(0);
        SetMinHeight(0);
        SetMinimumHeight(0);
        int side = (int)(6 * _density), edge = (int)(4 * _density);
        // Two lines of Hebrew are taller than two of English, and must not touch the rounded edge.
        SetPadding(side, edge, side, edge);
        StateListAnimator = null;
        OutlineProvider = new Pill();
        SetStyle(style);
    }

    // Android's bindings need this constructor.
    private PressButton(IntPtr handle, JniHandleOwnership ownership) : base(handle, ownership) { }

    public void SetStyle(KeyStyle name)
    {
        var style = Look.Of(Context!).Key(name);
        bool clear = style.Face.A == 0;
        var states = new StateListDrawable();
        states.SetExitFadeDuration(140);
        states.AddState([Android.Resource.Attribute.StatePressed], clear ? Face(Color.Argb(28, 15, 23, 42), Color.Argb(14, 15, 23, 42), Color.Transparent) : Face(Shade(style.Face, 0.80f), Shade(style.Face, 0.90f), Color.Argb(40, 0, 0, 0)));
        // Only a keyboard gives focus.
        states.AddState([Android.Resource.Attribute.StateFocused], Face(clear ? Color.Transparent : Shade(style.Face, 1.08f), clear ? Color.Transparent : Shade(style.Face, 0.97f), Look.Of(Context!).Ink, Look.FocusDp));
        states.AddState([], clear ? Face(Color.Transparent, Color.Transparent, Color.Transparent) : Face(Shade(style.Face, 1.08f), Shade(style.Face, 0.97f), Color.Argb(50, 255, 255, 255)));
        // A drawing smaller than the touch area.
        Background = _inset > 0 ? new InsetDrawable(states, _inset) : states;
        SetTextColor(style.Ink);
        Elevation = clear ? 0 : _lift;
        SetOutlineSpotShadowColor(Shade(style.Face, 0.55f));
    }

    /// <summary>Set to let the user drag the key. Gets the way moved since the touch, in pixels.</summary>
    public Action<int, int>? Dragged { get; set; }

    public Action? Dropped { get; set; }

    /// <summary>True until the finger lets go, also while it rests.</summary>
    public bool Dragging => _dragging;

    /// <summary>A picture drawn in the middle of the key at its own size.</summary>
    public Drawable? Icon { get; set; }

    private const int DoneMs = 2000, FadeMs = 1000;
    private Drawable? _corner, _check;
    private Paint? _disc;
    private ValueAnimator? _fade;
    private float _done;
    private int _doneRun;

    /// <summary>A small picture at the top right of the key. <see cref="ShowDone"/> turns it into a check mark for a while.</summary>
    public void SetCorner(Drawable picture, Drawable check)
    {
        (_corner, _check) = ((Drawable)picture.Mutate(), (Drawable)check.Mutate());
        _corner.SetTint(CurrentTextColor);
        _check.SetTint(Look.Good);
        _disc = new Paint(PaintFlags.AntiAlias) { Color = Look.OnGood };
    }

    /// <summary>The check mark comes at once, stays two seconds, and fades back in the third.</summary>
    public void ShowDone()
    {
        int run = ++_doneRun;
        _fade?.Cancel();
        _done = 1;
        Invalidate();
        PostDelayed(() =>
        {
            if (run != _doneRun) return;
            _fade = ValueAnimator.OfFloat(1f, 0f)!;
            _fade.SetDuration(FadeMs);
            _fade.Update += (_, e) =>
            {
                if (run != _doneRun) return;
                _done = (float)e.Animation.AnimatedValue!;
                Invalidate();
            };
            _fade.Start();
        }, DoneMs);
    }

    private void DrawCorner(Canvas canvas)
    {
        if (_corner == null || _check == null || _disc == null) return;
        int size = (int)(20 * _density), x = ScrollX + Width - size - (int)(14 * _density), y = ScrollY + (int)(6 * _density);
        int done = (int)(255 * _done);
        _corner.SetBounds(x, y, x + size, y + size);
        _corner.Alpha = 255 - done;
        _corner.Draw(canvas);
        if (done == 0) return;
        // The key is green itself, so the green check mark stands on a white disc.
        _disc.Alpha = done;
        canvas.DrawCircle(x + size / 2f, y + size / 2f, size / 2f + _density, _disc);
        _check.SetBounds(x, y, x + size, y + size);
        _check.Alpha = done;
        _check.Draw(canvas);
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        DrawCorner(canvas);
        if (Icon is not { } icon) return;
        // Android scrolls an empty one-line text far sideways, so the scroll position must be added.
        int w = icon.IntrinsicWidth, h = icon.IntrinsicHeight, x = ScrollX + (Width - w) / 2, y = ScrollY + (Height - h) / 2;
        icon.SetBounds(x, y, x + w, y + h);
        icon.Draw(canvas);
    }

    /// <summary>Android keeps the height it once measured for a width. When a key gets new words and a new width together, it would keep the height of the old words.</summary>
    protected override void OnTextChanged(Java.Lang.ICharSequence? text, int start, int lengthBefore, int lengthAfter)
    {
        base.OnTextChanged(text, start, lengthBefore, lengthAfter);
        RequestLayout();
    }

    public override bool Enabled
    {
        get => base.Enabled;
        set
        {
            base.Enabled = value;
            Alpha = value ? 1 : 0.45f;
        }
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (Dragged != null && e != null && Moves(e)) return true;
        if (Enabled)
        {
            switch (e?.ActionMasked)
            {
                case MotionEventActions.Down:
                    ClickSound.Play();
                    // The first step is immediate, so the key never lags behind the finger.
                    ScaleX = ScaleY = 0.98f;
                    Animate()!.ScaleX(Sunk)!.ScaleY(Sunk)!.TranslationZ(-_lift)!.SetDuration(45)!.SetInterpolator(new DecelerateInterpolator())!.Start();
                    break;
                case MotionEventActions.Up or MotionEventActions.Cancel:
                    Animate()!.ScaleX(1)!.ScaleY(1)!.TranslationZ(0)!.SetDuration(150)!.SetInterpolator(new OvershootInterpolator(1.6f))!.Start();
                    break;
            }
        }
        return base.OnTouchEvent(e);
    }

    private bool Moves(MotionEvent e)
    {
        if (e.ActionMasked == MotionEventActions.Down)
        {
            (_downX, _downY, _dragging) = (e.RawX, e.RawY, false);
            return false;
        }
        int dx = (int)(e.RawX - _downX), dy = (int)(e.RawY - _downY);
        if (!_dragging && e.ActionMasked == MotionEventActions.Move && Math.Max(Math.Abs(dx), Math.Abs(dy)) > 12 * _density)
        {
            _dragging = true;
            Pressed = false;
            Animate()!.ScaleX(1)!.ScaleY(1)!.TranslationZ(0)!.SetDuration(100)!.Start();
        }
        if (!_dragging) return false;
        if (e.ActionMasked == MotionEventActions.Move) Dragged!(dx, dy);
        else if (e.ActionMasked is MotionEventActions.Up or MotionEventActions.Cancel)
        {
            _dragging = false;
            Dropped?.Invoke();
        }
        return true;
    }

    private GradientDrawable Face(Color top, Color bottom, Color rim, int rimDp = 1)
    {
        var face = new GradientDrawable(GradientDrawable.Orientation.TopBottom!, [top, bottom]);
        face.SetCornerRadius(100 * _density);
        if (rim.A > 0) face.SetStroke((int)Math.Max(1, rimDp * _density), rim);
        return face;
    }

    private static Color Shade(Color c, float by) => Color.Argb(c.A, Math.Min(255, (int)(c.R * by)), Math.Min(255, (int)(c.G * by)), Math.Min(255, (int)(c.B * by)));

    private sealed class Pill : ViewOutlineProvider
    {
        public override void GetOutline(View? view, Outline? outline) => outline!.SetRoundRect(0, 0, view!.Width, view.Height, Math.Min(view.Width, view.Height) / 2f);
    }
}

/// <summary>One very short click kept ready in memory. It also follows the phone's system volume, so silent mode stays silent.</summary>
internal static class ClickSound
{
    private const string Key = "clickVolume";
    private static SoundPool? _pool;
    private static ISharedPreferences? _settings;
    private static int _click, _volume = ClickVolume.Default;

    public static int Volume
    {
        get => _volume;
        set
        {
            _volume = ClickVolume.Clamp(value);
            _settings?.Edit()!.PutInt(Key, _volume)!.Apply();
        }
    }

    public static void Load(Context context)
    {
        if (_pool != null) return;
        _settings = context.GetSharedPreferences("settings", FileCreationMode.Private)!;
        _volume = ClickVolume.Clamp(_settings.GetInt(Key, ClickVolume.Default));
        var use = new AudioAttributes.Builder().SetUsage(AudioUsageKind.AssistanceSonification)!.SetContentType(AudioContentType.Sonification)!.Build();
        _pool = new SoundPool.Builder().SetMaxStreams(2)!.SetAudioAttributes(use)!.Build()!;
        _click = _pool.Load(context, Resource.Raw.click, 1);
    }

    public static void Play()
    {
        float gain = ClickVolume.Gain(_volume);
        if (gain > 0) _pool?.Play(_click, gain, gain, 1, 0, 1);
    }
}
