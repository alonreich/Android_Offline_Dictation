using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Provider;
using Android.Views.Accessibility;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

/// <summary>
/// Finds the voice notes visible in WhatsApp and the matching files in the folder the user allowed.
/// It only reads the screen and files; it never taps, plays or changes anything in WhatsApp.
/// </summary>
internal static class WhatsAppNotes
{
    public const string Package = "com.whatsapp";
    private const string Ids = Package + ":id/";
    private const int LargestRow = 60;

    public sealed record SavedNote(Android.Net.Uri Uri, DateTime At, DateOnly? NameDay = null) : IRecording;

    public static Android.Net.Uri? Folder(Context context) => context.ContentResolver!.PersistedUriPermissions
        .FirstOrDefault(p => p.IsReadPermission && p.Uri?.Authority == "com.android.externalstorage.documents")?.Uri;

    /// <summary>The icons show even before the folder is allowed: the first tap asks for it. A switch in the setup screen hides them, with or without the folder.</summary>
    public static bool IconsOn(Context context) => !Settings(context).GetBoolean("iconsOff", false);

    public static void SetIcons(Context context, bool on) => Settings(context).Edit()!.PutBoolean("iconsOff", !on)!.Apply();

    private static ISharedPreferences Settings(Context context) => context.GetSharedPreferences("settings", FileCreationMode.Private)!;

    /// <summary>Where the visible voice notes are. One or two quick questions, because WhatsApp's own screen thread answers them.</summary>
    public static List<Rect> Places(AccessibilityNodeInfo root) => [.. Bars(root).Select(Place).OrderBy(r => r.Top)];

