using Android.OS;
using Android.Systems;

namespace OfflineDictation.Droid;

/// <summary>Some apps hand over a stream that can be read only once. The decoder must be able to go back, so the sound is kept in a nameless file in memory; nothing touches the disk.</summary>
internal static class StreamedSound
{
    private const long Largest = 64L * 1024 * 1024;
    private const int LookMs = 200, SilentMs = 30_000;

    /// <summary>Blocks until all of it arrived. The caller closes the stream.</summary>
    public static ParcelFileDescriptor Keep(ParcelFileDescriptor stream, CancellationToken stop)
    {
        var memory = Os.Memfd_create("shared sound", 0)!;
        try
        {
            using var from = new Java.IO.FileInputStream(stream.FileDescriptor);
            using var to = new Java.IO.FileOutputStream(memory);
            var part = new byte[64 * 1024];
            var ready = new StructPollfd { Fd = stream.FileDescriptor, Events = (short)OsConstants.Pollin };
            long size = 0;
            for (var silent = System.Diagnostics.Stopwatch.StartNew(); ;)
            {
                stop.ThrowIfCancellationRequested();
                // A read alone could wait for ever and would not notice Back.
                if (Os.Poll([ready], LookMs) == 0)
                {
                    if (silent.ElapsedMilliseconds > SilentMs) throw new IOException("The stream stopped.");
                    continue;
                }
                int count = from.Read(part);
                if (count < 0) break;
                if ((size += count) > Largest) throw new IOException("The stream is too large.");
                to.Write(part, 0, count);
                silent.Restart();
            }
            // The other app can say that it failed halfway.
            stream.CheckError();
            // Writing left the reading position at the end. From there every recording looks empty, and so the same.
            Os.Lseek(memory, 0, OsConstants.SeekSet);
            return ParcelFileDescriptor.Dup(memory)!;
        }
        finally { Os.Close(memory); }
    }
}
