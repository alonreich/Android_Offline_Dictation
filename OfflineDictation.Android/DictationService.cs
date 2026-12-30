using Android.AccessibilityServices;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Android.Views.Accessibility;
using Android.Views.InputMethods;
using Android.Widget;
using Action = System.Action;
using OfflineDictation.Core;

namespace OfflineDictation.Droid;

[Service(Name = "com.offlinedictation.app.DictationService", Label = "Offline Dictation", Permission = "android.permission.BIND_ACCESSIBILITY_SERVICE", Exported = true)]
[IntentFilter(["android.accessibilityservice.AccessibilityService"])]
[MetaData("android.accessibilityservice", Resource = "@xml/accessibility_service_config")]
public sealed partial class DictationService : AccessibilityService, IDictationPlatform
{
    private const string Tag = "OfflineDictation";
    private const string LanguageKey = "language";
    internal const string BubbleRight = "bubbleRight";

    private Handler? _handler;
    private IWindowManager? _windows;
    private ISharedPreferences? _settings;
    private SpeechModels? _models;
    private View? _box, _card, _message;
    private PressButton? _bubble;
    private Rect? _bubbleAt;
    private int _messageNumber;
    private DictationViewModel? _dictation;
    private TargetField? _target;

    protected override void OnServiceConnected()
    {
        base.OnServiceConnected();
        _handler = new Handler(Looper.MainLooper!);
        _windows = GetSystemService(WindowService).JavaCast<IWindowManager>();
        _settings = GetSharedPreferences("settings", FileCreationMode.Private);
        _models ??= new SpeechModels(this);
        Process.SetThreadPriority(Android.OS.ThreadPriority.Display);
        ClickSound.Load(this);
        StartLockWatch();
        FollowPhoneLanguage(this);
        Current = this;
        Log.Info(Tag, "connected");
        Guard.Alive(this);
        UpdateBubble();
        // A recording shared while the bubble was off.
        _handler.Post(OpenWaiting);
        // The user just switched it on in the phone's settings, so take them back to our screen.
        if (MainActivity.WaitsForService) StartActivity(OurScreen());
    }

    /// <summary>Texts follow the phone's language: Hebrew or English.</summary>
    internal static void FollowPhoneLanguage(Context context) => Words.Hebrew = context.Resources!.Configuration!.Locales.Get(0)?.Language is "iw" or "he";

    public override Android.AccessibilityServices.InputMethod OnCreateInputMethod() => new Input(this);

    /// <summary>Another field got the cursor. No window changes then, but a password field must hide the bubble.</summary>
    private sealed class Input(DictationService service) : Android.AccessibilityServices.InputMethod(service)
    {
        public override void OnStartInput(EditorInfo attribute, bool restarting)
        {
            base.OnStartInput(attribute, restarting);
            service._handler?.Post(service.UpdateBubble);
        }

        // With a real keyboard no window closes when the field is left.
        public override void OnFinishInput()
        {
            base.OnFinishInput();
            service._handler?.Post(service.UpdateBubble);
        }
    }

    /// <summary>The phone was turned, or its language or colours changed.</summary>
    public override void OnConfigurationChanged(Android.Content.Res.Configuration? newConfig)
    {
        base.OnConfigurationChanged(newConfig!);
        FollowPhoneLanguage(this);
        _noteHome.Turned(SystemClock.ElapsedRealtime());
        if (_windows == null) return;
        if (_box != null)
        {
            if (_drawnFor != Appearance) RedrawBox();
            else _windows.UpdateViewLayout(_box, BoxPlace());
        }
        if (_card != null)
        {
            if (_cardFor != Appearance) RedrawCard();
            else _windows.UpdateViewLayout(_card, CardPlace(_card));
        }
        Remove(ref _bubble);
        _handler?.Post(UpdateBubble);
    }

    public override void OnAccessibilityEvent(AccessibilityEvent? e)
    {
        if (e == null || e.EventType == EventTypes.WindowsChanged) UpdateBubble();
        // Our own boxes scroll too.
        else if (e.PackageName != PackageName) NotesEvent(e.EventType);
    }

    public override void OnInterrupt() { }

    public override bool OnUnbind(Intent? intent)
    {
        Current = null;
        ForgetSearch();
        _dictation?.Dispose();
        _cleared.Forget();
        DropSpare();
        CloseNote();
        CloseCard();
        StopHelp();
        ShowMarks([]);
        Remove(ref _bubble);
        Remove(ref _message);
        if (_screen != null) UnregisterReceiver(_screen);
        _screen = null;
        // The process lives on for a moment. If the bubble does not come back, the guard repairs it or tells the user.
        _ = Guard.Check(ApplicationContext!, "unbind");
        return base.OnUnbind(intent);
    }

