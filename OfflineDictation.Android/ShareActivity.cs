using Android.App;
using Android.Content;
using Android.OS;
using OfflineDictation.Core;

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
        // The right to read the file ends with this screen, so open it first. An open file stays readable.
        _ = Task.Run(() =>
        {
            ParcelFileDescriptor? file = null;
            string key = "";
            try
            {
                file = resolver.OpenFileDescriptor(uri, "r");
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

    /// <summary>Without the bubble nothing can be shown, so the setup screen opens on the problem. The recording opens once the bubble is on.</summary>
    private void OpenSetup() => StartActivity(new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.NewTask)!);

    private void Leave(string? message)
    {
        if (message != null) DictationService.Current?.Say(Words.Get(message));
        Finish();
    }
}
