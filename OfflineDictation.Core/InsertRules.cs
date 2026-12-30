namespace OfflineDictation.Core;

/// <summary>Node tells two fields with the same id apart, such as the message fields of two chats. 0 means the phone could not tell.</summary>
public readonly record struct TargetField(string Package, int FieldId, int InputType, int Node = 0)
{
    private const int ClassMask = 0x0F, VariationMask = 0xFF0;

    /// <summary>Something can be typed in it. Type 0 is a part of a screen that only listens to keys.</summary>
    public bool IsText => (InputType & ClassMask) != 0;

    public bool IsPassword => (InputType & ClassMask, InputType & VariationMask) is (1, 0x80) or (1, 0x90) or (1, 0xE0) or (2, 0x10);
}

/// <summary>The text on both sides of the cursor.</summary>
public sealed record Around(string Before, string After)
{
    public string All => Before + After;
}

public enum InsertDecision { Insert, AskFieldChanged, RefusePassword, NoField, NothingToInsert }

public static class InsertRules
{
    /// <summary>
    /// Whether the bubble shows. With a real keyboard the phone may hide its own one, so then a text field is enough.
    /// A box that was put aside can always be brought back, also where there is no keyboard.
    /// </summary>
    public static bool ShowsBubble(bool screenKeyboard, bool realKeyboard, TargetField? field, bool boxOpen, bool putAside) =>
        (putAside || !boxOpen && (screenKeyboard || realKeyboard && field is { IsText: true })) && field is not { IsPassword: true };

    public static InsertDecision Decide(TargetField? atStart, TargetField? now, string text)
    {
        // A line break alone was spoken on purpose.
        if (text.Length == 0) return InsertDecision.NothingToInsert;
        if (now is not { } field) return InsertDecision.NoField;
        if (field.IsPassword) return InsertDecision.RefusePassword;
        return atStart is { } start && start.Package == field.Package && start.FieldId == field.FieldId && start.Node == field.Node
            ? InsertDecision.Insert
            : InsertDecision.AskFieldChanged;
    }

    /// <summary>How much more than the text itself is read on each side of the cursor.</summary>
    public const int Margin = 100;

    /// <param name="continues">The draft is the rest of a text whose start is already in the field.</param>
    /// <param name="raisedStart">The draft starts with a capital that belongs only to the start of a sentence.</param>
    public static string Prepare(string textBeforeCursor, string draft, string textAfterCursor = "", bool continues = false, bool raisedStart = false)
    {
        if (draft.Length == 0) return draft;
        // The user does not see the direction marks, so they must not decide about a space.
        string left = TextDirection.WithoutMarks(textBeforeCursor), right = TextDirection.WithoutMarks(textAfterCursor);
        if (raisedStart && !continues && char.IsAsciiLetterUpper(draft[0]) && InSentence(left)) draft = char.ToLowerInvariant(draft[0]) + draft[1..];
        bool before = !continues && left.Length > 0 && !char.IsWhiteSpace(left[^1]) && !Opens(left) && !"\n.,;:?!".Contains(draft[0]);
        bool after = right.Length > 0 && !char.IsWhiteSpace(draft[^1]) && !char.IsWhiteSpace(right[0]) && !".,;:?!)]}\"'״׳”".Contains(right[0]);
        return (before ? " " : "") + TextDirection.ForInsert(draft, continues) + (after ? " " : "");
    }

    /// <summary>The text stops in the middle of a sentence. An opening quote or bracket at its end belongs to the next word.</summary>
    private static bool InSentence(string text)
    {
        int end = text.Length;
        while (end > 0 && text[end - 1] != '\n' && (char.IsWhiteSpace(text[end - 1]) || "([{“„«\"'”’)]}»".Contains(text[end - 1]))) end--;
        return end > 0 && !"\n\r.?!…".Contains(text[end - 1]);
    }

    /// <summary>The next word belongs directly behind an opening bracket, or a dash that joins it to a letter, as in "ב-".</summary>
    private static bool Opens(string text) => "([{“„«".Contains(text[^1]) || text[^1] is '-' or '־' && text.Length > 1 && char.IsLetter(text[^2]);

    /// <summary>
    /// After an insert that could not be confirmed: what is still missing from the field. Empty when all of it arrived after all,
    /// the full text when none of it did. AlreadyThere is how often the field had the same text before that insert.
    /// </summary>
    public static string Missing(string? textAroundCursor, string unconfirmed, string draft, int alreadyThere = 0)
    {
        // Compared without direction marks: one more Hebrew word can add a mark in front of words that were already sent.
        return unconfirmed.Length > 0 && Copies(textAroundCursor, unconfirmed) > alreadyThere && draft.StartsWith(unconfirmed, StringComparison.Ordinal) ? draft[unconfirmed.Length..] : draft;
    }

    /// <summary>
    /// How often the text is in the field, whatever marks, spaces and capitals either of them has: a web or one-line field may drop a line break,
    /// double it, or make a space of it. Line breaks alone are counted as they are.
    /// </summary>
    public static int Copies(string? text, string part) =>
        Letters(part) is { Length: > 0 } letters ? Times(text == null ? null : Letters(text), letters) : Times(text == null ? null : TextDirection.WithoutMarks(text), TextDirection.WithoutMarks(part));

    private static string Letters(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c) && !TextDirection.IsMark(c)).Select(char.ToLowerInvariant));

    /// <summary>For text without letters: every line break and space is the same.</summary>
    private static string Spaces(string text) => string.Concat(TextDirection.WithoutMarks(text).Select(c => char.IsWhiteSpace(c) ? ' ' : c));

    public static bool Arrived(string? textBeforeCursor, string inserted) =>
        textBeforeCursor != null && textBeforeCursor.EndsWith(inserted, StringComparison.Ordinal);

    /// <summary>
    /// True when the field has the inserted text once more than before. The keyboard may move the cursor behind the next word,
    /// so the text can be on either side of it. Was must be read wider than now, or an old copy could count as a new one.
    /// </summary>
    public static bool Arrived(Around? was, Around? now, string inserted) =>
        now != null && (Letters(inserted) is { Length: > 0 } letters
            ? Copies(now.All, inserted) > Copies(was?.All, inserted) || Arrived(Letters(now.Before), letters) && !Arrived(was == null ? null : Letters(was.Before), letters)
            : was != null && Follows(Spaces(was.Before), Spaces(now.Before), Spaces(inserted)));

    /// <summary>A line break is in many places of a long text, so it must stand right behind what was before the cursor.</summary>
    private static bool Follows(string was, string now, string inserted)
    {
        string tail = was[^Math.Min(was.Length, Margin)..];
        return now.EndsWith(tail + inserted, StringComparison.Ordinal) && (was.Length < now.Length || !was.EndsWith(tail + inserted, StringComparison.Ordinal));
    }

    public static int Times(string? text, string part)
    {
        int count = 0;
        if (part.Length > 0 && text != null)
            for (int at = 0; (at = text.IndexOf(part, at, StringComparison.Ordinal)) >= 0; at++) count++;
        return count;
    }
}