    private void UpdateBubble()
    {
        if (_screen == null || CheckLock()) return;
        var keyboard = Keyboard();
        bool wanted = _card == null && !_opening && InsertRules.ShowsBubble(keyboard != null, RealKeyboard, Field(), _box != null, _folded);
        if (wanted) ShowBubble(keyboard ?? LowerThird());
        else Remove(ref _bubble);
        KeepCardClear();
        CheckFront();
        CheckNoteFront();
        Moved();
    }

    /// <summary>A keyboard over Bluetooth or USB that is ready to type.</summary>
    private bool RealKeyboard => Resources!.Configuration is { Keyboard: Android.Content.Res.KeyboardType.Qwerty, HardKeyboardHidden: Android.Content.Res.HardKeyboardHidden.No };

    private Rect LowerThird()
    {
        var screen = _windows!.CurrentWindowMetrics.Bounds;
        return new Rect(0, screen.Height() * 2 / 3, screen.Width(), screen.Height());
    }

    private int _frontRun;

    /// <summary>Tells the box which app is in front, so that leaving the chat turns the microphone off. The keyboard and the phone's own panels do not count.</summary>
    private void CheckFront()
    {
        if (_dictation is not { NeedsFront: true } dictation) return;
        int run = ++_frontRun;
        _ = Task.Run(() =>
        {
            string? front = null;
            try { front = Windows?.FirstOrDefault(w => w.Type == AccessibilityWindowType.Application && w.IsFocused)?.Root?.PackageName; }
            catch (Exception ex) { Log.Warn(Tag, "front app not read: " + ex.GetType().Name); }
            _handler?.Post(() => { if (run == _frontRun && _dictation == dictation) dictation.AppInFront(front); });
        });
    }

    private Rect? Keyboard()
    {
        if (Windows?.FirstOrDefault(w => w.Type == AccessibilityWindowType.InputMethod) is not { } window) return null;
        var at = new Rect();
        window.GetBoundsInScreen(at);
        return at;
    }

    private TargetField? Field()
    {
        var info = InputMethod?.CurrentInputStarted == true ? InputMethod.CurrentInputEditorInfo : null;
        return info == null ? null : new TargetField(info.PackageName ?? "", info.FieldId, (int)info.InputType);
    }

    /// <summary>Tells apart fields that share one id, such as the message fields of two chats. Asks the other app, so never on the screen thread.</summary>
    private int NodeInFocus()
    {
        try { return FindFocus(NodeFocus.Input)?.GetHashCode() ?? 0; }
        catch (Exception ex)
        {
            Log.Warn(Tag, "field not read: " + ex.GetType().Name);
            return 0;
        }
    }

    private void SetTarget(TargetField? field)
    {
        _target = field;
        if (field is not { } known) return;
        _ = Task.Run(() =>
        {
            int node = NodeInFocus();
            _handler?.Post(() => { if (_target == known) _target = known with { Node = node }; });
        });
    }

    private (int X, int Y) _bubbleHome;

    /// <summary>Above the text row, so it never covers Send. The user can drag it, and it stays where it was put.</summary>
    private void ShowBubble(Rect keyboard)
    {
        int size = Dp(56);
        var screen = _windows!.CurrentWindowMetrics.Bounds;
        int right = _settings!.GetInt(BubbleRight, Dp(8)), above = _settings.GetInt("bubbleAbove", Dp(84));
        int x = BubbleSide.X(right, screen.Width(), size, Dp(8)), y = Math.Clamp(keyboard.Top - above - size, Dp(32), Math.Max(Dp(32), screen.Height() - size));
        if (_bubble != null)
        {
            // Moving it is a window change too, which ends up here. The finger decides until it lets go.
            if (_bubble.Dragging) return;
            if (_bubbleAt is { } at && at.Left == x && at.Top == y) return;
            _bubbleHome = (x, y);
            _windows.UpdateViewLayout(_bubble, BubblePlace(x, y));
            return;
        }
        _bubbleHome = (x, y);
        var button = MakeButton("", KeyStyle.Hebrew, OpenBox, raised: false);
        button.Icon = GetDrawable(Resource.Drawable.ic_mic_key);
        button.ContentDescription = Words.Get(_folded ? "Back to your text" : "Start dictation");
        button.Dragged = (dx, dy) =>
        {
            if (_bubble == button) _windows.UpdateViewLayout(button, BubblePlace(Math.Clamp(_bubbleHome.X + dx, 0, screen.Width() - size), Math.Clamp(_bubbleHome.Y + dy, Dp(32), screen.Height() - size)));
        };
        button.Dropped = () =>
        {
            if (_bubble != button || _bubbleAt is not { } at) return;
            _bubbleHome = (at.Left, at.Top);
            int top = Keyboard()?.Top ?? keyboard.Top;
            _settings.Edit()!.PutInt(BubbleRight, screen.Width() - at.Left - size)!.PutInt("bubbleAbove", top - at.Top - size)!.Apply();
            // The keyboard may have closed or changed its height during the drag.
            _handler?.Post(UpdateBubble);
        };
        _windows.AddView(button, BubblePlace(x, y));
        _bubble = button;
        CheckProblem();
        Log.Info(Tag, "bubble shown");
        // Built while nothing happens, so that a tap on the bubble only has to show it.
        _handler!.PostDelayed(BuildSpare, SpareDelayMs);
    }

