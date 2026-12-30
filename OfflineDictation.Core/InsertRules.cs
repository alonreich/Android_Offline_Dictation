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
        if (string.IsNullOrWhiteSpace(text)) return InsertDecision.NothingToInsert;
        if (now is not { } field) return InsertDecision.NoField;
        if (field.IsPassword) return InsertDecision.RefusePassword;
        return atStart is { } start && start.Package == field.Package && start.FieldId == field.FieldId && start.Node == field.Node
            ? InsertDecision.Insert
            : InsertDecision.AskFieldChanged;
    }

    /// <summary>How much more than the text itself is read on each side of the cursor.</summary>
    public const int Margin = 100;

    public static string Prepare(string textBeforeCursor, string draft, string textAfterCursor = "")
    {
        string text = TextDirection.ForInsert(draft);
        if (text.Length == 0) return text;
        bool before = textBeforeCursor.Length > 0 && !char.IsWhiteSpace(textBeforeCursor[^1]) && !"\n.,;:?!".Contains(text[0]);
        bool after = textAfterCursor.Length > 0 && !char.IsWhiteSpace(text[^1]) && !char.IsWhiteSpace(textAfterCursor[0]) && !".,;:?!)]}\"'״׳”".Contains(textAfterCursor[0]);
        return (before ? " " : "") + text + (after ? " " : "");
    }

    /// <summary>
    /// After an insert that could not be confirmed: what is still missing from the field. Empty when all of it arrived after all,
    /// the full text when none of it did. AlreadyThere is how often the field had the same text before that insert.
    /// </summary>
    public static string Missing(string? textAroundCursor, string unconfirmed, string draft, int alreadyThere = 0)
    {
        string sent = TextDirection.ForInsert(unconfirmed), all = TextDirection.ForInsert(draft);
        return sent.Length > 0 && Times(textAroundCursor, sent) > alreadyThere && all.StartsWith(sent, StringComparison.Ordinal) ? all[sent.Length..] : draft;
    }

    public static bool Arrived(string? textBeforeCursor, string inserted) =>
        textBeforeCursor != null && textBeforeCursor.EndsWith(inserted, StringComparison.Ordinal);

    /// <summary>
    /// True when the field has the inserted text once more than before. The keyboard may move the cursor behind the next word,
    /// so the text can be on either side of it. Was must be read wider than now, or an old copy could count as a new one.
    /// </summary>
    public static bool Arrived(Around? was, Around? now, string inserted) =>
        now != null && (Times(now.All, inserted) > Times(was?.All, inserted) || Arrived(now.Before, inserted) && !Arrived(was?.Before, inserted));

    public static int Times(string? text, string part)
    {
        int count = 0;
        if (part.Length > 0 && text != null)
            for (int at = 0; (at = text.IndexOf(part, at, StringComparison.Ordinal)) >= 0; at++) count++;
        return count;
    }
}
