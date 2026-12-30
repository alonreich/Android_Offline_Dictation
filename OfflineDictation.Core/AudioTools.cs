using System.Buffers.Binary;

namespace OfflineDictation.Core;

public static class AudioTools
{
    public const int Rate = 16000;

    /// <summary>Converts mono sound to 16 kHz with a smooth low-pass filter.</summary>
    public static float[] To16k(ReadOnlySpan<short> input, int rate, CancellationToken stop = default)
    {
        const double lobes = 16;
        double step = (double)rate / Rate, cutoff = Math.Min(1, 1 / step) * 0.95, half = lobes / cutoff;
        var output = new float[(int)(input.Length / step)];
        const int phases = 64;
        int width = (int)Math.Ceiling(half) * 2 + 1, centre = width / 2;
        var table = new float[phases + 1][];
        for (int p = 0; p <= phases; p++)
        {
            table[p] = new float[width];
            double sum = 0;
            for (int k = 0; k < width; k++)
            {
                double x = k - centre - (double)p / phases;
                if (Math.Abs(x) >= half) continue;
                double a = Math.PI * x * cutoff, w = 0.5 + 0.5 * Math.Cos(Math.PI * x / half);
                double v = (Math.Abs(a) < 1e-9 ? 1 : Math.Sin(a) / a) * w;
                table[p][k] = (float)v;
                sum += v;
            }
            for (int k = 0; k < width; k++) table[p][k] /= (float)sum;
        }
        for (int i = 0; i < output.Length; i++)
        {
            if (i % Rate == 0) stop.ThrowIfCancellationRequested();
            double at = i * step;
            int whole = (int)at;
            float[] filter = table[(int)Math.Round((at - whole) * phases)];
            float value = 0;
            for (int k = Math.Max(0, centre - whole), end = Math.Min(width, input.Length - whole + centre); k < end; k++)
                value += filter[k] * input[whole + k - centre];
            output[i] = value / 32768f;
        }
        return output;
    }

    /// <summary>Cuts long sound at its quietest moments into pieces of at most 29 seconds.</summary>
    public static List<Range> Split(ReadOnlySpan<float> samples)
    {
        const int longest = 29 * Rate, earliest = 20 * Rate, window = Rate / 5;
        var pieces = new List<Range>();
        int start = 0;
        while (samples.Length - start > longest)
        {
            int best = start + longest;
            float quietest = float.MaxValue;
            for (int at = start + earliest; at + window <= start + longest; at += window / 2)
            {
                float energy = 0;
                foreach (float s in samples.Slice(at, window)) energy += s * s;
                if (energy >= quietest) continue;
                (quietest, best) = (energy, at + window / 2);
            }
            pieces.Add(start..best);
            start = best;
        }
        if (samples.Length > start) pieces.Add(start..samples.Length);
        return pieces;
    }

    /// <summary>Length of an Ogg Opus file from its first and last bytes, or null if it is not one.</summary>
    public static double? OpusSeconds(ReadOnlySpan<byte> head, ReadOnlySpan<byte> tail)
    {
        int opus = head.IndexOf("OpusHead"u8), page = tail.LastIndexOf("OggS"u8);
        if (opus < 0 || opus + 12 > head.Length || page < 0 || page + 14 > tail.Length) return null;
        long end = BinaryPrimitives.ReadInt64LittleEndian(tail[(page + 6)..]);
        int skip = BinaryPrimitives.ReadUInt16LittleEndian(head[(opus + 10)..]);
        return end > skip ? (end - skip) / 48000.0 : null;
    }
}
