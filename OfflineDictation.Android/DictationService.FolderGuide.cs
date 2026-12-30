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
        var look = Look.Of(this);
        var card = NewCard();
        card.AddView(CardText(Words.Get("Transcribe this note"), 22, look.Ink, bold: true));
        card.AddView(CardText(Words.Get("Two taps, only once. Follow the arrow."), 18, look.Ink, top: 8));
        card.AddView(CardText(Words.Get("Only WhatsApp voice notes are read. Nothing leaves your phone."), 14, look.Soft, top: 8, bottom: 8));
        card.AddView(Row(MakeButton(Words.Get("Not now"), KeyStyle.Neutral, () =>
        {
            _asked = null;
            CloseCard();
        }), MakeButton(Words.Get("Start"), KeyStyle.Primary, () =>
        {
            CloseCard();
            // Clearing first removes any old folder page, so WhatsApp is what comes back at the end.
            StartActivity(new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTask)!.PutExtra(MainActivity.AskFolder, true)!);
        })));
        ShowCard(card, Words.Get("Transcribe this note"));
    }

    private LinearLayout NewCard()
    {
        var card = new LinearLayout(this) { Orientation = Orientation.Vertical };
        card.SetPadding(Dp(22), Dp(22), Dp(22), Dp(18));
        card.SetClipToPadding(false);
        card.SetClipChildren(false);
        return card;
    }

    private void ShowCard(View content, string title, bool low = false)
    {
        CloseCard();
        _cardLow = low;
        if (_box != null) _box.Visibility = ViewStates.Gone;
        // Scrolls when large text or a phone on its side makes it too tall.
        var card = new ScrollView(this) { Background = Panel(), AccessibilityPaneTitle = title };
        card.AddView(content);
        _windows!.AddView(card, CardPlace());
        _card = card;
    }

    // At the bottom, for a card that asks about something on the screen.
    private bool _cardLow;

    private WindowManagerLayoutParams CardPlace()
    {
        var bounds = _windows!.CurrentWindowMetrics.Bounds;
        var p = Layout((int)(Math.Min(bounds.Width(), bounds.Height()) * 0.86), ViewGroup.LayoutParams.WrapContent);
        p.Gravity = _cardLow ? GravityFlags.Bottom | GravityFlags.CenterHorizontal : GravityFlags.Center;
        if (_cardLow) p.Y = Dp(12);
        return p;
    }

    private void CloseCard()
    {
        if (_card == null) return;
        Remove(ref _card);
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
