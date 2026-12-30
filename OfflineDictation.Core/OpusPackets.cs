namespace OfflineDictation.Core;

/// <summary>
/// Puts several small Opus packets into one, without changing the sound (RFC 6716, 3.2.5). The phone's decoder needs about 3 ms for every
/// packet, however short it is, so a recording in 20 ms packets takes six times as long as the same frames in packets of 120 ms.
/// </summary>
public static class OpusPackets
{
    private const int Longest = 1200, LongestFrame = 1275;

    /// <summary>True when the next packet may be added: single frames of one kind, together at most 120 ms and small enough for the decoder.</summary>
    public static bool Fits(IReadOnlyList<byte[]> packets, byte[] next, int room)
    {
        byte[] first = packets[0];
        return Single(first) && Single(next) && first[0] == next[0]
            && (packets.Count + 1) * FrameLength(first[0]) <= Longest
            && 2 + packets.Sum(Size) + Size(next) <= room;

        static int Size(byte[] packet) => packet.Length + 1;
    }

    public static byte[] Join(IReadOnlyList<byte[]> packets)
    {
        if (packets.Count == 1) return packets[0];
        // "Any number of frames", each with its own length. The last length follows from the end of the packet.
        var joined = new List<byte> { (byte)(packets[0][0] | 3), (byte)(0x80 | packets.Count) };
        foreach (byte[] packet in packets.SkipLast(1))
        {
            int length = packet.Length - 1;
            if (length < 252) joined.Add((byte)length);
            else
            {
                int low = 252 + (length & 3);
                joined.Add((byte)low);
                joined.Add((byte)((length - low) / 4));
            }
        }
        foreach (byte[] packet in packets) joined.AddRange(packet.AsSpan(1));
        return [.. joined];
    }

    private static bool Single(byte[] packet) => packet.Length is > 0 and <= LongestFrame + 1 && (packet[0] & 3) == 0;

    /// <summary>In tenths of a millisecond, because the shortest frame is 2.5 ms.</summary>
    private static int FrameLength(byte kind)
    {
        int config = kind >> 3;
        if (config < 12) return (config % 4) switch { 0 => 100, 1 => 200, 2 => 400, _ => 600 };
        if (config < 16) return config % 2 == 0 ? 100 : 200;
        return (config % 4) switch { 0 => 25, 1 => 50, 2 => 100, _ => 200 };
    }
}
