using System.Diagnostics;

namespace OfflineDictation.Tests;

/// <summary>The repository is public: Check-Private.ps1 must stop private data before a commit. The made-up values are put together here, so the check does not stop this file.</summary>
public class PrivateDataTests
{
    private const string GoodMail = "dev@example.com";

    [Theory]
    [InlineData("notes.md", "mail some.person" + "@" + "gmail.com", GoodMail, "e-mail address")]
    [InlineData("notes.md", @"C:\Us" + @"ers\somebody\x", GoodMail, "user folder")]
    [InlineData("notes.md", "call 05" + "2-123" + "4567", GoodMail, "phone number")]
    [InlineData("notes.md", "gh" + "p_abcdefghijklmnopqrstuvwxyz0123456789", GoodMail, "token or key")]
    [InlineData("notes.md", "pass" + "word = \"hunter2hunter2\"", GoodMail, "password in the text")]
    [InlineData("PTT-20260101-WA0001.opus", "sound", GoodMail, "may not be in git")]
    [InlineData("_bench/notes.txt", "x", GoodMail, "may not be in git")]
    [InlineData("release.keystore", "x", GoodMail, "may not be in git")]
    [InlineData("notes.md", "a\0b", GoodMail, "not readable as text")]
    [InlineData("notes.md", "fine", "some.person" + "@" + "gmail.com", "git e-mail address")]
    public void StopsPrivateData(string file, string text, string mail, string reason)
    {
        var (exit, output) = Check(file, text, mail);
        Assert.Equal(1, exit);
        Assert.Contains(reason, output);
        if (text.Length > 5) Assert.DoesNotContain(text, output); // The log is public too.
    }

    [Fact]
    public void LetsOrdinaryTextPass()
    {
        var (exit, output) = Check("notes.md", "Ordinary text, שלום, version 1.2.3, " + GoodMail, GoodMail);
        Assert.True(exit == 0, output);
    }

    private static (int Exit, string Output) Check(string file, string text, string mail)
    {
        string root = Directory.CreateTempSubdirectory("private-test").FullName;
        try
        {
            Run(root, "git", "init", "-q");
            Run(root, "git", "config", "user.name", "test");
            Run(root, "git", "config", "user.email", mail);
            string path = Path.Combine(root, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text + "\n");
            Run(root, "git", "add", "-f", file);
            string script = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../developer_tools/Check-Private.ps1"));
            return Run(root, "powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "-Staged");
        }
        finally
        {
            foreach (string item in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) File.SetAttributes(item, FileAttributes.Normal);
            Directory.Delete(root, true);
        }
    }

    private static (int Exit, string Output) Run(string folder, string program, params string[] words)
    {
        var start = new ProcessStartInfo(program, words) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string name in new[] { "GIT_DIR", "GIT_INDEX_FILE", "GIT_WORK_TREE", "GIT_AUTHOR_EMAIL", "GIT_COMMITTER_EMAIL" }) start.Environment.Remove(name);
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + errors.Result);
    }
}
