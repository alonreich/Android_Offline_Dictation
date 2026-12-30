namespace OfflineDictation.Core;

/// <summary>One tap on Insert. Stop ends when the box closes: from then on nothing may be written. RaisedStart: the first capital is there only because the text starts there.</summary>
public sealed record InsertRequest(string Text, bool AllowOtherField, InsertTries Tries, CancellationToken Stop, bool RaisedStart = false);

/// <summary>
/// What one box wrote without proof that it arrived, for every field it tried. Only the same field may later say "it is already there":
/// the same words in another field are not this text, and taking them for it would lose the draft.
/// </summary>
public sealed class InsertTries
{
    private readonly List<(TargetField Field, string Text, int Before)> _tries = [];

    /// <summary>What still has to be written. Longer tries come first, so a part that arrived earlier is not written again.</summary>
    public string Left(TargetField field, string? textAroundCursor, string draft)
    {
        foreach (var (_, text, before) in In(field).OrderByDescending(t => t.Text.Length))
            if (InsertRules.Missing(textAroundCursor, text, draft, before) is var left && left != draft) return left;
        return draft;
    }

    /// <summary>How much text around the cursor Left needs. 0 when there is nothing to look for.</summary>
    public int LookFor(TargetField field) => In(field).Select(t => t.Text.Length + 2 * InsertRules.Margin).DefaultIfEmpty(0).Max();

    public void Add(TargetField field, string draft, string? textAroundCursor)
    {
        _tries.RemoveAll(t => t.Text == draft && Same(t.Field, field));
        _tries.Add((field, draft, InsertRules.Copies(textAroundCursor, draft)));
    }

    private IEnumerable<(TargetField Field, string Text, int Before)> In(TargetField field) => _tries.Where(t => Same(t.Field, field));

    // A field without a number could be any field with that id, so it never counts as the same one.
    private static bool Same(TargetField a, TargetField b) => a.Node != 0 && (a.Package, a.FieldId, a.Node) == (b.Package, b.FieldId, b.Node);
}

/// <summary>Writes the text in a field and looks whether it arrived. It may be asked to stop until the moment it writes.</summary>
public static class InsertWriter
{
    private const int Looks = 12;

    public static async Task<InsertResult> Write(InsertRequest request, TargetField field, Func<int, Around?> read, Action<string> commit, Func<bool> mayWrite, Func<Task> wait)
    {
        string draft = request.Text, left = draft;
        if (request.Tries.LookFor(field) is > 0 and var length)
        {
            left = request.Tries.Left(field, read(length)?.All, draft);
            if (left.Length == 0) return InsertResult.Arrived;
        }
        // Wider than the look afterwards, so an old copy of the same text never counts as this one.
        var was = read(2 * draft.Length + 4 * InsertRules.Margin);
        string text = InsertRules.Prepare(was?.Before ?? "", left, was?.After ?? "", continues: left != draft, request.RaisedStart);
        // Reading asks the other app and can take a while: the box may be closed or the phone locked by now.
        if (request.Stop.IsCancellationRequested || !mayWrite()) return InsertResult.NoField;
        request.Tries.Add(field, draft, was?.All);
        commit(text);
        for (int i = 0; i < Looks; i++)
        {
            await wait().ConfigureAwait(false);
            if (InsertRules.Arrived(was, read(text.Length + InsertRules.Margin), text)) return InsertResult.Arrived;
        }
        return InsertResult.NotConfirmed;
    }
}
