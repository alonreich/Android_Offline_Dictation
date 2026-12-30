using System.Text.RegularExpressions;

namespace OfflineDictation.Tests.Regression;

/// <summary>
/// The screens are Android code, which cannot run here. These tests only stop a repaired line from going back to what it was;
/// that it works is checked on the phone.
/// </summary>
public class ScreenSourceTests
{
    private const string Android = "OfflineDictation.Android/";
    private static readonly string Service = Source.Read(Android + "DictationService.cs"), Notes = Source.Read(Android + "DictationService.VoiceNotes.cs"),
        Setup = Source.Read(Android + "MainActivity.cs"), Cards = Source.Read(Android + "DictationService.FolderGuide.cs");

    [Fact] // Issue 6
    public void WithoutAFieldTheBoxIsPutAside() => Assert.Contains("if (reason == InsertResult.NoField) Fold();", Service);

    [Fact] // Issue 7: answers that come after a lock or the end of the service
    public void LateAnswersAreForgotten()
    {
        Assert.Contains("if (run != _searchRun) return;", Notes);
        string locked = Source.Read(Android + "DictationService.Lock.cs");
        Assert.Contains("ForgetSearch();", locked);
        Assert.Contains("Waiting.Lock();", locked);
        Assert.Contains("ForgetSearch();", Service[Service.IndexOf("bool OnUnbind", StringComparison.Ordinal)..Service.IndexOf("void UpdateBubble", StringComparison.Ordinal)]);
    }

    [Fact] // Issue 8
    public void TurningThePhoneDrawsTheBoxAgain() => Assert.Matches(@"string Appearance => .*\{Sideways\}", Service);

    [Fact] // Issue 9
    public void NewWordsScrollOnlyWhenTheEndIsInSight() => Assert.Matches(@"if \(atEnd\) scroll\.Post", Service);

    [Fact] // Issue 10
    public void TheMicrophoneSignFollowsListening()
    {
        Assert.Contains("ShowMicrophone(status, now.Listening);", Service);
        Assert.Contains("Resource.Drawable.ic_mic_off", Service);
    }

    [Fact] // Issues 12 and 13
    public void TheDayQuestionGoesBackAndStaysLow()
    {
        Assert.Contains("ShowDays(note, fits, from - page)", Notes);
        Assert.Contains("ShowCard(() => DaysCard(note, fits, from), () => Words.Get(\"Which day?\"), low: true);", Notes);
        Assert.Contains("GravityFlags.Bottom", Cards);
    }

    [Fact] // Issue 14
    public void TheLanguageKeySaysReadNotTranslate() => Assert.DoesNotMatch("\"In (English|Hebrew)\"", Notes);

    [Fact] // Issue 15
    public void AWrongFolderFromSettingsPointsAtSettings() => Assert.Contains("wrong && !_goBack) DictationService.Current?.Say(Words.Get(\"Wrong folder. Turn on Voice note access again\"))", Setup);

    [Fact] // Issue 16
    public void TheGreySwitchKeyComesBeforeItsHelp() =>
        Assert.True(Setup.IndexOf("_status.AddView(grey", StringComparison.Ordinal) < Setup.IndexOf("Tap ⋮ at the top", StringComparison.Ordinal));

    [Fact] // Issue 18
    public void BoxesAndCardsHaveAnEdge()
    {
        Assert.Contains("d.SetStroke(Math.Max(1, Dp(1)), look.Edge);", Service);
        Assert.Contains("Background = Panel()", Service);
        Assert.Contains("Background = Panel()", Cards);
    }

    [Fact] // Issue 19
    public void CloseIsRedOnlyWhileItAsks()
    {
        Assert.Contains("BoxAction.Close ? KeyStyle.Danger : KeyStyle.Neutral", Service);
        Assert.DoesNotMatch("Words\\.Get\\(\"Close\"\\), KeyStyle\\.Danger", Service + Notes);
    }

    [Fact] // Issue 20
    public void TheInstallerShowsEachFile()
    {
        string copy = Source.Read("developer_tools/Copy-SpeechFiles.ps1");
        Assert.True(copy.IndexOf("\"Copying: ", StringComparison.Ordinal) is > 0 and var at && at < copy.IndexOf("$Adb push", StringComparison.Ordinal));
        Assert.Matches(@"Copy-SpeechFiles\.ps1""\) -Adb \$Adb 2>&1 \| ForEach-Object \{[^}]*Say ", Source.Read("developer_tools/Install-App.ps1"));
    }

    [Fact] // Issues 22 and 23
    public void TitlesAreHeadingsOnTheSideOfTheLanguage()
    {
        Assert.Contains("TextDirection = Android.Views.TextDirection.Locale, AccessibilityHeading = heading", Setup);
        Assert.Equal(4, Regex.Count(Setup, "heading: true"));
    }

    [Fact] // Issue 25
    public void TheBoxIsBuiltBeforeTheTap()
    {
        Assert.Contains("_handler!.PostDelayed(BuildSpare, SpareDelayMs);", Service);
        Assert.Contains("_windows!.AddView(next.Root, BoxPlace());", Service);
        Assert.Contains("RemoveSoon(ref _bubble);", Service);
    }

    [Fact] // Issue 26: a force-stop switches the bubble off.
    public void NoGuideOrScriptForceStopsTheApp()
    {
        foreach (string file in new[] { "docs/setup.md", "docs/install.md", "developer_tools/Install-App.ps1", Android + "MainActivity.cs" })
            Assert.DoesNotMatch(@"am start -S|am force-stop", Source.Read(file));
    }
}
