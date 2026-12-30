namespace OfflineDictation.Core;

/// <summary>The window that has the phone's attention. IsApp is false for the phone's own panels, such as the notifications.</summary>
public sealed record FrontWindow(int Id, bool IsApp, string? Package);

/// <summary>
/// Knows the chat a voice note belongs to, by its window. Another chat, the chat list, another app and the notifications all have another window.
/// Then the note must go away, because it would float over something it has nothing to do with.
/// </summary>
public sealed class NoteHome(string ownPackage)
{
    /// <summary>Turning the phone can give the same chat a new window. For this long the app's next window is taken for the same chat.</summary>
    public const int TurnMs = 3000;

    private (int Id, string? Package)? _home;
    private long _turnedMs = -TurnMs;

    /// <summary>A note was tapped in this window.</summary>
    public void Start(int window, string package) => _home = (window, package);

    /// <summary>A shared recording: its home is the first app that shows once our own share screen is gone.</summary>
    public void StartAnywhere() => _home = null;

    public void Turned(long nowMs) => _turnedMs = nowMs;

    /// <summary>True when the user went somewhere else. Null means that nothing has the attention, as for a moment between two windows: wait.</summary>
    public bool Left(FrontWindow? now, long nowMs)
    {
        if (now == null) return false;
        if (_home is not { } home)
        {
            if (!now.IsApp) return true;
            if (now.Package != null && now.Package != ownPackage) _home = (now.Id, now.Package);
            return false;
        }
        if (now.Id == home.Id) return false;
        if (!now.IsApp || now.Package != home.Package || nowMs - _turnedMs >= TurnMs) return true;
        _home = (now.Id, now.Package);
        return false;
    }
}