    private WindowManagerLayoutParams BubblePlace(int x, int y)
    {
        int size = Dp(56);
        var p = Layout(size, size);
        p.Flags |= WindowManagerFlags.LayoutInScreen | WindowManagerFlags.LayoutNoLimits;
        p.Gravity = GravityFlags.Left | GravityFlags.Top;
        (p.X, p.Y) = (x, y);
        _bubbleAt = new Rect(x, y, x + size, y + size);
        return p;
    }

    /// <summary>The bubble's place was changed on the setup screen.</summary>
    internal void BubbleMoved() => UpdateBubble();

    private void OpenBox()
    {
        if (_card != null || CheckLock()) return;
        if (_folded)
        {
            Unfold();
            return;
        }
        if (_box != null) return;
        SetTarget(Field());
        if (_target is { IsPassword: true })
        {
            Say(Words.Get("Not for passwords"));
            return;
        }
        // The user went on to dictate: a search that ends now must not cover the box.
        ForgetSearch();
        if (AlertFirst()) return;
        RemoveSoon(ref _bubble);
        ShowMarks([]);

        var dictation = _dictation = new DictationViewModel(this, LastLanguage(), TextFromBefore(), _cleared.Read(SystemClock.ElapsedRealtime()));
        dictation.Error += name => Log.Error(Tag, "speech failed: " + name);
        _cleared.Follow(dictation, SystemClock.ElapsedRealtime);
        dictation.Closed += CloseBox;
        dictation.AppInFront(_target?.Package);
        DrawBox(dictation);
        Log.Info(Tag, $"box open, field known={_target != null}");
    }

    private SpeechLanguage LastLanguage() =>
        _settings!.GetString(LanguageKey, null) == nameof(SpeechLanguage.English) && _models!.IsInstalled(SpeechLanguage.English) ? SpeechLanguage.English : SpeechLanguage.Hebrew;

    private bool _folded;

    /// <summary>Puts the box aside so the field behind it can be tapped. The bubble brings it back, with its text.</summary>
    private void Fold()
    {
        if (_box == null || _folded) return;
        _folded = true;
        _box.Visibility = ViewStates.Gone;
        Say(Words.Get("Tap a text field, then the blue bubble."));
        UpdateBubble();
    }

    private void Unfold()
    {
        var field = Field();
        if (field is { IsPassword: true })
        {
            Say(Words.Get("Not for passwords"));
            return;
        }
        // The user chose this field, so Insert need not ask about it.
        if (field != null) SetTarget(field);
        _folded = false;
        RemoveSoon(ref _bubble);
        RemoveSoon(ref _message);
        ShowMarks([]);
        ShowBox();
        _dictation?.BackFromField();
    }

    /// <summary>Shows the box again, unless something else still keeps it hidden.</summary>
    private void ShowBox()
    {
        if (_box != null && _card == null && !_locked && !_boxAside && !_folded) _box.Visibility = ViewStates.Visible;
    }

    private string _drawnFor = "";

    /// <summary>Text size, language, light or dark, how the phone is held, display size and room on the screen: what an open box must be drawn again for.</summary>
    private string Appearance => $"{Resources!.Configuration!.FontScale} {Words.Hebrew} {Resources.Configuration.UiMode} {Sideways} {Resources.Configuration.DensityDpi} {Room}";

    private string Room => _windows!.CurrentWindowMetrics.Bounds.ToShortString()!;

    /// <summary>Draws the open box again. The text and the listening go on, because they live in the view model.</summary>
    private void RedrawBox()
    {
        var visibility = _box!.Visibility;
        _readAt ??= FirstInSight();
        Remove(ref _box);
        if (_dictation is { } dictation) DrawBox(dictation);
        else if (_note is { } note) DrawNote(note);
        if (_box != null) _box.Visibility = visibility;
        if (_readAt != null && _reading is { } text) text.LayoutChange += BackToPlace;
    }

    // The text of the open box, and the place in it to go back to once a box that was drawn again has its size.
    private TextView? _reading;
    private int? _readAt;

