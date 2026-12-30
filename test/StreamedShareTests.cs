using OfflineDictation.Core;

namespace OfflineDictation.Tests.Regression;

/// <summary>Two streamed recordings were taken for the same one, because both were read from their end. The second showed the text of the first.</summary>
public class StreamedShareTests
{
    private static Stream At(byte[] sound, int position) => new MemoryStream(sound) { Position = position };

    [Fact]
    public void ARecordingThatWasNotReadWholeIsNeverRecognised()
    {
        byte[] sound = [1, 2, 3, 4];
        foreach (int position in new[] { 4, 2 }) Assert.NotEqual(RecordingKey.Of(4, () => At(sound, position)), RecordingKey.Of(4, () => At(sound, position)));
        Assert.Equal(RecordingKey.Of(4, () => At(sound, 0)), RecordingKey.Of(4, () => At(sound, 0)));
    }

    [Fact]
    public void AKeptStreamStartsAtItsBeginning() =>
        Assert.Matches(@"Os\.Lseek\(memory, 0, OsConstants\.SeekSet\);\s+return", Source.Read("OfflineDictation.Android/StreamedSound.cs"));
}
