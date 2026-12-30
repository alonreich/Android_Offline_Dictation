namespace OfflineDictation.Core;

public enum SetupStep { Microphone, Alerts, Accessibility, Battery, Autostart, WhatsAppIcons, VoiceNoteFolder, SpeechFiles }

/// <summary>What the guard is doing about a bubble that stopped. Failed stays until the bubble works again.</summary>
public enum BubbleRepair { None, Running, Failed }

/// <summary>What Fix it does for the bubble.</summary>
public enum BubbleFix { Wait, Repair, OpenPage }

/// <summary>Null means the phone does not have this setting or does not let the app read it. Then the user is not bothered with it.</summary>
public sealed record SetupFacts(
    bool Microphone, bool Alerts, bool AccessibilityOn, bool ServiceRunning, bool BatteryAllowed, bool? Autostart,
    bool IconsOn, bool WhatsAppFolder, bool EnglishFiles, bool AccurateFiles, bool DetectorFiles, bool Xiaomi, BubbleRepair Repair = BubbleRepair.None);

/// <summary>The names the phone itself shows, in the phone's language.</summary>
public sealed record PhoneNames(string DownloadedApps, string NoRestrictions)
{
    public static readonly PhoneNames English = new("Downloaded apps", "No restrictions");
}

/// <summary>Something that must be fixed. How is what the user taps, in order. Busy: the app is fixing it by itself.</summary>
public sealed record SetupProblem(SetupStep Step, string Title, string Why, IReadOnlyList<string> How, bool MayBeGrey = false, bool Busy = false);

/// <summary>A choice, never a problem. On is null when there is nothing to switch.</summary>
public sealed record SetupOption(SetupStep Step, string Title, string Detail, bool? On);

public sealed record SetupState(IReadOnlyList<SetupProblem> Problems, IReadOnlyList<SetupOption> Options)
{
    public SetupProblem? Problem => Problems.Count > 0 ? Problems[0] : null;

    public string Headline => Problems.Count switch { 0 => Words.Get("Ready"), 1 => Words.Get("1 thing to fix"), var n => Words.Get("{0} things to fix", n) };
}

public interface ISetupPlatform
{
    Task<SetupFacts> ReadFacts();
    PhoneNames Names { get; }
    void Open(SetupStep step);
    void Post(Action action);
}

/// <summary>Shows one problem at a time. Every problem is read from the phone, so the user never has to confirm anything.</summary>
public sealed class SetupViewModel(ISetupPlatform platform)
{
    private const long DayMs = 24 * 60 * 60 * 1000;
    private int _reading;

    public event Action<SetupState>? Changed;

    public void Refresh()
    {
        int number = ++_reading;
        _ = Read();

        async Task Read()
        {
            var facts = await platform.ReadFacts().ConfigureAwait(false);
            platform.Post(() => { if (number == _reading) Changed?.Invoke(Describe(facts, platform.Names)); });
        }
    }

    public void Fix(SetupProblem problem) => platform.Open(problem.Step);

    public void Choose(SetupOption option) => platform.Open(option.Step);

    /// <summary>Without the microphone nothing works, so that is always said. Other problems interrupt at most once a day.</summary>
    public static bool ShouldAlert(SetupProblem? problem, long lastAlertMs, long nowMs) =>
        problem != null && (problem.Step == SetupStep.Microphone || nowMs < lastAlertMs || nowMs - lastAlertMs >= DayMs);

    /// <summary>The app restarts its bubble itself when it can. After that failed only the phone's own page helps, so it is never tried for ever.</summary>
    public static BubbleFix FixBubble(bool switchedOn, bool mayRepair, BubbleRepair repair) => repair switch
    {
        BubbleRepair.Running => BubbleFix.Wait,
        BubbleRepair.Failed => BubbleFix.OpenPage,
        _ => switchedOn && mayRepair ? BubbleFix.Repair : BubbleFix.OpenPage,
    };

    public static SetupState Describe(SetupFacts f, PhoneNames? names = null)
    {
        names ??= PhoneNames.English;
        var problems = new List<SetupProblem>();
        // Xiaomi puts a warning page with a ten second wait in between.
        string[] warning = f.Xiaomi ? [Words.Get("Red page: tick the box, wait, tap OK")] : [];
        string list = Words.Get("Tap {0}", names.DownloadedApps), app = Words.Get("Tap {0}", "Offline Dictation");
        if (!f.Microphone)
            problems.Add(new(SetupStep.Microphone, Words.Get("Allow the microphone"), Words.Get("It listens only while you dictate."), []));
        if (!f.Alerts)
            problems.Add(new(SetupStep.Alerts, Words.Get("Allow alerts"), Words.Get("So you know if the bubble stops."), []));
        // The repair itself switches it off for a moment, and that is nothing for the user to fix.
        if (f.Repair == BubbleRepair.Running && !(f.AccessibilityOn && f.ServiceRunning))
            problems.Add(new(SetupStep.Accessibility, Words.Get("Restarting the bubble…"), Words.Get("This can take 20 seconds."), [], Busy: true));
        else if (!f.AccessibilityOn)
            problems.Add(new(SetupStep.Accessibility, Words.Get("Turn on the blue bubble"), Words.Get("The bubble types your words for you."),
                [list, app, Words.Get("Turn it on"), .. warning], MayBeGrey: true));
        else if (!f.ServiceRunning)
            problems.Add(new(SetupStep.Accessibility, Words.Get("The blue bubble stopped"), Words.Get("Turn it off and on again."),
                [list, app, Words.Get("Turn it off. Count to 5. Turn it on"), .. warning]));
        if (!f.BatteryAllowed)
            problems.Add(new(SetupStep.Battery, Words.Get("Keep the bubble working"), Words.Get("Saving battery can stop it."), f.Xiaomi ? [Words.Get("Tap {0}", names.NoRestrictions)] : []));
        // Without it Xiaomi does not let the app start again after the phone closed it, so it could not repair itself or even warn.
        if (f.Autostart == false)
            problems.Add(new(SetupStep.Autostart, Words.Get("Let the bubble come back"), Words.Get("If the phone closes it, it starts again."), [Words.Get("Turn on {0}", "Offline Dictation")]));

        var options = new List<SetupOption>
        {
            new(SetupStep.WhatsAppIcons, Words.Get("T icons in WhatsApp"), Words.Get("Tap T beside a voice note to transcribe it."), f.IconsOn),
            new(SetupStep.VoiceNoteFolder, Words.Get("Voice note access"), Words.Get("Needed for the T icons. Nothing leaves your phone."), f.WhatsAppFolder),
        };
        string[] missing = [.. new[] { (f.EnglishFiles, "English"), (f.AccurateFiles, "accurate Hebrew"), (f.DetectorFiles, "language detection") }.Where(x => !x.Item1).Select(x => Words.Get(x.Item2))];
        if (missing.Length > 0)
            options.Add(new(SetupStep.SpeechFiles, Words.Get("Speech files missing"), Words.Get("Copy them from the computer: {0}", string.Join(", ", missing)), null));
        return new SetupState(problems, options);
    }
}
