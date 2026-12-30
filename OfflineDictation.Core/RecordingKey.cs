using System.Security.Cryptography;

namespace OfflineDictation.Core;

/// <summary>
/// Tells whether two recordings are the same sound. Another app may use one address again for a different recording,
/// so the address alone would bring back the wrong text.
/// </summary>
public static class RecordingKey
{
    public const long LongestRead = 64L * 1024 * 1024;

    /// <summary>Reads the whole recording. Size is -1 when it can only be read once; then, or when it is huge, the key is new every time.</summary>
    public static string Of(long size, Func<Stream> open)
    {
        if (size is <= 0 or > LongestRead) return Guid.NewGuid().ToString("N");
        using var stream = open();
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
