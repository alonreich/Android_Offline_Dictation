using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Android.Media;
using Android.OS;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

/// <summary>
/// Hands the decoder many packets in one buffer and takes the sound back in large pieces (Android 15 and newer, not every decoder).
/// Each trip to the decoder costs about 2 ms however small the packet is, so a long m4a took more than a minute without this.
/// </summary>
internal static class BatchDecoder
{
    private const int InputBytes = 64 * 1024, OutputBytes = 512 * 1024, SilentMs = 10_000;

    [System.Runtime.Versioning.SupportedOSPlatform("android35.0")]
    public static bool Fits(string type)
    {
        // Opus packets are joined by OpusPackets, which works on every phone.
        if (type == MediaFormat.MimetypeAudioOpus) return false;
        try
        {
            using var codec = MediaCodec.CreateDecoderByType(type);
            bool can = codec.CodecInfo.GetCapabilitiesForType(type)?.IsFeatureSupported("multiple-frames") == true;
            codec.Release();
            return can;
        }
        catch (Java.Lang.Exception) { return false; }
    }

    private sealed record Turn(int Index, bool Input, (int Offset, int Size, bool End)[] Parts, Exception? Error = null);

    private sealed class Listener(BlockingCollection<Turn> turns) : MediaCodec.Callback
    {
        public override void OnInputBufferAvailable(MediaCodec codec, int index) => turns.Add(new(index, true, []));
        public override void OnOutputBufferAvailable(MediaCodec codec, int index, MediaCodec.BufferInfo info) => turns.Add(new(index, false, [Part(info)]));
        public override void OnOutputBuffersAvailable(MediaCodec codec, int index, Java.Util.ArrayDeque infos)
        {
            var parts = new List<(int, int, bool)>();
            while (infos.PollFirst() is MediaCodec.BufferInfo info) parts.Add(Part(info));
            turns.Add(new(index, false, [.. parts]));
        }
        public override void OnError(MediaCodec codec, MediaCodec.CodecException e) => turns.Add(new(-1, false, [], e));
        public override void OnOutputFormatChanged(MediaCodec codec, MediaFormat format) { }

        private static (int, int, bool) Part(MediaCodec.BufferInfo info) => (info.Offset, info.Size, (info.Flags & MediaCodecBufferFlags.EndOfStream) != 0);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android35.0")]
    public static float[] Read(MediaExtractor extractor, string type, Action<int> percent, CancellationToken stop)
    {
        var format = extractor.GetTrackFormat(extractor.SampleTrackIndex);
        format.SetInteger(MediaFormat.KeyMaxInputSize, InputBytes);
        format.SetInteger(MediaFormat.KeyBufferBatchMaxOutputSize, OutputBytes);
        format.SetInteger(MediaFormat.KeyBufferBatchThresholdOutputSize, OutputBytes / 2);
        using var thread = new HandlerThread("decoder");
        thread.Start();
        using var turns = new BlockingCollection<Turn>();
        var codec = MediaCodec.CreateDecoderByType(type);
        try
        {
            codec.SetCallback(new Listener(turns), new Handler(thread.Looper!));
            codec.Configure(format, null, null, MediaCodecConfigFlags.None);
            codec.Start();
            var progress = new SoundFile.Progress(format, percent);
            var mono = new List<short>();
            int rate = 0;
            for (bool sent = false, ended = false; !ended;)
            {
                if (!turns.TryTake(out var turn, SilentMs, stop)) throw new InvalidDataException("The decoder stopped.");
                if (turn.Error != null) throw turn.Error;
                if (turn.Input)
                {
                    if (!sent) sent = Send(extractor, codec, turn.Index);
                    continue;
                }
                var now = codec.GetOutputFormat(turn.Index);
                rate = now.GetInteger(MediaFormat.KeySampleRate);
                int channels = now.GetInteger(MediaFormat.KeyChannelCount);
                var buffer = codec.GetOutputBuffer(turn.Index)!;
                foreach (var (offset, size, end) in turn.Parts)
                {
                    ended |= end;
                    if (size == 0) continue;
                    var bytes = new byte[size];
                    buffer.Position(offset);
                    buffer.Get(bytes);
                    SoundFile.Mix(bytes, channels, mono);
                }
                codec.ReleaseOutputBuffer(turn.Index, false);
                progress.At(mono.Count, rate);
                if (mono.Count > (long)rate * SoundFile.LongestSeconds) throw new RecordingTooLongException();
            }
            return rate == 0 ? [] : AudioTools.To16k(CollectionsMarshal.AsSpan(mono), rate, stop);
        }
        finally
        {
            // After this no callback comes any more.
            codec.Release();
            thread.QuitSafely();
            thread.Join();
        }
    }

    /// <summary>Fills one buffer with as many packets as fit. True after the last one.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("android35.0")]
    private static bool Send(MediaExtractor extractor, MediaCodec codec, int index)
    {
        var room = codec.GetInputBuffer(index)!;
        var packets = new Java.Util.ArrayDeque();
        int at = 0;
        while (extractor.SampleSize is >= 0 and var next)
        {
            if (at + next > room.Capacity())
            {
                if (at == 0) throw new InvalidDataException("A packet is too large.");
                codec.QueueInputBuffers(index, packets);
                return false;
            }
            int size = extractor.ReadSampleData(room, at);
            var info = new MediaCodec.BufferInfo();
            info.Set(at, size, extractor.SampleTime, 0);
            packets.Add(info);
            at += size;
            extractor.Advance();
        }
        if (at == 0) codec.QueueInputBuffer(index, 0, 0, 0, MediaCodecBufferFlags.EndOfStream);
        else
        {
            // The end travels with the last packet.
            var last = (MediaCodec.BufferInfo)packets.PeekLast()!;
            last.Set(last.Offset, last.Size, last.PresentationTimeUs, MediaCodecBufferFlags.EndOfStream);
            codec.QueueInputBuffers(index, packets);
        }
        return true;
    }
}
