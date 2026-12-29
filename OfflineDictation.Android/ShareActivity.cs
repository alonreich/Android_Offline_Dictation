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
        var service = DictationService.Current;
        // Only files another app hands over. A plain path could point another app's request at this app's own files.
        if (uri?.Scheme != ContentResolver.SchemeContent) uri = null;
        if (uri == null || service == null)
        {
            // Without the bubble no message can be shown, so the setup screen opens on the problem instead.
            if (service == null) StartActivity(new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.NewTask)!);
            Leave("No recording was shared");
            return;
        }
        var resolver = ContentResolver!;
        // The right to read the file ends with this screen, so open it first. An open file stays readable.
        _ = Task.Run(() =>
        {
            ParcelFileDescriptor? file = null;
            try { file = resolver.OpenFileDescriptor(uri, "r"); }
            catch (Exception ex) { Android.Util.Log.Error("OfflineDictation", "share failed: " + ex.GetType().Name); }
            RunOnUiThread(() =>
            {
                if (file != null) service.OpenVoiceNote(file, "", uri.ToString()!);
                Leave(file == null ? "This recording could not be opened" : null);
            });
        });
    }

    private void Leave(string? message)
    {
        if (message != null) DictationService.Current?.Say(Words.Get(message));
        Finish();
    }
}
