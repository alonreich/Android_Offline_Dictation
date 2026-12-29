namespace OfflineDictation.Core;

public readonly record struct TargetField(string Package, int FieldId, int InputType)
{
    private const int ClassMask = 0x0F, VariationMask = 0xFF0;

    public bool IsPassword => (InputType & ClassMask, InputType & VariationMask) is (1, 0x80) or (1, 0x90) or (1, 0xE0) or (2, 0x10);
}

public enum InsertDecision { Insert, AskFieldChanged, RefusePassword, NoField, NothingToInsert }

public static class InsertRules
{
    public static InsertDecision Decide(TargetField? atStart, TargetField? now, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return InsertDecision.NothingToInsert;
        if (now is not { } field) return InsertDecision.NoField;
        if (field.IsPassword) return InsertDecision.RefusePassword;
        return atStart is { } start && start.Package == field.Package && start.FieldId == field.FieldId
            ? InsertDecision.Insert
            : InsertDecision.AskFieldChanged;
    }

    public static string Prepare(string textBeforeCursor, string draft)
    {
        string text = TextDirection.ForInsert(draft);
        bool needsSpace = textBeforeCursor.Length > 0 && !char.IsWhiteSpace(textBeforeCursor[^1])
            && text.Length > 0 && !"\n.,;:?!".Contains(text[0]);
        return needsSpace ? " " + text : text;
    }

    /// <summary>
    /// After an insert that could not be confirmed: what is still missing from the field. Empty when all of it arrived after all,
    /// the full text when none of it did.
    /// </summary>
    public static string Missing(string? textBeforeCursor, string unconfirmed, string draft)
    {
        string sent = TextDirection.ForInsert(unconfirmed), all = TextDirection.ForInsert(draft);
        return sent.Length > 0 && Arrived(textBeforeCursor, sent) && all.StartsWith(sent, StringComparison.Ordinal) ? all[sent.Length..] : draft;
    }

    public static bool Arrived(string? textBeforeCursor, string inserted) =>
        textBeforeCursor != null && textBeforeCursor.EndsWith(inserted, StringComparison.Ordinal);
}
