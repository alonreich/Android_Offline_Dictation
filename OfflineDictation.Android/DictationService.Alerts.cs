using Android.Content;
using Android.Util;
using Android.Views;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

/// <summary>
/// Tells the user when a phone setting would break the app, and leads them through the phone's own pages: an arrow follows the next thing to tap,
/// page by page, and our screen or the chat comes back by itself the moment the setting is right.
/// The settings are read only when the bubble appears and during a fix.
/// </summary>
public sealed partial class DictationService
{
    private const string LastAlertKey = "lastAlert";
    private const int LookMs = 250, MaxLooks = 720, AwayLooks = 6;

    private SetupProblem? _problem;
    private SetupFacts? _facts;
    private PointerView? _pointer;
    private string? _pointed;
    private int _problemRun, _fixRun;
    private bool _boxAside, _question;

    /// <summary>True while the arrow leads the user through the phone's pages.</summary>
    internal bool Helping { get; private set; }

    private void CheckProblem()
    {
        int run = ++_problemRun;
        _problem = null;
        _ = Task.Run(() =>
        {
            var facts = PhoneFacts.Read(this);
            var problem = SetupViewModel.Describe(facts).Problem;
            var kept = _kept ?? ReadKept();
            _handler?.Post(() =>
            {
                _kept ??= kept;
                if (run == _problemRun) (_problem, _facts) = (problem, facts);
            });
        });
    }

    /// <summary>True when an alert was shown instead of the dictation box.</summary>
    private bool AlertFirst()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (_problem is not { } problem || !SetupViewModel.ShouldAlert(problem, _settings!.GetLong(LastAlertKey, 0), now)) return false;
        _settings.Edit()!.PutLong(LastAlertKey, now)!.Apply();
        Remove(ref _bubble);
        ShowMarks([]);
        var facts = _facts;
        // Described again each time it is drawn, because the phone's language may have changed.
        SetupProblem Now() => (facts == null ? null : SetupViewModel.Describe(facts).Problem) ?? problem;
        ShowCard(() => AlertCard(Now()), () => Now().Title);
        Log.Info(Tag, "alert: " + problem.Step);
        return true;
    }

    private View AlertCard(SetupProblem problem)
    {
        bool deaf = problem.Step == SetupStep.Microphone;
        var look = Look.Of(this);
        var card = NewCard();
        card.AddView(CardText(problem.Title, 22, look.Ink, bold: true));
        card.AddView(CardText(problem.Why, 17, look.Soft, top: 8, bottom: 10));
        card.AddView(CardRow(MakeButton(Words.Get("Not now"), KeyStyle.Neutral, () =>
        {
            CloseCard();
            if (!deaf) OpenBox();
        }), MakeButton(Words.Get("Fix it"), KeyStyle.Primary, () =>
        {
            CloseCard();
            StartActivity(OurScreen().PutExtra(MainActivity.FixNow, true)!);
        })));
        return card;
    }

    private Intent OurScreen() => new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.NewTask)!;

    /// <param name="question">The phone asks at the bottom of the screen, instead of showing a page.</param>
    /// <summary>Points at the next thing to tap until the setting is right, the user goes elsewhere, or three minutes pass.</summary>
    internal void HelpFix(SetupStep step, bool question = false)
    {
        StopHelp();
        _question = question;
        // An open box would cover the phone's page. It is kept, with the microphone off, and comes back afterwards.
        if (_box != null)
        {
            _boxAside = true;
            _box.Visibility = ViewStates.Gone;
            _dictation?.Lock();
            _note?.Lock();
        }
        Helping = true;
        _pointed = null;
        FixLook(step, _fixRun, 0, 0);
    }

    internal void StopHelp()
    {
        _fixRun++;
        Helping = false;
        Remove(ref _pointer);
        if (!_boxAside) return;
        _boxAside = false;
        // On a locked phone, unlocking brings the box back.
        if (_locked) return;
        ShowBox();
        _note?.Unlock();
    }

    private void FixLook(SetupStep step, int run, int looks, int away) => _handler?.PostDelayed(() =>
    {
        if (run != _fixRun) return;
        _ = Task.Run(() =>
        {
            // The folder question has its own answer: MainActivity gets it.
            bool fixedNow = step != SetupStep.VoiceNoteFolder && SetupViewModel.Describe(PhoneFacts.Read(this)).Problems.All(p => p.Step != step);
            PhoneTarget? target = null;
            bool gone = false;
            try
            {
                if (!fixedNow && RootInActiveWindow is { } root)
                {
                    string front = root.PackageName ?? "";
                    if (PhonePath.IsPhonePage(front)) target = PhonePath.Find(this, root, step);
                    else gone = front != PackageName;
                }
                // Android hides its own permission question and pages from every accessibility service, so nothing on them can be found. Name the buttons instead.
                else if (!fixedNow) target = PhonePath.Hidden(this, step, _question);
            }
            catch (Exception ex) { Log.Warn(Tag, "fix look failed: " + ex.GetType().Name); }
            _handler?.Post(() =>
            {
                if (run != _fixRun) return;
                if (fixedNow)
                {
                    StopHelp();
                    Log.Info(Tag, "fixed: " + step);
                    StartActivity(OurScreen());
                    return;
                }
                away = gone ? away + 1 : 0;
                if (_locked || away >= AwayLooks || looks >= MaxLooks)
                {
                    StopHelp();
                    return;
                }
                Point(target);
                FixLook(step, run, looks + 1, away);
            });
        });
    }, LookMs);

    private void Point(PhoneTarget? target)
    {
        // The installer taps where the arrow points. The app itself never taps.
        string pointed = target?.Place is { } at ? $"guide at {at.CenterX()} {at.CenterY()}" : target?.AlreadyOn == true ? "guide: already on" : "guide at nothing";
        if (pointed != _pointed) Log.Info(Tag, pointed);
        _pointed = pointed;
        if (target is null or { AlreadyOn: true })
        {
            if (_pointer != null) _pointer.Visibility = ViewStates.Gone;
            return;
        }
        if (_pointer == null)
        {
            var p = Layout(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent);
            p.Flags |= WindowManagerFlags.NotTouchable | WindowManagerFlags.LayoutInScreen | WindowManagerFlags.LayoutNoLimits;
            _pointer = new PointerView(this);
            _windows!.AddView(_pointer, p);
        }
        _pointer.Visibility = ViewStates.Visible;
        _pointer.Point(target);
    }
}