    /// <summary>The first letter of the first whole line in sight. Null at the start, and at the end of a dictation, which follows new words.</summary>
    private int? FirstInSight()
    {
        if (_reading is not { Layout: { } lines, Parent: ScrollView scroll } text || scroll.ScrollY <= 0) return null;
        if (_dictation != null && scroll.ScrollY + scroll.Height >= text.Height - Dp(12)) return null;
        int line = lines.GetLineForVertical(scroll.ScrollY);
        if (lines.GetLineTop(line) < scroll.ScrollY && line + 1 < lines.LineCount) line++;
        return lines.GetLineStart(line);
    }

    private void BackToPlace(object? sender, View.LayoutChangeEventArgs e)
    {
        if (sender is not TextView { Layout: not null, Parent: ScrollView scroll } text) return;
        text.LayoutChange -= BackToPlace;
        // After the box's own step to the end.
        scroll.Post(() =>
        {
            if (_reading != text || _readAt is not { } at || text.Layout is not { } lines) return;
            _readAt = null;
            scroll.ScrollTo(0, lines.GetLineTop(lines.GetLineForOffset(Math.Min(at, text.Text?.Length ?? 0))));
        });
    }

    private sealed record BoxViews(string For, LinearLayout Root, PressButton Hebrew, PressButton English, TextView Status, TextView Text,
        PressButton Pause, PressButton Undo, PressButton Clear, PressButton Close, PressButton Copy, PressButton Insert)
    {
        /// <summary>What the box shows now, so that only the difference has to be drawn.</summary>
        public BoxState? Shown { get; set; }
    }

    private const int SpareDelayMs = 400;
    private BoxViews? _spare;

    /// <summary>The next box: empty, hidden, and already known to Android, because adding a window is the slow part of opening.</summary>
    private void BuildSpare()
    {
        if (_bubble == null || _box != null || _locked || _spare?.For == Appearance) return;
        DropSpare();
        var next = BuildBox();
        next.Root.Visibility = ViewStates.Gone;
        // Looks as it will right after the tap.
        ShowState(next, DictationViewModel.Opening(LastLanguage()));
        // A second turn, so that the screen can answer a touch in between.
        _handler!.Post(() =>
        {
            if (_bubble == null || _box != null || _locked || _spare != null || next.For != Appearance) return;
            _windows!.AddView(next.Root, BoxPlace());
            _spare = next;
        });
    }

    private void DropSpare()
    {
        View? old = _spare?.Root;
        _spare = null;
        Remove(ref old);
    }

    private BoxViews BuildBox()
    {
        var root = NewBox(Words.Get("Dictation"));
        // Each language is always written in its own letters.
        var hebrew = MakeButton("עברית", KeyStyle.Hebrew, () => Switch(SpeechLanguage.Hebrew));
        var english = MakeButton("English", KeyStyle.English, () => Switch(SpeechLanguage.English));
        root.AddView(LanguageSwitch(hebrew, english));
        var (status, text) = AddTextArea(root, follow: true);
        var pause = MakeButton(Words.Get("Pause"), KeyStyle.Neutral, () =>
        {
            _dictation?.TogglePause();
            CheckFront();
        });
        var undo = MakeButton(Words.Get("Undo"), KeyStyle.Neutral, () => _dictation?.Undo());
        var clear = MakeButton(Words.Get("Clear"), KeyStyle.Neutral, () => _dictation?.Clear());
        var close = MakeButton(Words.Get("Close"), KeyStyle.Neutral, () => _dictation?.Close());
        var copy = MakeButton(Words.Get("Copy"), KeyStyle.Neutral, () =>
        {
            CopyText(_dictation?.State.Text);
            _dictation?.Copied();
        });
        var insert = MakeButton(Words.Get("Insert"), KeyStyle.Primary, () => _dictation?.Insert());
        AddKeys(root, Row(pause, undo, clear), Row(close, copy, insert));
        return new BoxViews(Appearance, root, hebrew, english, status, text, pause, undo, clear, close, copy, insert);
    }

    private void DrawBox(DictationViewModel dictation)
    {
        var ready = _spare?.For == Appearance ? _spare : null;
        if (ready == null) DropSpare();
        _spare = null;
        var views = ready ?? BuildBox();
        var root = views.Root;
        if (ready == null) AddBox(root);
        else
        {
            _box = root;
            _drawnFor = Appearance;
            root.Visibility = ViewStates.Visible;
        }
        _reading = views.Text;

        dictation.Changed += Show;
        Show(dictation.State);

        void Show(BoxState now)
        {
            // Drawn again since: the newer box shows the state.
            if (_box != root) return;
            // Otherwise the screen times out, and locks the phone, in the middle of a long dictation.
            // Not in ShowState: a hidden spare box must never keep the screen on.
            if (root.KeepScreenOn != now.Listening) root.KeepScreenOn = now.Listening;
            ShowState(views, now);
        }
    }

