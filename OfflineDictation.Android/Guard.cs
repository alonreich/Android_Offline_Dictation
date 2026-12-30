using Android.App;
using Android.App.Job;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Android.Util;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

/// <summary>
/// Makes sure the bubble never stays dead in silence. Android marks an accessibility service as crashed when the phone kills the app,
/// and then leaves it dead while its switch still says On. Repair switches it off and on again; if that is not possible the user gets an alert.
/// It acts only while the user has the bubble switched on, and never switches it on for the first time.
/// </summary>
internal static class Guard
{
    private const string Tag = "OfflineDictation", Channel = "bubble", StepsChannel = "steps", WasOn = "bubbleWasOn", Repairing = "repairing";
    private const int AlertId = 1, StepsId = 2, JobId = 1, RoundMinutes = 15;
    // Android needs a moment to notice the switch. With one second it kept the service marked as crashed.
    private const int StartWaitMs = 4000, OffMs = 4000, StepAgainMs = 8000;
    private static readonly SemaphoreSlim One = new(1, 1);

    private static volatile BubbleRepair _state;

    /// <summary>For the setup screen: whether a repair runs or has failed.</summary>
    public static BubbleRepair State => _state;

    private static ISharedPreferences Memory(Context context) => context.GetSharedPreferences("settings", FileCreationMode.Private)!;

    private static string[] Enabled(Context context) =>
        (Settings.Secure.GetString(context.ContentResolver, Settings.Secure.EnabledAccessibilityServices) ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries);

    private static bool Ours(Context context, string name) => name == $"{context.PackageName}/{context.PackageName}.DictationService" || name == context.PackageName + "/.DictationService";

    public static bool SwitchedOn(Context context) => Enabled(context).Any(name => Ours(context, name));

    public static bool MayRepair(Context context) => context.CheckSelfPermission(Android.Manifest.Permission.WriteSecureSettings) == Permission.Granted;

    /// <summary>The bubble works. From now on its end is noticed.</summary>
    public static void Alive(Context context)
    {
        _state = BubbleRepair.None;
        Memory(context).Edit()!.PutBoolean(WasOn, true)!.PutBoolean(Repairing, false)!.Apply();
        Notes(context).Cancel(AlertId);
        Notes(context).Cancel(StepsId);
        // After a kill Android starts this service again within a second or so, and it calls Check.
        try { context.StartService(new Intent(context, typeof(GuardService))); }
        catch (Java.Lang.IllegalStateException ex) { Log.Warn(Tag, "guard not started: " + ex.GetType().Name); }
        var jobs = (JobScheduler)context.GetSystemService(Context.JobSchedulerService)!;
        if (jobs.GetPendingJob(JobId) == null)
            jobs.Schedule(new JobInfo.Builder(JobId, new ComponentName(context, Java.Lang.Class.FromType(typeof(GuardJob)))).SetPeriodic(RoundMinutes * 60_000L)!.SetPersisted(true)!.Build()!);
    }

    /// <summary>Looks whether the bubble should be running but is not, then repairs it or tells the user.</summary>
    public static async Task Check(Context context, string why)
    {
        if (!await One.WaitAsync(0).ConfigureAwait(false)) return;
        try
        {
            // Told before the first wait, so that Fix it is answered at once.
            if (DictationService.Current == null && MayRepair(context) && (SwitchedOn(context) || Memory(context).GetBoolean(Repairing, false))) _state = BubbleRepair.Running;
            // Android often starts the bubble by itself right after the app starts.
            for (int waited = 0; waited < StartWaitMs && DictationService.Current == null; waited += 250) await Task.Delay(250).ConfigureAwait(false);
            if (DictationService.Current != null) return;
            bool on = SwitchedOn(context), half = Memory(context).GetBoolean(Repairing, false);
            Log.Warn(Tag, $"guard: bubble not running, on={on} half repaired={half} after {why}");
            if ((on || half) && MayRepair(context))
            {
                _state = BubbleRepair.Running;
                if (await Repair(context).ConfigureAwait(false)) return;
                _state = BubbleRepair.Failed;
            }
            // The setup screen already shows it, or the steps to the switch do.
            if (MainActivity.InFront || _guiding) return;
            if (on || Memory(context).GetBoolean(WasOn, false)) Alert(context, Words.Get(on ? "The blue bubble stopped" : "The blue bubble is off"));
            // Said once. A user who switched it off on purpose is not reminded again.
            if (!on) Memory(context).Edit()!.PutBoolean(WasOn, false)!.Apply();
        }
        catch (Exception ex)
        {
            Log.Error(Tag, "guard failed: " + ex.GetType().Name);
            if (_state == BubbleRepair.Running) _state = BubbleRepair.Failed;
        }
        finally
        {
            if (_state == BubbleRepair.Running || DictationService.Current != null) _state = BubbleRepair.None;
            One.Release();
        }
    }

    private static async Task<bool> Repair(Context context)
    {
        // Remembered on disk, so that a kill in the middle cannot leave the bubble switched off.
        Memory(context).Edit()!.PutBoolean(Repairing, true)!.Commit();
        Write(context, [.. Enabled(context).Where(name => !Ours(context, name))]);
        await Task.Delay(OffMs).ConfigureAwait(false);
        // Read again: another app's switch may have changed in between.
        Write(context, [.. Enabled(context).Where(name => !Ours(context, name)), $"{context.PackageName}/{context.PackageName}.DictationService"]);
        for (int waited = 0; waited < 8000 && DictationService.Current == null; waited += 250) await Task.Delay(250).ConfigureAwait(false);
        bool works = DictationService.Current != null;
        Memory(context).Edit()!.PutBoolean(Repairing, false)!.Commit();
        Log.Info(Tag, "guard: repaired=" + works);
        return works;
    }

