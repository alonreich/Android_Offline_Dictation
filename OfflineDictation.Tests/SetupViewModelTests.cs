using OfflineDictation.Core;

namespace OfflineDictation.Tests;

public class SetupViewModelTests
{
    private const long Day = 24 * 60 * 60 * 1000;
    private static readonly SetupFacts Good = new(true, true, true, true, true, true, true, true, true, true, true, true);

    private static SetupStep[] Problems(SetupFacts f) => [.. SetupViewModel.Describe(f).Problems.Select(p => p.Step)];

    private static SetupOption? Option(SetupFacts f, SetupStep step) => SetupViewModel.Describe(f).Options.SingleOrDefault(o => o.Step == step);

    [Fact]
    public void EverythingOnShowsNoProblem()
    {
        var s = SetupViewModel.Describe(Good);
        Assert.Null(s.Problem);
        Assert.Equal("Ready", s.Headline);
        Assert.Equal([SetupStep.WhatsAppIcons, SetupStep.VoiceNoteFolder], s.Options.Select(o => o.Step));
    }

    [Fact]
    public void ProblemsComeOneAtATimeInOrder()
    {
        var f = Good with { Microphone = false, AccessibilityOn = false, ServiceRunning = false, BatteryAllowed = false, Alerts = false, Autostart = false };
        Assert.Equal([SetupStep.Microphone, SetupStep.Alerts, SetupStep.Accessibility, SetupStep.Battery, SetupStep.Autostart], Problems(f));
        Assert.Equal("5 things to fix", SetupViewModel.Describe(f).Headline);
        Assert.Equal(SetupStep.Accessibility, SetupViewModel.Describe(f with { Microphone = true, Alerts = true }).Problem!.Step);
        Assert.Equal("1 thing to fix", SetupViewModel.Describe(Good with { Autostart = false }).Headline);
    }

    [Fact]
    public void BatteryNamesTheChoiceThisPhoneShows()
    {
        var f = Good with { BatteryAllowed = false };
        Assert.Equal("Tap No restrictions", SetupViewModel.Describe(f).Problem!.How[0]);
        Assert.Equal("Tap ללא הגבלות", SetupViewModel.Describe(f, new PhoneNames("אפליקציות", "ללא הגבלות")).Problem!.How[0]);
        Assert.Empty(SetupViewModel.Describe(f with { Xiaomi = false }).Problem!.How);
    }

    [Fact]
    public void WhatCannotBeReadOrIsOptionalIsNotAProblem()
    {
        Assert.Empty(Problems(Good with { Autostart = null }));
        Assert.Empty(Problems(Good with { WhatsAppFolder = false, IconsOn = false, EnglishFiles = false, DetectorFiles = false }));
    }

    [Fact]
    public void ServiceStoppedByThePhoneIsAProblem()
    {
        var problem = SetupViewModel.Describe(Good with { ServiceRunning = false }).Problem!;
        Assert.Equal(SetupStep.Accessibility, problem.Step);
        Assert.Contains("Count to 5", problem.How[^2]);
        Assert.Contains("Red page", problem.How[^1]);
        Assert.DoesNotContain(SetupViewModel.Describe(Good with { ServiceRunning = false, Xiaomi = false }).Problem!.How, h => h.Contains("Red page"));
        // It was on before, so the phone allows it.
        Assert.False(problem.MayBeGrey);
        Assert.True(SetupViewModel.Describe(Good with { AccessibilityOn = false }).Problem!.MayBeGrey);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IconsCanBeTurnedOffWithOrWithoutTheFolder(bool folder)
    {
        var f = Good with { WhatsAppFolder = folder };
        Assert.True(Option(f, SetupStep.WhatsAppIcons)!.On);
        Assert.False(Option(f with { IconsOn = false }, SetupStep.WhatsAppIcons)!.On);
        Assert.Equal(folder, Option(f with { IconsOn = false }, SetupStep.VoiceNoteFolder)!.On);
    }

    [Fact]
    public void MissingSpeechFilesAreNamed() =>
        Assert.Contains("English, language detection", Option(Good with { EnglishFiles = false, DetectorFiles = false }, SetupStep.SpeechFiles)!.Detail);

    [Fact]
    public void AlertsOnceADayButAlwaysForTheMicrophone()
    {
        var lost = SetupViewModel.Describe(Good with { BatteryAllowed = false }).Problem;
        var deaf = SetupViewModel.Describe(Good with { Microphone = false }).Problem;
        const long now = 100 * Day;
        Assert.False(SetupViewModel.ShouldAlert(null, 0, now));
        Assert.True(SetupViewModel.ShouldAlert(lost, 0, now));
        Assert.False(SetupViewModel.ShouldAlert(lost, now - Day + 1, now));
        Assert.True(SetupViewModel.ShouldAlert(lost, now - Day, now));
        // A clock set back must not silence it.
        Assert.True(SetupViewModel.ShouldAlert(lost, now + Day, now));
        Assert.True(SetupViewModel.ShouldAlert(deaf, now, now));
    }
}
