using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

/// <summary>Small cards that ask one thing, and the question for WhatsApp's voice note folder. A card hides an open box and gives it back.</summary>
public sealed partial class DictationService
{
    private void ShowAskCard()
    {
        if (_box != null || _card != null || CheckLock()) return;
        Remove(ref _bubble);
        ShowMarks([]);
        ShowCard(AskCard, () => Words.Get("Transcribe this note"));
    }

    private View AskCard()
    {
        var look = Look.Of(this);
        var card = NewCard();
        card.AddView(CardText(Words.Get("Transcribe this note"), 22, look.Ink, bold: true));
        card.AddView(CardText(Words.Get("Two taps, only once. Follow the arrow."), 18, look.Ink, top: 8));
        card.AddView(CardText(Words.Get("Only WhatsApp voice notes are read. Nothing leaves your phone."), 14, look.Soft, top: 8, bottom: 8));
        card.AddView(CardRow(MakeButton(Words.Get("Not now"), KeyStyle.Neutral, () =>
        {
            _asked = null;
            CloseCard();
        }), MakeButton(Words.Get("Start"), KeyStyle.Primary, () =>
        {
            CloseCard();
            // Clearing first removes any old folder page, so WhatsApp is what comes back at the end.
            StartActivity(new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTask)!.PutExtra(MainActivity.AskFolder, true)!);
        })));
        return card;
    }

    private LinearLayout NewCard()
    {
        var card = new LinearLayout(this) { Orientation = Orientation.Vertical };
        card.SetPadding(Dp(22), Dp(22), Dp(22), Dp(18));
        card.SetClipToPadding(false);
        card.SetClipChildren(false);
        return card;
    }

    private void ShowCard(Func<View> draw, Func<string> title, bool low = false)
    {
        // Another page of the same card keeps its window, because a new window is the slow part.
        if (_card is ScrollView open && _cardLow == low && _cardFor == Appearance)
        {
            (_drawCard, _cardTitle) = (draw, title);
            open.RemoveAllViews();
            open.AddView(draw());
            open.ScrollTo(0, 0);
            _windows!.UpdateViewLayout(open, CardPlace(open));
            // Set anew, so that a screen reader notices the new page.
            open.AccessibilityPaneTitle = null;
            open.AccessibilityPaneTitle = title();
            return;
        }
        CloseCard();
        (_drawCard, _cardTitle, _cardLow) = (draw, title, low);
        if (_box != null) _box.Visibility = ViewStates.Gone;
        DrawCard();
    }

    private Func<View> _drawCard = null!;
    private Func<string> _cardTitle = null!;
    private string _cardFor = "";
    // At the bottom, for a card that asks about something on the screen.
    private bool _cardLow;

    private void DrawCard()
    {
        // Scrolls when large text or a phone on its side makes it too tall.
        var card = new ScrollView(this) { Background = Panel(), AccessibilityPaneTitle = _cardTitle() };
        card.AddView(_drawCard());
        _windows!.AddView(card, CardPlace(card));
        _card = card;
        _cardFor = Appearance;
        _handler?.PostDelayed(KeepCardClear, 1000);
    }

    private Insets? _cardBars;

    private Insets Bars() => _windows!.CurrentWindowMetrics.WindowInsets.GetInsetsIgnoringVisibility(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout());

    /// <summary>While the keyboard starts again the phone says for a moment that it has no bar with buttons, so an open card looks again when windows change.</summary>
    private void KeepCardClear()
    {
        if (_card != null && !Bars().Equals(_cardBars)) _windows!.UpdateViewLayout(_card, CardPlace(_card));
    }

    /// <summary>Draws the open card again after a change of text size, language, colours or rotation.</summary>
    private void RedrawCard()
    {
        var visibility = _card!.Visibility;
        Remove(ref _card);
        DrawCard();
        _card!.Visibility = visibility;
    }

    /// <summary>A card stays clear of the phone's own bars, so Back and Home can always be tapped.</summary>
    private WindowManagerLayoutParams CardPlace(View card)
    {
        var bounds = _windows!.CurrentWindowMetrics.Bounds;
        var bars = _cardBars = Bars();
        int gap = Dp(12), width = (int)(Math.Min(bounds.Width(), bounds.Height()) * 0.86), taken = bars.Top + bars.Bottom + 2 * gap;
        // A card in the middle needs the larger bar's room on both sides.
        int tallest = bounds.Height() - (_cardLow ? taken : 2 * taken);
        card.Measure(View.MeasureSpec.MakeMeasureSpec(width, MeasureSpecMode.Exactly), View.MeasureSpec.MakeMeasureSpec(tallest, MeasureSpecMode.AtMost));
        var p = Layout(width, card.MeasuredHeight);
        p.Gravity = _cardLow ? GravityFlags.Bottom | GravityFlags.CenterHorizontal : GravityFlags.Center;
        if (_cardLow) p.Y = gap + bars.Bottom;
        return p;
    }

    private void CloseCard()
    {
        if (_card == null) return;
        RemoveSoon(ref _card);
        ShowBox();
        _handler?.Post(UpdateBubble);
    }

    private TextView CardText(string words, float size, Color color, bool bold = false, int top = 0, int bottom = 0)
    {
        var text = new TextView(this) { Text = words, TextSize = size, TextDirection = Android.Views.TextDirection.Locale };
        text.SetTextColor(color);
        if (bold) text.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), TypefaceStyle.Normal);
        text.SetPadding(0, Dp(top), 0, Dp(bottom));
        return text;
    }

    private static TextView Middle(TextView text)
    {
        text.Gravity = GravityFlags.Center;
        return text;
    }
}