    private static void Write(Context context, string[] names)
    {
        Settings.Secure.PutString(context.ContentResolver, Settings.Secure.EnabledAccessibilityServices, string.Join(':', names));
        if (names.Length > 0) Settings.Secure.PutInt(context.ContentResolver, Settings.Secure.AccessibilityEnabled, 1);
    }

    private static NotificationManager Notes(Context context) => (NotificationManager)context.GetSystemService(Context.NotificationService)!;

    private static void Alert(Context context, string title) => Notify(context, AlertId, title, Words.Get("Tap to fix it."));

    /// <summary>While the bubble is off it cannot point at anything, so the steps come down from the top of the phone's page.
    /// It follows the switch: first the way to it, then "now turn it on".</summary>
    public static async Task LeadToSwitch(Context context)
    {
        int run = ++_leading;
        string way = Words.Get("{0} → Offline Dictation", PhoneFacts.Names(context).DownloadedApps), shown = "";
        bool wasOn = SwitchedOn(context);
        long offSince = 0, told = 0;
        int times = 0;
        _guiding = true;
        for (int i = 0; i < 360 && run == _leading && DictationService.Current == null; i++)
        {
            bool on = SwitchedOn(context);
            if (on) offSince = 0;
            else if (offSince == 0) offSince = SystemClock.ElapsedRealtime();
            string now = on ? "Turn it off" : wasOn && SystemClock.ElapsedRealtime() - offSince < OffMs ? "Wait…" : wasOn ? "Now turn it on" : "Turn it on";
            // The phone takes the banner away after a few seconds, so it comes back until the switch is right.
            if (now != shown || SystemClock.ElapsedRealtime() - told > StepAgainMs)
            {
                told = SystemClock.ElapsedRealtime();
                times = now == shown ? times + 1 : 0;
                // The page cannot be seen while the bubble is off, so the last step takes turns with the way to it.
                bool redPage = PhoneFacts.IsXiaomi && (now == "Now turn it on" || now == "Turn it on" && times % 2 == 1);
                Notify(context, StepsId, Words.Get(now), redPage ? Words.Get("Red page: tick the box, wait, tap OK") : way);
            }
            shown = now;
            await Task.Delay(500).ConfigureAwait(false);
        }
        if (run != _leading) return;
        _guiding = false;
        Notes(context).Cancel(StepsId);
    }

    private static int _leading;
    private static bool _guiding;

    public static void HideSteps(Context context)
    {
        _leading++;
        _guiding = false;
        Notes(context).Cancel(StepsId);
    }

    private static void Notify(Context context, int id, string title, string text)
    {
        bool steps = id == StepsId;
        var channel = new NotificationChannel(steps ? StepsChannel : Channel, Words.Get(steps ? "Setup steps" : "Bubble alerts"), NotificationImportance.High);
        // A step comes back again and again, so it makes no sound.
        if (steps) channel.SetSound(null, null);
        Notes(context).CreateNotificationChannel(channel);
        var screen = new Intent(context, typeof(MainActivity)).AddFlags(ActivityFlags.NewTask)!;
        // The alert says "Tap to fix it", so the tap starts the fix. The steps belong to a fix that already runs.
        if (!steps) screen.PutExtra(MainActivity.FixNow, true);
        var open = PendingIntent.GetActivity(context, id, screen, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        Notes(context).Notify(id, new Notification.Builder(context, steps ? StepsChannel : Channel).SetSmallIcon(Resource.Drawable.ic_mic_key)!.SetContentTitle(title)!.SetContentText(text.Split('\n')[0])!
            .SetStyle(new Notification.BigTextStyle().BigText(text))!.SetContentIntent(open)!.SetAutoCancel(true)!.Build());
        Log.Info(Tag, "guard: told the user, allowed=" + Notes(context).AreNotificationsEnabled());
    }
}

/// <summary>Does nothing but exist: Android starts it again after the phone killed the app, and that is the moment to look at the bubble.</summary>
[Service(Name = "com.offlinedictation.app.GuardService", Exported = false)]
public sealed class GuardService : Service
{
    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        DictationService.FollowPhoneLanguage(this);
        if (DictationService.Current == null) _ = Guard.Check(this, "restart");
        return StartCommandResult.Sticky;
    }
}

/// <summary>A cheap look every quarter of an hour, for a kill after which nothing else was started.</summary>
[Service(Name = "com.offlinedictation.app.GuardJob", Exported = true, Permission = "android.permission.BIND_JOB_SERVICE")]
public sealed class GuardJob : JobService
{
    public override bool OnStartJob(JobParameters? parameters)
    {
        DictationService.FollowPhoneLanguage(this);
        if (DictationService.Current != null) return false;
        _ = Look();
        return true;

        async Task Look()
        {
            await Guard.Check(this, "round").ConfigureAwait(false);
            JobFinished(parameters, false);
        }
    }

    public override bool OnStopJob(JobParameters? parameters) => false;
}

/// <summary>After a restart of the phone or an update of the app.</summary>
[BroadcastReceiver(Name = "com.offlinedictation.app.GuardReceiver", Exported = false)]
[IntentFilter([Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced])]
public sealed class GuardReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context?.ApplicationContext is not { } app) return;
        DictationService.FollowPhoneLanguage(app);
        var pending = GoAsync()!;
        _ = Look();

        async Task Look()
        {
            await Guard.Check(app, intent?.Action == Intent.ActionBootCompleted ? "phone restart" : "update").ConfigureAwait(false);
            pending.Finish();
        }
    }
}
