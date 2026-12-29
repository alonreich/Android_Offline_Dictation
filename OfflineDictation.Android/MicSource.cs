using Android.Media;
using Android.OS;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

/// <summary>Opens, reads and closes the microphone on its own thread, so neither start nor stop holds up the screen.</summary>
internal sealed class MicSource : IDisposable
{
    public const int Rate = 16000;
    private const int Chunk = Rate / 10;
    private static Thread? _last;
    private readonly Func<float[], bool> _heard;
    private readonly Action<MicProblem> _changed;
    private volatile bool _stop;
    private MicProblem _problem;

    public MicSource(Func<float[], bool> heard, Action<MicProblem> changed)
    {
        (_heard, _changed) = (heard, changed);
        var thread = new Thread(() => Run(Interlocked.Exchange(ref _last, Thread.CurrentThread))) { IsBackground = true, Name = "mic" };
        thread.Start();
    }

    public void Dispose() => _stop = true;

    private void Run(Thread? previous)
    {
        previous?.Join(2000);
        if (_stop) return;
        try
        {
            Process.SetThreadPriority(Android.OS.ThreadPriority.UrgentAudio);
            Record();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or Java.Lang.Exception)
        {
            Report(MicProblem.Failed);
        }
    }

    private void Report(MicProblem problem)
    {
        if (problem == _problem) return;
        _problem = problem;
        _changed(problem);
    }

    private void Hand(float[] samples, bool silenced)
    {
        bool taken = _heard(samples);
        if (!_stop) Report(silenced ? MicProblem.UsedByAnotherApp : taken ? MicProblem.None : MicProblem.Busy);
    }

#if TEST_AUDIO
    private static int _at;

    private void Record()
    {
        string path = Path.Combine(Android.App.Application.Context.GetExternalFilesDir(null)!.AbsolutePath, "test.wav");
        byte[] wav = File.ReadAllBytes(path);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int n = 0; !_stop; n++)
        {
            var samples = new float[Chunk];
            for (int i = 0; i < Chunk; i++)
            {
                int at = 44 + (_at * Chunk + i) * 2;
                if (at + 1 < wav.Length) samples[i] = BitConverter.ToInt16(wav, at) / 32768f;
            }
            _at++;
            Hand(samples, false);
            Thread.Sleep((int)Math.Max(0, (n + 1) * 100 - clock.ElapsedMilliseconds));
        }
    }
#else
    private void Record()
    {
        int min = AudioRecord.GetMinBufferSize(Rate, ChannelIn.Mono, Encoding.Pcm16bit);
        using var record = new AudioRecord(AudioSource.VoiceRecognition, Rate, ChannelIn.Mono, Encoding.Pcm16bit, Math.Max(min, Rate * 2));
        try
        {
            if (record.State != State.Initialized) throw new InvalidOperationException("The microphone did not start.");
            record.StartRecording();
            var buffer = new short[Chunk];
            bool silenced = false;
            for (int count = 0; !_stop; count++)
            {
                int n = record.Read(buffer, 0, buffer.Length);
                if (n < 0) throw new InvalidOperationException("The microphone stopped.");
                if (count % 10 == 0) silenced = record.ActiveRecordingConfiguration?.IsClientSilenced ?? false;
                var samples = new float[n];
                for (int i = 0; i < n; i++) samples[i] = buffer[i] / 32768f;
                Hand(samples, silenced);
            }
            record.Stop();
        }
        finally { record.Release(); }
    }
#endif
}
