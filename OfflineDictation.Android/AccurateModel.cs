using System.Runtime.InteropServices;
using Android.Content;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

/// <summary>The slow, accurate Hebrew model. Uses about 1 GB, so only one exists at a time and it is freed right after use.</summary>
internal sealed unsafe partial class AccurateModel : IAccurateModel
{
    private static readonly SemaphoreSlim One = new(1, 1);
    private nint _session;
    private bool _held = true;

    public static string File(Context context) => Path.Combine(context.GetExternalFilesDir(null)!.AbsolutePath, "he-accurate-1", "model.gguf");

    public AccurateModel(string path, CancellationToken stop)
    {
        One.Wait(stop);
        int status = accurate_open(path, 4, out _session);
        if (status == 0) return;
        Dispose();
        throw new InvalidOperationException("Accurate model error " + status);
    }

    public string Transcribe(float[] samples, CancellationToken stop)
    {
        int* cancel = (int*)NativeMemory.AllocZeroed(sizeof(int));
        try
        {
            int status;
            byte* text;
            using (stop.Register(() => Volatile.Write(ref *cancel, 1)))
                fixed (float* p = samples) status = accurate_run(_session, "he", p, samples.Length, cancel, out text);
            stop.ThrowIfCancellationRequested();
            if (status != 0) throw new InvalidOperationException("Accurate model error " + status);
            return Marshal.PtrToStringUTF8((nint)text) ?? "";
        }
        finally { NativeMemory.Free(cancel); }
    }

    public void Dispose()
    {
        if (!_held) return;
        _held = false;
        if (_session != 0) accurate_close(_session);
        _session = 0;
        One.Release();
    }

    [LibraryImport("accurate", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int accurate_open(string path, int threads, out nint session);

    [LibraryImport("accurate", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int accurate_run(nint session, string language, float* samples, int count, int* cancel, out byte* text);

    [LibraryImport("accurate")]
    private static partial void accurate_close(nint session);
}
