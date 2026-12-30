using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

/// <summary>Reads from the phone what the setup screen and the bubble's alert need. Not for the screen thread.</summary>
internal static class PhoneFacts
{
    public static readonly bool IsXiaomi = new[] { "xiaomi", "redmi", "poco" }.Contains(Build.Manufacturer?.ToLowerInvariant());

    public static SetupFacts Read(Context context)
    {
        string package = context.PackageName!;
        var models = new SpeechModels(context);
        return new SetupFacts(
            context.CheckSelfPermission(Android.Manifest.Permission.RecordAudio) == Permission.Granted,
            ((NotificationManager)context.GetSystemService(Context.NotificationService)!).AreNotificationsEnabled(),
            Guard.SwitchedOn(context),
            DictationService.Current != null,
            // Choosing "No restrictions" on Xiaomi's battery page sets this; any other choice there clears it.
            ((PowerManager)context.GetSystemService(Context.PowerService)!).IsIgnoringBatteryOptimizations(package),
            IsXiaomi ? AutostartAllowed(context) : null,
            WhatsAppNotes.IconsOn(context), WhatsAppNotes.Folder(context) != null,
            models.IsInstalled(SpeechLanguage.English), File.Exists(AccurateModel.File(context)), models.CanDetect, IsXiaomi, Guard.State);
    }

    /// <summary>Xiaomi's Autostart switch has no public way to read it. Null means it could not be read.</summary>
    private static bool? AutostartAllowed(Context context)
    {
        try
        {
            var ops = (AppOpsManager)context.GetSystemService(Context.AppOpsService)!;
            var method = ops.Class.GetMethod("checkOpNoThrow", Java.Lang.Integer.Type!, Java.Lang.Integer.Type!, Java.Lang.Class.FromType(typeof(Java.Lang.String)));
            return method.Invoke(ops, Java.Lang.Integer.ValueOf(10008), Java.Lang.Integer.ValueOf(context.ApplicationInfo!.Uid), new Java.Lang.String(context.PackageName!)) is Java.Lang.Integer mode
                ? mode.IntValue() == 0 : null;
        }
        catch (Java.Lang.Exception) { return null; }
    }

    /// <summary>What the phone calls its own buttons, in its own language. English when they cannot be read.</summary>
    public static PhoneNames Names(Context context) => new(
        Name(context, "com.android.settings", "user_installed_services_category_title", PhoneNames.English.DownloadedApps),
        Name(context, "com.miui.securitycenter", "app_powerkeeper_no_restrict", PhoneNames.English.NoRestrictions));

    public static string Name(Context context, string package, string key, string english, string? resources = null)
    {
        try
        {
            var words = context.PackageManager!.GetResourcesForApplication(package);
            int id = words.GetIdentifier(key, "string", resources ?? package);
            return id == 0 ? english : words.GetString(id);
        }
        catch (Exception ex) when (ex is PackageManager.NameNotFoundException or Android.Content.Res.Resources.NotFoundException) { return english; }
    }
}
