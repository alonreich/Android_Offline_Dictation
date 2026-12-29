using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using OfflineDictation.Core;

namespace OfflineDictation.Tests;

public partial class WordsTests
{
    [GeneratedRegex("""(?:Words\.Get|Say)\((?:[^"();]*[?:] *)?"([^"]+)"(?: : "([^"]+)")?""")]
    private static partial Regex Used();

    private static string Root([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..");

    [Fact]
    public void EveryTextHasHebrew()
    {
        var files = new[] { "OfflineDictation.Core", "OfflineDictation.Android" }.SelectMany(d => Directory.GetFiles(Path.Combine(Root(), d), "*.cs"));
        string[] used = [.. files.SelectMany(f => Used().Matches(File.ReadAllText(f))).SelectMany(m => new[] { m.Groups[1].Value, m.Groups[2].Value }).Where(t => t.Length > 0).Distinct()];
        used = [.. used, "Turn it off", "Wait…", "Now turn it on"];
        Assert.True(used.Length > 60, "found only " + used.Length);
        Assert.Equal([], used.Where(t => !Words.Knows(t)).ToArray());
    }
}