    /// <summary>The date label that applies to this height: the closest one above it. Null when none is on the screen.</summary>
    public static DateOnly? Day(AccessibilityNodeInfo root, Rect place)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        DateOnly? day = null;
        int closest = int.MinValue;
        foreach (string id in new[] { "conversation_row_date_divider", "date_divider_header" })
            foreach (var label in root.FindAccessibilityNodeInfosByViewId(Ids + id) ?? [])
            {
                int bottom = Place(label).Bottom;
                if (!label.VisibleToUser || bottom > place.CenterY() || bottom <= closest || Label(label, today, 3) is not { } read) continue;
                (day, closest) = (read, bottom);
            }
        return day;
    }

    private static DateOnly? Label(AccessibilityNodeInfo node, DateOnly today, int depth)
    {
        if ((ChatDay.Read(node.Text, today) ?? ChatDay.Read(node.ContentDescription, today)) is { } day) return day;
        for (int i = 0; depth > 0 && i < Math.Min(node.ChildCount, 4); i++)
            if (node.GetChild(i) is { } child && Label(child, today, depth - 1) is { } inside) return inside;
        return null;
    }

    /// <summary>Reads the time and length shown on the voice note at this place.</summary>
    public static ShownNote? Read(AccessibilityNodeInfo root, Rect place, out string report)
    {
        report = "gone";
        var bar = Bars(root).FirstOrDefault(b => Math.Abs(Place(b).CenterY() - place.CenterY()) <= place.Height());
        if (bar == null) return null;
        string id = bar.ViewIdResourceName!;
        TimeOnly? time = null;
        var lengths = new List<int>();
        for (var row = bar.Parent; row != null && time == null; row = row.Parent)
        {
            if (row.FindAccessibilityNodeInfosByViewId(id)?.Count > 1) break;
            time = row.FindAccessibilityNodeInfosByViewId(Ids + "date")?.Select(d => VoiceNoteFinder.ReadTime(d.Text)).FirstOrDefault(t => t != null);
            if (time == null) continue;
            int left = LargestRow;
            Lengths(row, lengths, ref left);
        }
        var range = bar.GetRangeInfo();
        var note = time is { } sent ? VoiceNoteFinder.Shown(sent, [.. lengths.Distinct()], range?.Current, range?.Max) : null;
        report = $"time={time != null} lengths={lengths.Count} exact={note?.Exact != null}";
        return note;
    }

    private static IEnumerable<AccessibilityNodeInfo> Bars(AccessibilityNodeInfo root)
    {
        var bars = root.FindAccessibilityNodeInfosByViewId(Ids + "audio_seekbar");
        if (bars is not { Count: > 0 }) bars = root.FindAccessibilityNodeInfosByViewId(Ids + "control_btn");
        return bars?.Where(b => b.VisibleToUser) ?? [];
    }

    private static Rect Place(AccessibilityNodeInfo node)
    {
        var place = new Rect();
        node.GetBoundsInScreen(place);
        return place;
    }

    private static void Lengths(AccessibilityNodeInfo node, List<int> lengths, ref int left)
    {
        if (left-- <= 0) return;
        if (node.ViewIdResourceName != Ids + "date")
            foreach (string? text in new[] { node.Text, node.ContentDescription, node.StateDescription })
                if (text is { Length: < 80 } && VoiceNoteFinder.ReadLength(text) is { } length) lengths.Add(length);
        for (int i = 0; i < node.ChildCount; i++)
            if (node.GetChild(i) is { } child) Lengths(child, lengths, ref left);
    }

    // A folder is listed again only when something was added to it. Memory only: names and times, gone when the app stops.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Changed, List<SavedNote> Files)> Listed = new();

    /// <summary>All recordings that fit, newest first, and whether the only one is beyond doubt. With a known day it skips folders that were last changed before it.
    /// Everywhere looks through all of them. Folder names are no guide: WhatsApp calls the last week of December "week 01" of the old year.</summary>
    public static (List<SavedNote> Files, bool Sure) FindFiles(Context context, Android.Net.Uri folder, ShownNote note, bool everywhere, out string report)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var resolver = context.ContentResolver!;
        string top = DocumentsContract.GetTreeDocumentId(folder)!;
        var weeks = Children(resolver, folder, top).Where(c => c.IsFolder).OrderByDescending(c => c.At).ToList();
        everywhere |= note.Day == null;
        if (!everywhere && note.Day is { } day) weeks = [.. weeks.TakeWhile(w => w.At >= day.ToDateTime(TimeOnly.MinValue))];
        int unreadable = 0;
        var length = VoiceNoteFinder.SkipUnreadable<SavedNote>(f => Seconds(resolver, f.Uri), () => Interlocked.Increment(ref unreadable));
        // The phone's file service answers slowly but can answer several questions at once.
        var parts = new List<Candidate<SavedNote>>[weeks.Count];
        Parallel.For(0, weeks.Count, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i => parts[i] = VoiceNoteFinder.Find(note, Week(weeks[i]), length, everywhere));
        List<Candidate<SavedNote>> found = [.. parts.SelectMany(p => p)];
        var picked = VoiceNoteFinder.Pick(note, found, everywhere && note.Day != null);
        report = $"{picked.Files.Count} sure={picked.Sure} on time={found.Count(f => f.OnTime)} late={found.Count(f => !f.OnTime)} unreadable={unreadable} in {clock.ElapsedMilliseconds} ms, weeks={weeks.Count} remembered={Listed.Count}";
        return picked;

        List<SavedNote> Week(Child week)
        {
            if (Listed.TryGetValue(week.Id, out var known) && known.Changed == week.At) return known.Files;
            var files = Children(resolver, folder, week.Id).Where(c => !c.IsFolder && c.Name.EndsWith(".opus", StringComparison.OrdinalIgnoreCase))
                .Select(c => new SavedNote(DocumentsContract.BuildDocumentUriUsingTree(folder, c.Id)!, c.At, VoiceNoteFinder.NameDay(c.Name))).ToList();
            Listed[week.Id] = (week.At, files);
            return files;
        }
    }

    private sealed record Child(string Id, string Name, bool IsFolder, DateTime At);

    private static List<Child> Children(ContentResolver resolver, Android.Net.Uri folder, string parent)
    {
        var result = new List<Child>();
        using var rows = resolver.Query(DocumentsContract.BuildChildDocumentsUriUsingTree(folder, parent)!,
            [DocumentsContract.Document.ColumnDocumentId, DocumentsContract.Document.ColumnDisplayName, DocumentsContract.Document.ColumnMimeType, DocumentsContract.Document.ColumnLastModified],
            null, null, null);
        while (rows?.MoveToNext() == true)
            result.Add(new Child(rows.GetString(0)!, rows.GetString(1) ?? "", rows.GetString(2) == DocumentsContract.Document.MimeTypeDir,
                DateTimeOffset.FromUnixTimeMilliseconds(rows.GetLong(3)).LocalDateTime));
        return result;
    }

    private static double? Seconds(ContentResolver resolver, Android.Net.Uri uri)
    {
        using var file = resolver.OpenFileDescriptor(uri, "r");
        if (file == null) return null;
        using var stream = new Java.IO.FileInputStream(file.FileDescriptor);
        var channel = stream.Channel!;
        byte[] Part(long at)
        {
            var buffer = Java.Nio.ByteBuffer.Allocate((int)Math.Min(65536, channel.Size() - at))!;
            while (buffer.HasRemaining && channel.Read(buffer, at + buffer.Position()) > 0) { }
            buffer.Flip();
            var bytes = new byte[buffer.Remaining()];
            buffer.Get(bytes);
            return bytes;
        }
        return AudioTools.OpusSeconds(Part(0), Part(Math.Max(0, channel.Size() - 65536)));
    }
}
