#if TEST_AUDIO
using Android.Content;
using Android.Database;
using Android.OS;

namespace OfflineDictation.Droid;

/// <summary>Test builds only: shares share-en.ogg the way other apps do. "stream" can be read once, "slow" opens after six seconds, "broken" ends halfway with an error.</summary>
[ContentProvider(["com.offlinedictation.app.testshare"], Name = "com.offlinedictation.app.TestShare", Exported = true)]
public sealed class TestShare : ContentProvider
{
    public override ParcelFileDescriptor? OpenFile(Android.Net.Uri uri, string mode)
    {
        string sound = Path.Combine(Context!.GetExternalFilesDir(null)!.AbsolutePath, "share-en.ogg"), way = uri.LastPathSegment ?? "";
        if (way == "slow")
        {
            Thread.Sleep(6000);
            return ParcelFileDescriptor.Open(new Java.IO.File(sound), ParcelFileMode.ReadOnly);
        }
        var pipe = ParcelFileDescriptor.CreateReliablePipe()!;
        _ = Task.Run(() =>
        {
            byte[] all = File.ReadAllBytes(sound);
            using var to = new Java.IO.FileOutputStream(pipe[1].FileDescriptor);
            to.Write(all, 0, way == "broken" ? all.Length / 2 : all.Length);
            if (way == "broken") pipe[1].CloseWithError("made up");
            else pipe[1].Close();
        });
        return pipe[0];
    }

    public override bool OnCreate() => true;
    public override string? GetType(Android.Net.Uri uri) => "audio/ogg";
    public override ICursor? Query(Android.Net.Uri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder) => null;
    public override Android.Net.Uri? Insert(Android.Net.Uri uri, ContentValues? values) => null;
    public override int Delete(Android.Net.Uri uri, string? selection, string[]? selectionArgs) => 0;
    public override int Update(Android.Net.Uri uri, ContentValues? values, string? selection, string[]? selectionArgs) => 0;
}
#endif
