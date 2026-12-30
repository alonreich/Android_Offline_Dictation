using System.Diagnostics;
using System.IO.Compression;
using OfflineDictation.Core;

namespace OfflineDictation.Tests.Regression;

/// <summary>The bugs of the sixth audit (2026-12-30): installation, release, repair of the bubble, and the last piece of sound. The numbers are those of that list.</summary>
[Collection(LanguageTests.Name)]
public class SixthAuditTests
{
    private const string Android = "OfflineDictation.Android/";
    private static readonly SetupFacts Good = new(true, true, true, true, true, true, true, true, true, true, true, true);

    /// <summary>A model that counts how many of its kind are held.</summary>
    private sealed class Counted : IStreamingRecognizer
    {
        public static int Held, Opened;
        private readonly FakeSpeech _speech = new("first", "second", "third");

        public Counted() { Interlocked.Increment(ref Held); Interlocked.Increment(ref Opened); }
        public string Text => _speech.Text;
        public bool IsEndpoint => false;
        public void Accept(float[] samples) => _speech.Accept(samples);
        public void Reset() => _speech.Reset();
        public string Finish() => _speech.Finish();
        public void Dispose() => Interlocked.Decrement(ref Held);
    }

    private static (FakeDictationPhone Phone, List<string> Sent) Writing()
    {
        var sent = new List<string>();
        var phone = new FakeDictationPhone();
        phone.Write = (request, done) => { sent.Add(request.Text); done(InsertResult.Arrived); };
        return (phone, sent);
    }

    [Fact] // Issue 2: the last piece came after Insert had already taken the text.
    public void InsertWaitsForTheLastPieceOfSound()
    {
        var (phone, sent) = Writing();
        var box = phone.Said();
        box.Insert();
        Assert.False(box.State.Listening);
        phone.Speak([1]);
        phone.Wait(DictationViewModel.LastSoundMs - 1);
        Assert.Empty(sent);
        phone.Wait(1);
        phone.Until(() => sent.Count > 0);
        Assert.Equal(["First second"], sent);
    }

    [Fact] // Issue 2
    public void InsertRightAfterPauseWaitsOnlyForTheRest()
    {
        var (phone, sent) = Writing();
        var box = phone.Said();
        box.Pause();
        phone.Wait(150);
        box.Insert();
        phone.Speak([1]);
        phone.Wait(50);
        phone.Until(() => sent.Count > 0);
        Assert.Equal(["First second"], sent);
    }

    [Fact] // Issue 2
    public void ClosingWhileInsertWaitsWritesNothing()
    {
        var (phone, sent) = Writing();
        var box = phone.Said();
        bool closed = false;
        box.Closed += () => closed = true;
        box.Insert();
        box.Dispose();
        phone.Wait(1000);
        Thread.Sleep(50);
        phone.RunPosted();
        Assert.True(closed);
        Assert.Empty(sent);
    }

    [Fact] // Issue 7: the piece that came after the lock opened the model again.
    public void AfterALockNoModelIsHeldAndTheLastWordIsKept()
    {
        (Counted.Held, Counted.Opened) = (0, 0);
        var phone = new FakeDictationPhone { Model = () => new Counted() };
        using var box = phone.Said();
        box.Lock();
        phone.Speak([1]);
        phone.Wait(DictationViewModel.LastSoundMs);
        phone.Until(() => box.State.Text == "First second" && Volatile.Read(ref Counted.Held) == 0);
        Assert.Equal(1, Counted.Opened);
        Assert.False(box.State.Listening);
    }

    [Fact] // Issue 4
    public void FixItWaitsRepairsOrOpensThePhonesPage()
    {
        Assert.Equal(BubbleFix.Repair, SetupViewModel.FixBubble(true, true, BubbleRepair.None));
        Assert.Equal(BubbleFix.OpenPage, SetupViewModel.FixBubble(true, false, BubbleRepair.None));
        Assert.Equal(BubbleFix.OpenPage, SetupViewModel.FixBubble(false, true, BubbleRepair.None));
        // The repair switches it off for a moment.
        Assert.Equal(BubbleFix.Wait, SetupViewModel.FixBubble(false, true, BubbleRepair.Running));
        // It used to try the same repair again, for ever and without a word.
        Assert.Equal(BubbleFix.OpenPage, SetupViewModel.FixBubble(true, true, BubbleRepair.Failed));
    }

