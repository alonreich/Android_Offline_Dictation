using Android.App;
using Android.Content;
using Android.OS;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using Android.Window;
using OfflineDictation.Core;
using Action = System.Action;

namespace OfflineDictation.Droid;

/// <summary>Receives a recording from another app's Share menu, passes it to the service and gets out of the way.</summary>
[Activity(Name = "com.offlinedictation.app.ShareActivity", Label = "@string/share_name", Exported = true, NoHistory = true, ExcludeFromRecents = true,
    TaskAffinity = "", Theme = "@android:style/Theme.Translucent.NoTitleBar")]
[IntentFilter([Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeTypes = ["audio/*", "application/ogg"])]
public sealed class ShareActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var uri = Intent?.GetParcelableExtra(Intent.ExtraStream, Java.Lang.Class.FromType(typeof(Android.Net.Uri))) as Android.Net.Uri;
        // Only files another app hands over. A plain path could point another app's request at this app's own files.
        if (uri?.Scheme != ContentResolver.SchemeContent) uri = null;
        if (uri == null)
        {
            if (DictationService.Current == null) OpenSetup();
            Leave("No recording was shared");
            return;
        }
        var resolver = ContentResolver!;
        int number = DictationService.Waiting.Begin();
        DictationService.Current?.ForgetSearch();
        LetGoBack(number);
        // Most recordings open at once. A slow one must not look like a frozen phone.
        new Handler(Looper.MainLooper!).PostDelayed(ShowOpening, OpeningDelayMs);
        var stop = _back.Token;
        // The right to read the file ends with this screen, so open it first. An open file stays readable.
        _ = Task.Run(() =>
        {
            ParcelFileDescriptor? file = null;
            string key = "";
            try
            {
                using var signal = new CancellationSignal();
                using (stop.Register(signal.Cancel)) file = resolver.OpenFileDescriptor(uri, "r", signal);
                if (file is { StatSize: < 0 } stream)
                {
                    file = null;
                    try { file = StreamedSound.Keep(stream, stop); }
                    finally { DictationService.CloseFile(stream); }
                }
                if (file != null)
                {
                    long size = file.StatSize;
                    var opened = file;
                    key = RecordingKey.Of(size, () => new Android.Runtime.InputStreamInvoker(new ParcelFileDescriptor.AutoCloseInputStream(ParcelFileDescriptor.Dup(opened.FileDescriptor))));
                    // Both files share one reading position, and the decoder starts from the beginning.
                    if (size > 0) Android.Systems.Os.Lseek(file.FileDescriptor, 0, Android.Systems.OsConstants.SeekSet);
                }
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error("OfflineDictation", "share failed: " + ex.GetType().Name);
                // Not at its beginning, so it could only be read wrongly.
                DictationService.CloseFile(file);
                file = null;
            }
            RunOnUiThread(() =>
            {
                _done = true;
                if (stop.IsCancellationRequested)
                {
                    DictationService.CloseFile(file);
                    return;
                }
                if (file == null)
                {
                    DictationService.Waiting.Failed(number);
                    // Without the bubble no message can be shown.
                    if (DictationService.Current == null) OpenSetup();
                    Leave("This recording could not be opened");
                    return;
                }
                if (((KeyguardManager)GetSystemService(KeyguardService)!).IsKeyguardLocked) DictationService.Waiting.Lock();
                // The bubble may have stopped or started since, so look for it only now.
                if (DictationService.Waiting.Arrived(number, new(file, () => "", key), SystemClock.ElapsedRealtime()))
                {
                    if (DictationService.Current is { } service) service.OpenWaiting();
                    else OpenSetup();
                }
                Leave(null);
            });
        });
    }

    private const int OpeningDelayMs = 500;
    private readonly CancellationTokenSource _back = new();
    private Action? _goBack;
    private bool _done;

    private void ShowOpening()
    {
        if (_done || IsFinishing || IsDestroyed) return;
        var text = new TextView(this) { Text = Words.Get("Opening…"), TextSize = 16, Gravity = GravityFlags.Center, AccessibilityPaneTitle = Words.Get("Opening…") };
        text.SetTextColor(Look.OnMessage);
        float density = Resources!.DisplayMetrics!.Density;
        var ground = new GradientDrawable();
        ground.SetColor(Look.Message);
        ground.SetCornerRadius(22 * density);
        text.Background = ground;
        text.SetPadding((int)(20 * density), (int)(13 * density), (int)(20 * density), (int)(13 * density));
        SetContentView(text, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Center));
    }

    /// <summary>Back ends this share: it must not open later. A recording that waited before goes on waiting.</summary>
    private void LetGoBack(int number)
    {
        _goBack = () =>
        {
            if (!_done)
            {
                _back.Cancel();
                DictationService.Waiting.Cancel(number);
            }
            Finish();
        };
        OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(0, new Back(_goBack));
    }

    // Phones before Android 16 call this one instead.
#pragma warning disable CA1422, CS0672, CS0618
    public override void OnBackPressed()
    {
        if (_goBack != null) _goBack();
        else base.OnBackPressed();
    }
#pragma warning restore CA1422, CS0672, CS0618

    private sealed class Back(Action go) : Java.Lang.Object, IOnBackInvokedCallback
    {
        public void OnBackInvoked() => go();
    }

    /// <summary>Without the bubble nothing can be shown, so the setup screen opens on the problem. The recording opens once the bubble is on.</summary>
    private void OpenSetup() => StartActivity(new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.NewTask)!);

    private void Leave(string? message)
    {
        if (message != null) DictationService.Current?.Say(Words.Get(message));
        Finish();
    }
}
