namespace OfflineDictation.Core;

/// <summary>
/// A shared recording that cannot open yet, because the dictation box is open or the bubble is still off. The newest one wins.
/// Opening a file takes a moment, so each share has a number: one that arrives after a newer share or after a lock is dropped.
/// Used on the screen thread only.
/// </summary>
public sealed class SharedRecordings<T>(Action<T> drop) where T : class
{
    public const long LongestWaitMs = 10 * 60_000;

    private T? _waiting;
    private long _sinceMs;
    private int _number;
    private bool _opening, _lost, _expired;

    public bool Waits => _waiting != null;

    /// <summary>A share began. Give the number back with the opened file.</summary>
    public int Begin()
    {
        _opening = true;
        return ++_number;
    }

    /// <summary>The file is open and waits for Take. False when it came too late and was dropped.</summary>
    public bool Arrived(int number, T recording, long nowMs)
    {
        if (number != _number)
        {
            drop(recording);
            return false;
        }
        _opening = false;
        DropWaiting();
        (_waiting, _sinceMs) = (recording, nowMs);
        return true;
    }

    /// <summary>The file could not be opened. An older one goes on waiting.</summary>
    public void Failed(int number)
    {
        if (number == _number) _opening = false;
    }

    /// <summary>The user went back while the file was still opening. An older one goes on waiting.</summary>
    public void Cancel(int number)
    {
        if (number != _number) return;
        _opening = false;
        _number++;
    }

    public T? Take(long nowMs)
    {
        if (_waiting != null && nowMs - _sinceMs > LongestWaitMs)
        {
            _expired = true;
            DropWaiting();
        }
        var taken = _waiting;
        _waiting = null;
        return taken;
    }

    /// <summary>Nothing of the user's is held while the phone is locked.</summary>
    public void Lock()
    {
        _lost |= _opening || _waiting != null;
        _opening = false;
        _number++;
        DropWaiting();
    }

    /// <summary>True once when a lock dropped a recording, so the user can be told.</summary>
    public bool TakeLost()
    {
        bool lost = _lost;
        _lost = false;
        return lost;
    }

    /// <summary>True once when a recording waited too long and was dropped, so the user can be told.</summary>
    public bool TakeExpired()
    {
        bool expired = _expired;
        _expired = false;
        return expired;
    }

    private void DropWaiting()
    {
        if (_waiting is not { } old) return;
        _waiting = null;
        drop(old);
    }
}
