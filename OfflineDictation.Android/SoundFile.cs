using System.Runtime.InteropServices;
using Android.Media;
using Android.OS;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

internal static class SoundFile
{
    private const int LongestSeconds = 15 * 60;

    /// <summary>Decodes any recording the phone can play to 16 kHz mono. Blocks, so never call it on the screen thread.</summary>
    public static float[] Decode(ParcelFileDescriptor file)
    {
        using var extractor = new MediaExtractor();
        extractor.SetDataSource(file.FileDescriptor!);
        for (int track = 0; track < extractor.TrackCount; track++)
        {
            var format = extractor.GetTrackFormat(track);
            string type = format.GetString(MediaFormat.KeyMime) ?? "";
            if (!type.StartsWith("audio/", StringComparison.Ordinal)) continue;
            // Most files tell their length, so a long one is refused before any work.
            if (format.ContainsKey(MediaFormat.KeyDuration) && format.GetLong(MediaFormat.KeyDuration) > LongestSeconds * 1_000_000L) throw new RecordingTooLongException();
            extractor.SelectTrack(track);
            using var codec = MediaCodec.CreateDecoderByType(type);
            codec.Configure(format, null, null, MediaCodecConfigFlags.None);
            codec.Start();
            try { return Read(extractor, codec, format); }
            finally
            {
                codec.Stop();
                codec.Release();
                extractor.Release();
            }
        }
        throw new InvalidDataException("No sound in this file.");
    }

    private static float[] Read(MediaExtractor extractor, MediaCodec codec, MediaFormat format)
    {
        int rate = format.GetInteger(MediaFormat.KeySampleRate), channels = format.GetInteger(MediaFormat.KeyChannelCount);
        var mono = new List<short>(rate * 30);
        using var info = new MediaCodec.BufferInfo();
        var opus = format.GetString(MediaFormat.KeyMime) == MediaFormat.MimetypeAudioOpus ? new OpusReader(extractor) : null;
        var idle = System.Diagnostics.Stopwatch.StartNew();
        for (bool sent = false; ;)
        {
            if (!sent && codec.DequeueInputBuffer(5000) is >= 0 and var input)
            {
                var room = codec.GetInputBuffer(input)!;
                long time = extractor.SampleTime;
                int size = opus != null ? opus.Read(room, out time) : extractor.ReadSampleData(room, 0);
                sent = size < 0;
                codec.QueueInputBuffer(input, 0, Math.Max(0, size), Math.Max(0, time), sent ? MediaCodecBufferFlags.EndOfStream : 0);
                if (opus == null) extractor.Advance();
            }
            int output = codec.DequeueOutputBuffer(info, 5000);
            if (output == (int)MediaCodecInfoState.OutputFormatChanged)
            {
                rate = codec.OutputFormat.GetInteger(MediaFormat.KeySampleRate);
                channels = codec.OutputFormat.GetInteger(MediaFormat.KeyChannelCount);
            }
            if (output < 0)
            {
                if (idle.ElapsedMilliseconds > 10_000) throw new InvalidDataException("The decoder stopped.");
                continue;
            }
            idle.Restart();
            if (info.Size > 0)
            {
                var bytes = new byte[info.Size];
                var buffer = codec.GetOutputBuffer(output)!;
                buffer.Position(info.Offset);
                buffer.Get(bytes);
                var samples = MemoryMarshal.Cast<byte, short>(bytes);
                for (int i = 0; i + channels <= samples.Length; i += channels)
                {
                    int sum = 0;
                    for (int c = 0; c < channels; c++) sum += samples[i + c];
                    mono.Add((short)(sum / channels));
                }
            }
            codec.ReleaseOutputBuffer(output, false);
            if (mono.Count > (long)rate * LongestSeconds) throw new RecordingTooLongException();
            if ((info.Flags & MediaCodecBufferFlags.EndOfStream) != 0) break;
        }
        return AudioTools.To16k(CollectionsMarshal.AsSpan(mono), rate);
    }

    /// <summary>Hands the decoder as much sound at once as Opus allows, because it is slow per packet and not per second of sound.</summary>
    private sealed class OpusReader(MediaExtractor extractor)
    {
        private readonly Java.Nio.ByteBuffer _buffer = Java.Nio.ByteBuffer.AllocateDirect(64 * 1024)!;
        private byte[]? _next;
        private long _nextTime;
        private bool _started;

        /// <summary>The size, or -1 at the end.</summary>
        public int Read(Java.Nio.ByteBuffer room, out long time)
        {
            if (!_started) Advance();
            _started = true;
            time = _nextTime;
            if (_next == null) return -1;
            var packets = new List<byte[]> { _next };
            Advance();
            while (_next != null && OpusPackets.Fits(packets, _next, room.Capacity()))
            {
                packets.Add(_next);
                Advance();
            }
            byte[] joined = OpusPackets.Join(packets);
            room.Clear();
            room.Put(joined);
            return joined.Length;
        }

        private void Advance()
        {
            _next = null;
            _buffer.Clear();
            int size = extractor.ReadSampleData(_buffer, 0);
            if (size < 0) return;
            _nextTime = extractor.SampleTime;
            _next = new byte[size];
            _buffer.Position(0);
            _buffer.Limit(size);
            _buffer.Get(_next);
            extractor.Advance();
        }
    }
}
