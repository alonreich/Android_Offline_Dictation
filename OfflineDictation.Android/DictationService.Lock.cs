using Action = System.Action;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Util;
using Android.Views;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

/// <summary>
/// A locked phone shows nothing of this app, hears nothing and runs no model. Unlocking brings the same box back,
/// with the microphone still off until the user taps Resume.
/// </summary>
public sealed partial class DictationService
{
    private bool _locked;
    private KeyguardManager? _keyguard;
    private PowerManager? _power;
    private ScreenReceiver? _screen;

    private void StartLockWatch()
    {
        _keyguard = (KeyguardManager)GetSystemService(KeyguardService)!;
        _power = (PowerManager)GetSystemService(PowerService)!;
        _screen = new ScreenReceiver(Lock, Unlock);
        var filter = new IntentFilter(Intent.ActionScreenOff);
        filter.AddAction(Intent.ActionScreenOn);
        filter.AddAction(Intent.ActionUserPresent);
        RegisterReceiver(_screen, filter, ReceiverFlags.NotExported);
        if (Shut) Lock();
    }

    private bool Shut => _keyguard!.IsKeyguardLocked || !_power!.IsInteractive;

    /// <summary>True when nothing may be shown. Asks the phone each time, so a missed message cannot leave it open.</summary>
    private bool CheckLock()
    {
        if (Shut) Lock();
        else Unlock();
        return _locked;
    }

    private void Lock()
    {
        if (_locked) return;
        _locked = true;
        if (_box != null) _box.Visibility = ViewStates.Gone;
        if (_card != null) _card.Visibility = ViewStates.Gone;
        Remove(ref _bubble);
        ShowMarks([]);
        _days.Forget();
        _lastNote = null;
        _cleared.Forget();
        _missed.Forget();
        ForgetSearch();
        Waiting.Lock();
        StopHelp();
        Remove(ref _message);
        Watch(Watching.Nothing);
        _dictation?.Lock();
        _note?.Lock();
        _models!.Locked = true;
        Log.Info(Tag, $"locked, box kept={_box != null}");
    }

    private void Unlock()
    {
        if (!_locked || Shut) return;
        _locked = false;
        _models!.Locked = false;
        if (_card != null) _card.Visibility = ViewStates.Visible;
        else ShowBox();
        _note?.Unlock();
        Log.Info(Tag, $"unlocked, box back={_box != null}");
        _handler?.Post(UpdateBubble);
        if (Waiting.TakeLost()) Say(Words.Get("The phone was locked. Share the recording again"));
    }

    private sealed class ScreenReceiver(Action off, Action on) : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (intent?.Action == Intent.ActionScreenOff) off();
            else on();
        }
    }
}
