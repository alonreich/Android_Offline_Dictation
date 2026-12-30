namespace OfflineDictation.Core;

/// <summary>The draft on the disk. The last good copy stays until the new one is complete.</summary>
public static class KeptText
{
    /// <summary>Throws when it could not be saved; the older text is then still there.</summary>
    public static void Save(string path, string text)
    {
        if (text.Length == 0)
        {
            File.Delete(path);
            // What a kill in the middle of a save left behind.
            File.Delete(path + ".tmp");
            return;
        }
        string next = path + ".tmp";
        using (var file = File.Create(next))
        {
            file.Write(System.Text.Encoding.UTF8.GetBytes(text));
            file.Flush(flushToDisk: true);
        }
        File.Move(next, path, overwrite: true);
    }
}

/// <summary>The text of a box that was cleared and then closed, so that Undo in the next box can bring it back. In memory only, for ten minutes.</summary>
public sealed class ClearedText
{
    public const long LongestMs = 10 * 60_000;
    private string _text = "";
    private long _sinceMs;
    private DictationViewModel? _open, _late;

    /// <summary>Keeps what this box leaves behind. Words that come after it closed go to the box that is open by then; a box that closes later ends the wait for them.</summary>
    public void Follow(DictationViewModel box, Func<long> nowMs)
    {
        _open = box;
        box.Closed += () =>
        {
            DropLate();
            (_open, _late) = (null, box);
            Keep(box.Cleared, nowMs());
        };
        box.LateWords += words =>
        {
            if (_late != box) return;
            _late = null;
            if (_open != null) _open.AddOlder(words);
            else Keep(_text.Length > 0 ? _text + " " + words : words, nowMs());
        };
    }

    /// <summary>Empty text forgets it. The same text again does not start the ten minutes again.</summary>
    public void Keep(string text, long nowMs)
    {
        if (text.Length == 0 || text != _text) _sinceMs = nowMs;
        _text = text;
    }

    public string Read(long nowMs)
    {
        if (nowMs - _sinceMs > LongestMs) _text = "";
        return _text;
    }

    /// <summary>Also ends the wait for late words, for a lock or the end of the service.</summary>
    public void Forget()
    {
        _text = "";
        DropLate();
    }

    private void DropLate()
    {
        _late?.Dispose();
        _late = null;
    }
}
