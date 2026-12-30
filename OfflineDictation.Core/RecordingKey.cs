using System.Security.Cryptography;

namespace OfflineDictation.Core;

/// <summary>
/// Tells whether two recordings are the same sound. Another app may use one address again for a different recording,
/// so the address alone would bring back the wrong text.
/// </summary>
public static class RecordingKey
{
    public const long LongestRead = 64L * 1024 * 1024;

    /// <summary>Reads the whole recording. Size is -1 when it can only be read once; then, or when it is huge, or reading fails or does not give all of it, the key is new every time, so it never brings back the text of another recording.</summary>
    public static string Of(long size, Func<Stream> open)
    {
        if (size is <= 0 or > LongestRead) return New();
        try
        {
            using var stream = open();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var part = new byte[64 * 1024];
            long read = 0;
            for (int count; (count = stream.Read(part)) > 0; read += count) hash.AppendData(part, 0, count);
            // A part of a recording, or nothing, can be the same for two different ones.
            return read == size ? Convert.ToHexString(hash.GetHashAndReset()) : New();
        }
        catch (Exception) { return New(); }

        static string New() => Guid.NewGuid().ToString("N");
    }
}
