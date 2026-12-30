using Android.Content;
using Android.Content.Res;
using Android.Graphics;

namespace OfflineDictation.Droid;

internal enum KeyStyle { Neutral, Danger, Primary, Hebrew, English, Note, Exit, Unselected }

/// <summary>Every colour of the app, for the phone's light and dark mode. Nothing else may name a colour.</summary>
internal sealed record Look(Color Page, Color Card, Color Ink, Color Soft, Color Warn, Color Track, Color Live, Color Edge, bool Dark)
{
    public static readonly Color Good = Color.ParseColor("#0E7C5A"), OnGood = Color.White, Message = Color.ParseColor("#1F2937"), OnMessage = Color.White;

    private static readonly Look Light = new(Color.ParseColor("#F7F7FA"), Color.White, Color.ParseColor("#111827"), Color.ParseColor("#374151"), Color.ParseColor("#C43E00"), Color.ParseColor("#E9EDF3"), Color.ParseColor("#0B6B4D"), Color.ParseColor("#7F8896"), false);
    private static readonly Look Night = new(Color.ParseColor("#101217"), Color.ParseColor("#1E2229"), Color.ParseColor("#F3F4F6"), Color.ParseColor("#C9CED6"), Color.ParseColor("#FFB08A"), Color.ParseColor("#2B313B"), Color.ParseColor("#5FD6AA"), Color.ParseColor("#7A8494"), true);

    /// <summary>The ring around what a keyboard has selected, drawn in Ink.</summary>
    public const int FocusDp = 3;

    public static Look Of(Context context) => (context.Resources!.Configuration!.UiMode & UiMode.NightMask) == UiMode.NightYes ? Night : Light;

    public (Color Face, Color Ink) Key(KeyStyle style) => style switch
    {
        KeyStyle.Danger => Dark ? (Color.ParseColor("#4A2323"), Color.ParseColor("#FFC9C4")) : (Color.ParseColor("#FCE4E4"), Color.ParseColor("#B42318")),
        KeyStyle.Primary => (Good, OnGood),
        KeyStyle.Hebrew => (Color.ParseColor("#2563EB"), Color.White),
        KeyStyle.English => (Color.ParseColor("#C2410C"), Color.White),
        KeyStyle.Note => (Color.ParseColor("#6D3FD9"), Color.White),
        KeyStyle.Exit => (Color.ParseColor("#DC2626"), Color.White),
        KeyStyle.Unselected => (Color.Transparent, Soft),
        _ => Dark ? (Color.ParseColor("#343B47"), Ink) : (Color.ParseColor("#E9EDF3"), Color.ParseColor("#1F2937")),
    };
}