    [Theory] // Issue 4
    [InlineData(true)]
    [InlineData(false)]
    public void ARunningRepairIsShownAndNothingIsAskedOfTheUser(bool switchedOn)
    {
        var stopped = Good with { AccessibilityOn = switchedOn, ServiceRunning = false };
        var problem = SetupViewModel.Describe(stopped with { Repair = BubbleRepair.Running }).Problem!;
        Assert.Equal((SetupStep.Accessibility, "Restarting the bubble…", true), (problem.Step, problem.Title, problem.Busy));
        Assert.Empty(problem.How);
        var failed = SetupViewModel.Describe(stopped with { Repair = BubbleRepair.Failed }).Problem!;
        Assert.False(failed.Busy);
        Assert.NotEmpty(failed.How);
        Assert.Null(SetupViewModel.Describe(Good with { Repair = BubbleRepair.Running }).Problem);
    }

    [Fact] // Issue 4
    public void TheSetupScreenFollowsTheRepair()
    {
        string setup = Source.Read(Android + "MainActivity.cs"), guard = Source.Read(Android + "Guard.cs");
        Assert.Contains("_fixNow && now.Problem is { Busy: false }", setup);
        Assert.Contains("fix.Enabled = !problem.Busy;", setup);
        Assert.Contains("_state = BubbleRepair.Failed;", guard);
        Assert.Contains("Guard.State);", Source.Read(Android + "PhoneFacts.cs"));
    }

    [Fact] // Issue 5: that it is fast is measured on the phone.
    public void ADayTapLeavesTheSlowWorkForLater()
    {
        string notes = Source.Read(Android + "DictationService.VoiceNotes.cs"), cards = Source.Read(Android + "DictationService.FolderGuide.cs");
        string open = notes[notes.IndexOf("void OpenSaved(", StringComparison.Ordinal)..notes.IndexOf("void Opened(", StringComparison.Ordinal)];
        Assert.True(open.IndexOf("Task.Run", StringComparison.Ordinal) is > 0 and var at && at < open.IndexOf("OpenFileDescriptor", StringComparison.Ordinal));
        Assert.Contains("RemoveSoon(ref _card);", cards);
        Assert.Contains("open.RemoveAllViews();", cards);
        Assert.Contains("RemoveSoon(ref _box);", notes);
        // Neither the bubble nor the T icons flash up between the card and the note.
        Assert.Contains("_card == null && !_opening", Source.Read(Android + "DictationService.cs"));
        Assert.Contains("_card != null || _opening;", notes);
    }

