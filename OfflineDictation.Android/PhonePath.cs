using Android.Content;
using Android.Graphics;
using Android.Views.Accessibility;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

/// <summary>Where to point: at a thing on the phone's page, at nothing but "swipe up" when it is further down, or only at words, for a page that cannot be read.</summary>
internal sealed record PhoneTarget(Rect? Place, string? Tell = null, bool Down = false, bool AlreadyOn = false);

/// <summary>
/// The way through the phone's own pages for each setting. The last thing to tap comes first in every list, so whatever page the user is on,
/// the arrow points at the deepest step that is visible. Buttons are found by their id, or by the phone's own word for them, never by position.
/// </summary>
internal static class PhonePath
{
    private const string Permission = "com.android.permissioncontroller:id/", Button1 = "android:id/button1", Security = "com.miui.securitycenter", App = "Offline Dictation";

    private sealed record Stop(string? Id = null, string? Name = null, bool UnlessTicked = false);

    /// <summary>Pages that belong to a fix. Any other app in front means the user left.</summary>
    public static bool IsPhonePage(string package) =>
        package is "com.android.settings" or Security or "com.miui.powerkeeper" or "android" or "com.android.systemui" || package.EndsWith(".permissioncontroller", StringComparison.Ordinal)
        || package.EndsWith(".documentsui", StringComparison.Ordinal) || package.EndsWith(".packageinstaller", StringComparison.Ordinal);

    /// <summary>What to tap on the phone's permission question or page, by the phone's own names.</summary>
    public static PhoneTarget? Hidden(Context context, SetupStep step, bool question)
    {
        (string? key, string english) = step switch
        {
            SetupStep.Microphone => ("grant_dialog_button_allow_foreground", "While using the app"),
            SetupStep.Alerts => ("grant_dialog_button_allow", "Allow"),
            _ => (null, ""),
        };
        if (key == null) return null;
        const string resources = "com.android.permissioncontroller";
        string button = PhoneFacts.Name(context, "com.google.android.permissioncontroller", key, PhoneFacts.Name(context, resources, key, english), resources);
        if (question) return new PhoneTarget(null, Words.Get("Tap “{0}”", button), Down: true);
        if (step != SetupStep.Microphone) return null;
        var packages = context.PackageManager!;
        string microphone = packages.GetPermissionGroupInfo(Android.Manifest.Permission_group.Microphone, 0)!.LoadLabel(packages);
        return new PhoneTarget(null, Words.Get("Tap “{0}”", microphone) + "\n" + Words.Get("then “{0}”", button));
    }

    public static PhoneTarget? Find(Context context, AccessibilityNodeInfo root, SetupStep step)
    {
        foreach (var stop in Stops(context, step))
        {
            var found = (stop.Id != null ? root.FindAccessibilityNodeInfosByViewId(stop.Id) : root.FindAccessibilityNodeInfosByText(stop.Name!))
                ?.FirstOrDefault(n => n.VisibleToUser && (stop.Id != null || Says(n, stop.Name!)));
#pragma warning disable CA1422 // Its replacement needs Android 16.
            if (found == null || stop.UnlessTicked && found.Checked) continue;
#pragma warning restore CA1422
            // Xiaomi keeps its own record beside Android's. A tap on a switch that is already on would turn it off, and Xiaomi then removes the bubble too.
            if (step == SetupStep.Autostart && stop.Name == App && SwitchOn(Line(found), 4)) return new PhoneTarget(null, AlreadyOn: true);
            return new PhoneTarget(Row(found));
        }
        // The list of apps is long, and this app is somewhere in it. The app scrolls there by itself; it never taps.
        if (step != SetupStep.Autostart || root.PackageName != Security || Scroller(root, 8) is not { } list) return null;
        var names = root.FindAccessibilityNodeInfosByViewId(Security + ":id/title")?.Where(n => n.VisibleToUser && n.Text != null).Select(n => n.Text!).ToList() ?? [];
        bool passed = names.Count > 0 && names.All(n => string.Compare(n, App, StringComparison.OrdinalIgnoreCase) > 0);
        list.PerformAction(passed ? Android.Views.Accessibility.Action.ScrollBackward : Android.Views.Accessibility.Action.ScrollForward);
        return new PhoneTarget(null);
    }

    private static IEnumerable<Stop> Stops(Context context, SetupStep step)
    {
        string Word(string key, string english) => PhoneFacts.Name(context, Security, key, english);
        return step switch
        {
            SetupStep.Microphone => [new(Permission + "permission_allow_foreground_only_button"), new(Permission + "allow_foreground_only_radio_button"),
                new(Name: "Microphone"), new(Name: "מיקרופון"), new(Name: Word("app_manager_globel_perm_title", "App permissions")), new(Name: "Permissions")],
            SetupStep.Alerts => [new(Permission + "permission_allow_button"), new(Name: PhoneFacts.Name(context, "com.android.settings", "notification_content_block_title", "Show notifications"))],
            // Xiaomi can show "No restrictions" as ticked while Android does not have it. Choosing another one first helps.
            SetupStep.Battery => [new(Name: Word("app_powerkeeper_no_restrict", "No restrictions"), UnlessTicked: true), new(Name: Word("app_powerkeeper_miui_auto", "Battery saver (recommended)")), new(Button1)],
            SetupStep.Autostart => [new(Button1), new(Name: App)],
            SetupStep.VoiceNoteFolder => [new(Button1)],
            _ => [],
        };
    }

    private static bool Says(AccessibilityNodeInfo node, string name) =>
        string.Equals(node.Text?.Trim(), name, StringComparison.OrdinalIgnoreCase) || node.Text == null && string.Equals(node.ContentDescription?.Trim(), name, StringComparison.OrdinalIgnoreCase);

    /// <summary>The whole line that can be tapped, not only its words.</summary>
    private static Rect Row(AccessibilityNodeInfo node)
    {
        var row = Line(node);
        var place = new Rect();
        (row.Clickable ? row : node).GetBoundsInScreen(place);
        return place;
    }

    private static AccessibilityNodeInfo Line(AccessibilityNodeInfo node)
    {
        var row = node;
        for (int i = 0; i < 4 && row is { Clickable: false } && row.Parent is { } parent; i++) row = parent;
        return row;
    }

    private static bool SwitchOn(AccessibilityNodeInfo node, int depth)
    {
#pragma warning disable CA1422 // Its replacement needs Android 16.
        if (node.Checkable && node.Checked) return true;
#pragma warning restore CA1422
        for (int i = 0; depth > 0 && i < node.ChildCount; i++)
            if (node.GetChild(i) is { } child && SwitchOn(child, depth - 1)) return true;
        return false;
    }

    private static AccessibilityNodeInfo? Scroller(AccessibilityNodeInfo node, int depth)
    {
        if (node.Scrollable) return node;
        for (int i = 0; depth > 0 && i < node.ChildCount; i++)
            if (node.GetChild(i) is { } child && Scroller(child, depth - 1) is { } found) return found;
        return null;
    }
}
