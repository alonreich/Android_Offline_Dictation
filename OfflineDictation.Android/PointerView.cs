using Android.Content;
using Android.Graphics;
using Android.Views;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

/// <summary>Covers nothing and catches no touch: a ring around the thing to tap, and an arrow with two words beside it.</summary>
internal sealed class PointerView : View
{
    private readonly float _dp, _sp;
    private readonly Paint _paint = new(PaintFlags.AntiAlias);
    private Rect? _place;
    private string _words = "";
    private bool _down;

    public PointerView(Context context) : base(context)
    {
        var metrics = context.Resources!.DisplayMetrics!;
        (_dp, _sp) = (metrics.Density, Android.Util.TypedValue.ApplyDimension(Android.Util.ComplexUnitType.Sp, 1, metrics));
        _paint.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Bold));
        AccessibilityLiveRegion = AccessibilityLiveRegion.Polite;
    }

    public void Point(PhoneTarget target)
    {
        string words = target.Tell ?? Words.Get(target.Place == null ? "Swipe up" : "Tap here");
        if (words == _words && Equals(target.Place, _place)) return;
        (_place, _words, _down) = (target.Place, words, target.Down);
        ContentDescription = words;
        Invalidate();
    }

    protected override void OnDraw(Canvas canvas)
    {
        var at = new int[2];
        GetLocationOnScreen(at);
        _paint.TextSize = Math.Min(24 * _sp, 34 * _dp);
        // A long name of a button gets smaller letters, so it always fits.
        string[] lines = _words.Split('\n');
        _paint.TextSize *= Math.Min(1, (Width - 72 * _dp) / lines.Max(line => _paint.MeasureText(line)));
        float lineHeight = _paint.TextSize * 1.25f;
        float height = 56 * _dp + (lines.Length - 1) * lineHeight, width = lines.Max(line => _paint.MeasureText(line)) + 48 * _dp, arrow = 26 * _dp, gap = 8 * _dp;
        float x = Width / 2f, top;
        bool up = true;
        if (_place is { } place)
        {
            var ring = new RectF(Math.Max(4 * _dp, place.Left - at[0] - 4 * _dp), place.Top - at[1] - 4 * _dp, Math.Min(Width - 4 * _dp, place.Right - at[0] + 4 * _dp), place.Bottom - at[1] + 4 * _dp);
            _paint.SetStyle(Paint.Style.Stroke);
            _paint.StrokeWidth = 5 * _dp;
            _paint.Color = Look.Good;
            canvas.DrawRoundRect(ring, 18 * _dp, 18 * _dp, _paint);
            x = Math.Clamp(ring.CenterX(), width / 2 + 8 * _dp, Width - width / 2 - 8 * _dp);
            // Below the thing when there is room, otherwise above it.
            up = ring.Bottom + gap + arrow + height + 40 * _dp < Height;
            top = up ? ring.Bottom + gap + arrow : ring.Top - gap - arrow - height;
        }
        else if (lines.Length > 1)
        {
            // Words for a page that cannot be read: low, where they cover the least, with no arrow at a wrong thing.
            top = Height * 0.78f;
            arrow = 0;
        }
        else
        {
            // The phone's question is at the bottom, so its name points down at it from above.
            up = !_down;
            top = Height * (_down ? 0.40f : 0.70f);
        }
        _paint.SetStyle(Paint.Style.Fill);
        _paint.Color = Look.Good;
        canvas.DrawRoundRect(new RectF(x - width / 2, top, x + width / 2, top + height), 28 * _dp, 28 * _dp, _paint);
        float tip = up ? top - arrow : top + height + arrow, foot = up ? top + 2 * _dp : top + height - 2 * _dp;
        if (arrow > 0)
        {
            using var head = new Android.Graphics.Path();
            head.MoveTo(x, tip);
            head.LineTo(x - arrow, foot);
            head.LineTo(x + arrow, foot);
            head.Close();
            canvas.DrawPath(head, _paint);
        }
        _paint.Color = Look.OnGood;
        _paint.TextAlign = Paint.Align.Center;
        for (int i = 0; i < lines.Length; i++)
            canvas.DrawText(lines[i], x, top + height / 2 + (i - (lines.Length - 1) / 2f) * lineHeight - (_paint.Ascent() + _paint.Descent()) / 2, _paint);
    }
}