    private void ShowState(BoxViews views, BoxState now)
    {
        var (_, _, hebrew, english, status, text, pause, undo, clear, close, copy, insert) = views;
        var shown = views.Shown;
        views.Shown = now;
        if (shown?.Language != now.Language)
        {
            Paint(hebrew, now.Language == SpeechLanguage.Hebrew, KeyStyle.Hebrew);
            Paint(english, now.Language == SpeechLanguage.English, KeyStyle.English);
        }
        if (shown?.Status != now.Status) status.Text = now.Status;
        if (shown?.Listening != now.Listening)
            pause.Text = Words.Get(now.Listening ? "Pause" : "Resume");
        if (shown?.Listening != now.Listening || shown.Confirming != now.Confirming)
        {
            ShowMicrophone(status, now.Listening);
            // A question must not look like the calm "Listening".
            if (now.Confirming != BoxAction.None) status.SetTextColor(Look.Of(this).Warn);
        }
        pause.Enabled = now.CanPause;
        hebrew.Enabled = english.Enabled = now.CanSwitch;
        undo.Enabled = now.CanUndo;
        clear.Enabled = now.CanClear;
        insert.Enabled = now.CanInsert;
        copy.Visibility = now.CanCopy ? ViewStates.Visible : ViewStates.Gone;
        if (shown?.Confirming != now.Confirming)
        {
            close.Text = Words.Get(now.Confirming == BoxAction.Close ? "Discard?" : "Close");
            close.SetStyle(now.Confirming == BoxAction.Close ? KeyStyle.Danger : KeyStyle.Neutral);
            insert.Text = Words.Get(now.Confirming == BoxAction.Insert ? "Insert here?" : "Insert");
        }
        if (shown?.Text != now.Text) ShowDraft(text, now.Text);
    }

    /// <summary>A line break at the end cannot be seen, so a soft sign stands for it. Only on the screen: Insert, Copy and the kept text never have it.</summary>
    private void ShowDraft(TextView text, string draft)
    {
        var (words, signs) = LineSign.Show(OfflineDictation.Core.TextDirection.ForInsert(draft));
        if (signs.Count == 0)
        {
            text.Text = words;
            return;
        }
        var shown = new Android.Text.SpannableString(words);
        foreach (int at in signs)
        {
            shown.SetSpan(new Android.Text.Style.ForegroundColorSpan(Look.Of(this).Soft), at, at + 1, Android.Text.SpanTypes.ExclusiveExclusive);
            // A screen reader says the words instead of the sign.
            shown.SetSpan(new Android.Text.Style.TtsSpan.TextBuilder(Words.Get("New line")).Build(), at, at + 1, Android.Text.SpanTypes.ExclusiveExclusive);
        }
        text.TextFormatted = shown;
    }

    /// <summary>A microphone beside the status while it listens, and a crossed-out one while it does not. The words say the same.</summary>
    private void ShowMicrophone(TextView status, bool on)
    {
        var look = Look.Of(this);
        var icon = GetDrawable(on ? Resource.Drawable.ic_mic_key : Resource.Drawable.ic_mic_off)!.Mutate();
        icon.SetTint(on ? look.Live : look.Soft);
        icon.SetBounds(0, 0, Dp(20), Dp(20));
        status.SetCompoundDrawablesRelative(icon, null, null, null);
        status.CompoundDrawablePadding = Dp(6);
        status.SetTextColor(on ? look.Live : look.Soft);
    }

    private void Switch(SpeechLanguage language)
    {
        if (!LanguageReady(language)) return;
        if (_dictation?.SwitchTo(language) != true) return;
        _settings!.Edit()!.PutString(LanguageKey, language.ToString())!.Apply();
    }

    private bool LanguageReady(SpeechLanguage language)
    {
        if (_models!.IsInstalled(language)) return true;
        Say(Words.Get("English is not on this phone"));
        return false;
    }