    [Fact] // Issues 1 and 6, with the real script in Windows PowerShell and a made-up phone
    public void OneRunCopiesEveryFileAndNamesItOnlyWhenComplete()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var place = new Place();
        var (exit, output) = CopyLikeTheInstaller(place, "ok");
        Assert.True(exit == 0, output);
        Assert.Contains("Done.", output);
        foreach (int n in new[] { 1, 2, 3 }) Assert.Equal(1000 * n, new FileInfo(place.At($"phone/audit-1/f{n}.bin")).Length);
        Assert.Empty(Directory.GetFiles(place.At("phone"), "*.part", SearchOption.AllDirectories));
        string[] pushes = [.. File.ReadAllLines(place.At("pushed.txt"))];
        Assert.Equal(3, pushes.Length);
        Assert.All(pushes, p => Assert.EndsWith(".part", p.Trim()));
        // What is there is left alone.
        Assert.Contains("Done.", CopyLikeTheInstaller(place, "ok").Output);
        Assert.Equal(3, File.ReadAllLines(place.At("pushed.txt")).Length);
    }

    [Theory] // Issue 6
    [InlineData("cut")]
    [InlineData("short")]
    public void ACutCopyNeverLooksComplete(string way)
    {
        if (!OperatingSystem.IsWindows()) return;
        using var place = new Place();
        string output = CopyLikeTheInstaller(place, way).Output;
        Assert.Contains("Copy failed: f1.bin", output);
        Assert.DoesNotContain("Done.", output);
        Assert.Empty(Directory.GetFiles(place.At("phone"), "*.bin", SearchOption.AllDirectories));
    }

    [Theory] // Issue 3
    [InlineData("")]
    [InlineData("joiner.int8.onnx")]
    public void ABuildWithoutTheHebrewModelStops(string missing)
    {
        using var place = new Place();
        foreach (string file in new[] { "encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt" })
            if (file != missing) File.WriteAllText(place.At(file), "made up");
        var (exit, output) = CheckBuild(place);
        Assert.Equal(missing.Length == 0, exit == 0);
        if (missing.Length > 0) Assert.Contains("missing from Assets/he: joiner.int8.onnx", output);
        Assert.Contains("Release.targets", Source.Read(Android + "OfflineDictation.Android.csproj"));
        Assert.Contains("*.onnx", Source.Read("developer_tools/Install-App.ps1"));
    }

    [Fact] // Issue 8: half a set of signing settings must not quietly sign with another key.
    public void IncompleteSigningSettingsStopTheBuild()
    {
        using var place = new Place();
        foreach (string file in new[] { "encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt" }) File.WriteAllText(place.At(file), "made up");
        var (exit, output) = CheckBuild(place, ("OFFLINE_DICTATION_KEYSTORE", place.At("none.keystore")));
        Assert.NotEqual(0, exit);
        Assert.Contains("signing settings are not complete", output);
        string targets = Source.Read(Android + "Release.targets");
        Assert.Contains("<AndroidSigningStorePass>env:", targets);
        Assert.Contains("<AndroidSigningKeyPass>env:", targets);
    }

    [Theory] // Issue 3, and nothing of a test build in a release
    [InlineData("good", 0, "Release is good")]
    [InlineData("model", 1, "missing speech file: encoder.int8.onnx")]
    [InlineData("sound", 1, "sound that does not belong: assets/test.wav")]
    [InlineData("provider", 1, "test-only part in AndroidManifest.xml")]
    public void AReleaseIsLookedInto(string kind, int code, string says)
    {
        if (!OperatingSystem.IsWindows()) return;
        using var place = new Place();
        string apk = place.At("made-up.apk");
        using (var zip = ZipFile.Open(apk, ZipArchiveMode.Create))
        {
            void Add(string name, string text)
            {
                using var to = new StreamWriter(zip.CreateEntry(name).Open());
                to.Write(text);
            }
            foreach (string file in new[] { "encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt" })
                if (kind != "model" || file != "encoder.int8.onnx") Add("assets/he/" + file, "made up");
            Add("AndroidManifest.xml", kind == "provider" ? "t\0e\0s\0t\0s\0h\0a\0r\0e\0" : "plain");
            Add("classes.dex", "plain");
            Add("res/raw/click.wav", "click");
            if (kind == "sound") Add("assets/test.wav", "sound");
        }
        // Copied, so that the sizes of the real model do not count here.
        Directory.CreateDirectory(place.At("developer_tools"));
        File.Copy(Source.At("developer_tools/Check-Release.ps1"), place.At("developer_tools/Check-Release.ps1"));
        var (exit, output) = Run("powershell", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", place.At("developer_tools/Check-Release.ps1"), "-Apk", apk]);
        Assert.Contains(says, output);
        Assert.Equal(code, exit);
        Assert.Contains("Check-Release.ps1", Source.Read("dev_build.cmd"));
        Assert.Contains("Check-Release.ps1", Source.Read("developer_tools/Install-App.ps1"));
    }

    [Fact] // Issue 9
    public void TheVersionMovedOnAndIsReported()
    {
        string project = Source.Read(Android + "OfflineDictation.Android.csproj");
        Assert.True(int.Parse(System.Text.RegularExpressions.Regex.Match(project, @"<ApplicationVersion>(\d+)<").Groups[1].Value) >= 2);
        Assert.DoesNotContain("<ApplicationDisplayVersion>0.1<", project);
        Assert.Contains("app = \"$(AppVersion)\"", Source.Read("developer_tools/Install-App.ps1"));
    }

    [Fact] // Issue 10
    public void TheGuideNamesTheAdbThatTheScriptsUse()
    {
        Assert.DoesNotMatch(@"[A-Z]:\\[^`]*adb\.exe", Source.Read("docs/setup.md"));
        Assert.Contains("_tools/android-sdk/platform-tools/adb.exe", Source.Read("docs/setup.md"));
        Assert.Contains("_tools/android-sdk/platform-tools/adb.exe", Source.Read("developer_tools/Copy-SpeechFiles.ps1"));
    }

    /// <summary>A folder of its own for one test, with a made-up phone.</summary>
    private sealed class Place : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("dictation-test").FullName;

        public string At(string path) => Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
        public void Dispose() => Directory.Delete(_root, true);
    }

    private static (int Exit, string Output) CheckBuild(Place place, params (string, string)[] settings)
    {
        string project = place.At("check.proj");
        File.WriteAllText(project, $"""<Project><PropertyGroup><HebrewModel>{place.At("")}/</HebrewModel></PropertyGroup><Import Project="{Source.At(Android + "Release.targets")}" /></Project>""");
        return Run("dotnet", ["msbuild", project, "-t:CheckRelease", "-nologo", "-nodeReuse:false"], settings);
    }

    /// <summary>The same call as in Install-App.ps1: errors go into the output, and the script itself decides.</summary>
    private static (int Exit, string Output) CopyLikeTheInstaller(Place place, string way)
    {
        foreach (string folder in new[] { "developer_tools", "speech-files/audit-1", "phone" }) Directory.CreateDirectory(place.At(folder));
        File.Copy(Source.At("developer_tools/Copy-SpeechFiles.ps1"), place.At("developer_tools/Copy-SpeechFiles.ps1"), true);
        foreach (int n in new[] { 1, 2, 3 }) File.WriteAllBytes(place.At($"speech-files/audit-1/f{n}.bin"), new byte[1000 * n]);
        File.WriteAllText(place.At("adb.cmd"), AdbCmd.ReplaceLineEndings("\r\n"));
        File.WriteAllText(place.At("like.ps1"), """
            param($Root)
            $ErrorActionPreference = "Continue"
            try { & "$Root\developer_tools\Copy-SpeechFiles.ps1" -Adb "$Root\adb.cmd" 2>&1 | ForEach-Object { "$_" } } catch { "$_" }
            exit 0
            """);
        return Run("powershell", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", place.At("like.ps1"), "-Root", place.At("")], ("MADE_UP_WAY", way));
    }

    // Like the real adb, it says "1 file pushed" where errors go.
    private const string AdbCmd = """
        @echo off
        setlocal
        set "here=%~dp0"
        set "top=/sdcard/Android/data/com.offlinedictation.app/files"
        if "%~1"=="push" goto push
        if "%~2"=="pm" (echo package:made-up& exit /b 0)
        for /f "tokens=1-4" %%a in ("%~2") do (
          if "%%a"=="stat" call :size "%%d"
          if "%%a"=="mkdir" call :folder "%%c"
          if "%%a"=="mv" call :rename "%%c" "%~2"
        )
        exit /b 0
        :place
        call set "name=%%~1"
        call set "name=%%name:%top%=%%"
        set "name=%here%phone%name:/=\%"
        exit /b 0
        :size
        call :place "%~1"
        if exist "%name%" for %%s in ("%name%") do echo %%~zs
        exit /b 0
        :folder
        call :place "%~1"
        if not exist "%name%" mkdir "%name%"
        exit /b 0
        :rename
        call :place "%~1"
        move /y "%name%" "%name:~0,-5%" >nul
        exit /b 0
        :push
        echo %~3>>"%here%pushed.txt"
        call :place "%~3"
        if "%MADE_UP_WAY%"=="ok" copy /y "%~2" "%name%" >nul
        if not "%MADE_UP_WAY%"=="ok" echo half>"%name%"
        if "%MADE_UP_WAY%"=="cut" (echo adb: error: device offline 1>&2& exit /b 1)
        echo %~2: 1 file pushed, 0 skipped. 1>&2
        exit /b 0
        """;

    private static (int Exit, string Output) Run(string program, string[] parts, params (string Name, string Value)[] settings)
    {
        var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string part in parts) start.ArgumentList.Add(part);
        // The test runner is itself a build tool, and its settings would confuse the one started here.
        foreach (string name in start.Environment.Keys.Where(k => k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase) || k.StartsWith("OFFLINE_DICTATION_", StringComparison.Ordinal)).ToArray()) start.Environment.Remove(name);
        foreach (var (name, value) in settings) start.Environment[name] = value;
        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        Assert.True(process.WaitForExit(60_000), program + " did not end");
        process.WaitForExit();
        return (process.ExitCode, output.Result + errors.Result);
    }
}