    /// <summary>A short message of our own. Phones silently drop an app's normal pop-up messages when its notifications are off.</summary>
    internal void Say(string message)
    {
        if (_locked || _windows == null) return;
        Remove(ref _message);
        var text = Middle(CardText(message, 16, Look.OnMessage));
        text.Background = Rounded(Look.Message, 22);
        text.SetPadding(Dp(20), Dp(13), Dp(20), Dp(13));
        text.SetMaxWidth((int)(_windows.CurrentWindowMetrics.Bounds.Width() * 0.86));
        // A screen reader speaks the title of a new window by itself.
        text.AccessibilityPaneTitle = message;
        var p = Layout(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
        p.Flags |= WindowManagerFlags.NotTouchable;
        p.Gravity = GravityFlags.Top | GravityFlags.CenterHorizontal;
        p.Y = Dp(110);
        _windows.AddView(text, p);
        _message = text;
        int number = ++_messageNumber;
        _handler!.PostDelayed(() => { if (number == _messageNumber) Remove(ref _message); }, ((IDictationPlatform)this).QuestionMs(2000 + 50 * message.Length));
    }

    private const int MiddleMs = 3000, MiddleFadeMs = 500;

    /// <summary>A large message in the middle of the box, for something the user just did. It stays three seconds and fades away.</summary>
    private void SayInTheMiddle(string message)
    {
        if (_locked || _windows == null) return;
        Remove(ref _message);
        var text = Middle(CardText(message, 22, Look.OnGood, bold: true));
        text.Background = Rounded(Look.Good, 22);
        text.SetPadding(Dp(28), Dp(18), Dp(28), Dp(18));
        text.AccessibilityPaneTitle = message;
        var p = Layout(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
        p.Flags |= WindowManagerFlags.NotTouchable;
        p.Gravity = GravityFlags.Center;
        _windows.AddView(text, p);
        _message = text;
        int number = ++_messageNumber, shown = ((IDictationPlatform)this).QuestionMs(MiddleMs);
        _handler!.PostDelayed(() => { if (number == _messageNumber && _message == text) text.Animate()!.Alpha(0)!.SetDuration(MiddleFadeMs)!.Start(); }, shown);
        _handler.PostDelayed(() => { if (number == _messageNumber) Remove(ref _message); }, shown + MiddleFadeMs);
    }

    private LinearLayout NewBox(string title)
    {
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical, Background = Panel(), AccessibilityPaneTitle = title };
        root.SetPadding(Dp(14), Dp(14), Dp(14), Dp(14));
        root.SetClipToPadding(false);
        return root;
    }

    /// <param name="follow">Keep the newest words in sight, until the user scrolls up to read.</param>
    private (TextView Status, TextView Text) AddTextArea(LinearLayout root, bool follow = false)
    {
        var look = Look.Of(this);
        var status = new TextView(this) { TextSize = 14, TextDirection = Android.Views.TextDirection.Locale, AccessibilityLiveRegion = Android.Views.AccessibilityLiveRegion.Polite };
        status.SetTextColor(look.Soft);
        status.SetPadding(Dp(6), Dp(6), Dp(6), Dp(2));
        root.AddView(status);
        var text = new TextView(this) { TextSize = 22, TextDirection = Android.Views.TextDirection.FirstStrong };
        text.SetTextColor(look.Ink);
        text.SetPadding(Dp(8), 0, Dp(8), 0);
        var scroll = new ScrollView(this);
        scroll.AddView(text);
        root.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));
        if (follow)
        {
            bool atEnd = true;
            scroll.ScrollChange += (_, _) => atEnd = scroll.ScrollY + scroll.Height >= text.Height - Dp(12);
            text.LayoutChange += (_, _) => { if (atEnd) scroll.Post(() => scroll.ScrollTo(0, Math.Max(0, text.Height - scroll.Height))); };
        }
        return (status, text);
    }

    private bool Sideways => _windows!.CurrentWindowMetrics.Bounds is var b && b.Width() > b.Height();

    private bool BigText => Resources!.Configuration!.FontScale > 1.3f;

    private void AddKeys(LinearLayout root, params LinearLayout[] rows)
    {
        // On a phone on its side the keys share one row, so there is room for the text. Turning the phone draws the box again.
        bool side = Sideways;
        var keys = new LinearLayout(this) { Orientation = side ? Orientation.Horizontal : Orientation.Vertical };
        keys.SetClipChildren(false);
        keys.SetClipToPadding(false);
        foreach (var row in rows)
            keys.AddView(row, side ? new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1) : new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        root.AddView(keys, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
    }

    private WindowManagerLayoutParams BoxPlace()
    {
        var bounds = _windows!.CurrentWindowMetrics.Bounds;
        var p = Layout((int)(bounds.Width() * (Sideways ? 0.92 : 0.86)), (int)(bounds.Height() * (Sideways ? 0.84 : BigText ? 0.80 : 0.60)));
        p.Gravity = GravityFlags.Center;
        return p;
    }

    private void AddBox(View root)
    {
        _windows!.AddView(root, BoxPlace());
        _box = root;
        _drawnFor = Appearance;
    }

    private string KeptFile => System.IO.Path.Combine(FilesDir!.AbsolutePath, "unfinished.txt");

    /// <summary>Text that was not inserted when the phone stopped the app. Older than a day is thrown away.</summary>
    private string TextFromBefore()
    {
        // Read once from the disk; from then on this app is the only one that changes it.
        var (text, at) = _kept ??= ReadKept();
        return DateTime.UtcNow - at < TimeSpan.FromDays(1) ? text : "";
    }

    private (string Text, DateTime At) ReadKept()
    {
        try
        {
            if (!File.Exists(KeptFile)) return ("", default);
            var at = File.GetLastWriteTimeUtc(KeptFile);
            if (DateTime.UtcNow - at < TimeSpan.FromDays(1)) return (File.ReadAllText(KeptFile), at);
            File.Delete(KeptFile);
        }
        catch (IOException ex) { Log.Warn(Tag, "kept text not read: " + ex.GetType().Name); }
        return ("", default);
    }

    private readonly ClearedText _cleared = new();
    private readonly Lock _keepLock = new();
    private int _keepNumber;
    private (string Text, DateTime At)? _kept;

    void IDictationPlatform.Keep(string text)
    {
        int number = ++_keepNumber;
        _kept = (text, DateTime.UtcNow);
        _ = Task.Run(() =>
        {
            lock (_keepLock)
            {
                if (number != Volatile.Read(ref _keepNumber)) return;
                try { KeptText.Save(KeptFile, text); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn(Tag, "text not kept: " + ex.GetType().Name); }
            }
        });
    }

    int IDictationPlatform.QuestionMs(int atLeast) =>
        Math.Max(atLeast, (GetSystemService(AccessibilityService) as AccessibilityManager)?.GetRecommendedTimeoutMillis(atLeast, ContentMode.Controls | ContentMode.Text) ?? atLeast);

    /// <param name="complete">False while more text is still to come.</param>
    private void CopyText(string? text, bool complete = true)
    {
        if (string.IsNullOrEmpty(text)) return;
        var clip = ClipData.NewPlainText("", OfflineDictation.Core.TextDirection.ForInsert(text));
        // Keeps the text out of the clipboard preview that Android shows on the screen.
        var secret = new PersistableBundle();
        secret.PutBoolean(ClipDescription.ExtraIsSensitive, true);
        clip!.Description!.Extras = secret;
        (GetSystemService(ClipboardService) as ClipboardManager)!.PrimaryClip = clip;
        _handler?.Post(() => SayInTheMiddle(Words.Get(complete ? "Text Copied" : "Copied so far")));
    }

    private void CloseBox()
    {
        _dictation = null;
        _readAt = null;
        _folded = false;
        RemoveSoon(ref _box);
        _handler?.Post(UpdateBubble);
        _handler?.Post(OpenWaiting);
    }

    IStreamingRecognizer IDictationPlatform.OpenModel(SpeechLanguage language) => _models!.Open(language, commands: true);

    IDisposable IDictationPlatform.StartMic(Func<float[], bool> heard, Action<MicProblem> problem) => new MicSource(heard, problem);

    void IDictationPlatform.Post(Action action, int delayMs) => _handler!.PostDelayed(action, delayMs);

    long IDictationPlatform.NowMs => SystemClock.ElapsedRealtime();

    void IDictationPlatform.Insert(InsertRequest request, Action<InsertResult> done) => _ = Task.Run(() =>
    {
        int node = NodeInFocus();
        _handler!.Post(() => InsertNow(request, node, done));
    });

    private void InsertNow(InsertRequest request, int node, Action<InsertResult> done)
    {
        // Closed or locked in the meantime: nothing is written any more. A box opened since has its own request.
        if (request.Stop.IsCancellationRequested || _locked)
        {
            done(InsertResult.NoField);
            return;
        }
        var now = Field();
        if (now is { } known) now = known with { Node = node };
        var decision = InsertRules.Decide(_target, now, request.Text);
        if (decision == InsertDecision.AskFieldChanged && request.AllowOtherField) decision = InsertDecision.Insert;
        var connection = InputMethod?.CurrentInputConnection;
        InsertResult? refused = decision switch
        {
            InsertDecision.NothingToInsert => InsertResult.Empty,
            InsertDecision.RefusePassword => InsertResult.Password,
            InsertDecision.AskFieldChanged => InsertResult.OtherField,
            InsertDecision.Insert when connection != null => null,
            _ => InsertResult.NoField,
        };
        if (refused is { } reason)
        {
            Log.Warn(Tag, $"insert refused: {reason}");
            done(reason);
            if (reason == InsertResult.NoField) Fold();
            return;
        }
        var field = now!.Value;
        _ = Task.Run(async () =>
        {
            var result = InsertResult.NotConfirmed;
            try
            {
                result = await InsertWriter.Write(request, field, length => Read(connection!, length), text => connection!.CommitText(text, 1, null),
                    () => !Volatile.Read(ref _locked), () => Task.Delay(50)).ConfigureAwait(false);
                Log.Info(Tag, $"insert length={request.Text.Length} result={result}");
            }
            catch (Exception ex) { Log.Error(Tag, "insert failed: " + ex.GetType().Name); }
            done(result);
        });
    }

    /// <summary>The text around the cursor, without what is selected: inserting replaces that.</summary>
    private static Around? Read(Android.AccessibilityServices.InputMethod.AccessibilityInputConnection connection, int length)
    {
        var s = connection.GetSurroundingText(length, length, 0);
        if (s?.TextFormatted?.ToString() is not { } t) return null;
        int start = Math.Clamp(Math.Min(s.SelectionStart, s.SelectionEnd), 0, t.Length), end = Math.Clamp(Math.Max(s.SelectionStart, s.SelectionEnd), 0, t.Length);
        return new Around(t[..start], t[end..]);
    }

    private void Remove<T>(ref T? view) where T : View
    {
        if (view == null) return;
        _windows?.RemoveViewImmediate(view);
        view.Dispose();
        view = null;
    }

    /// <summary>Hides the window now and takes it away in the next turn: taking one away can last longer than a tap may.</summary>
    private void RemoveSoon<T>(ref T? view) where T : View
    {
        if (view == null) return;
        view.Visibility = ViewStates.Gone;
        View? old = view;
        view = null;
        if (_handler?.Post(() => Remove(ref old)) != true) Remove(ref old);
    }

    private static WindowManagerLayoutParams Layout(int width, int height) => new(
        width, height, WindowManagerTypes.AccessibilityOverlay, WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchModal, Format.Translucent);

    /// <summary>Very large text gets one key per line; words would be cut otherwise. A box on a phone on its side is wide enough.</summary>
    private LinearLayout Row(params PressButton[] buttons) => Row(BigText && buttons.Length > 2 && !Sideways, buttons);

    /// <summary>A card stays narrow, also on a phone on its side.</summary>
    private LinearLayout CardRow(params PressButton[] buttons) => Row(BigText && buttons.Length > 2, buttons);

    private LinearLayout Row(bool stack, PressButton[] buttons)
    {
        var row = new LinearLayout(this) { Orientation = stack ? Orientation.Vertical : Orientation.Horizontal, BaselineAligned = false };
        // Lets the soft shadows show outside the row.
        row.SetClipChildren(false);
        row.SetClipToPadding(false);
        foreach (var button in buttons)
        {
            button.SetMinimumHeight(Dp(48));
            var lp = stack ? new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) : new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MatchParent, 1);
            lp.SetMargins(Dp(4), Dp(stack ? 4 : 8), Dp(4), 0);
            row.AddView(button, lp);
        }
        return row;
    }

    private LinearLayout LanguageSwitch(PressButton hebrew, PressButton english)
    {
        var track = new LinearLayout(this) { Orientation = Orientation.Horizontal, Background = Rounded(Look.Of(this).Track, 100) };
        track.SetPadding(Dp(3), Dp(3), Dp(3), Dp(3));
        foreach (var button in new[] { hebrew, english })
        {
            button.SetMinimumHeight(Dp(48));
            track.AddView(button, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
        }
        return track;
    }

    /// <param name="log">The name for the log, when the text says something about the user's recordings.</param>
    private PressButton MakeButton(string text, KeyStyle style, Action click, float textSize = 15, bool raised = true, int insetDp = 0, string? log = null)
    {
        var b = new PressButton(this, text, textSize, style, raised, insetDp);
        b.Click += (_, _) =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            click();
            if (clock.ElapsedMilliseconds > 16) Log.Warn(Tag, $"slow button {log ?? text}: {clock.ElapsedMilliseconds} ms");
        };
        return b;
    }

    private static void Paint(PressButton button, bool on, KeyStyle style)
    {
        button.SetStyle(on ? style : KeyStyle.Unselected);
        button.Selected = on;
    }

    private GradientDrawable Rounded(Color color, int radius)
    {
        var d = new GradientDrawable();
        d.SetColor(color);
        d.SetCornerRadius(Dp(radius));
        return d;
    }

    /// <summary>The ground of boxes and cards. Its edge keeps it apart from an app of the same colour.</summary>
    private GradientDrawable Panel()
    {
        var look = Look.Of(this);
        var d = Rounded(look.Card, 28);
        d.SetStroke(Math.Max(1, Dp(1)), look.Edge);
        return d;
    }

    private int Dp(int value) => (int)(value * Resources!.DisplayMetrics!.Density);
}
