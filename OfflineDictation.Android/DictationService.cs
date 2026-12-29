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

    private Handler? _handler;
    private IWindowManager? _windows;
    private ISharedPreferences? _settings;
    private SpeechModels? _models;
    private View? _box, _card, _message;
    private PressButton? _bubble;
    private Rect? _bubbleAt;
    private LinearLayout? _keys;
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
    }

    /// <summary>The phone was turned, or its language or colours changed.</summary>
    public override void OnConfigurationChanged(Android.Content.Res.Configuration? newConfig)
    {
        base.OnConfigurationChanged(newConfig!);
        FollowPhoneLanguage(this);
        if (_windows == null) return;
        if (_box != null)
        {
            if (_drawnFor != Appearance) RedrawBox();
            else
            {
                _windows.UpdateViewLayout(_box, BoxPlace());
                ArrangeKeys();
            }
        }
        if (_card != null) _windows.UpdateViewLayout(_card, CardPlace());
        Remove(ref _bubble);
        _handler?.Post(UpdateBubble);
    }

    public override void OnAccessibilityEvent(AccessibilityEvent? e)
    {
        if (e == null || e.EventType == EventTypes.WindowsChanged) UpdateBubble();
        else NotesEvent(e.EventType);
    }

    public override void OnInterrupt() { }

    public override bool OnUnbind(Intent? intent)
    {
        Current = null;
        _dictation?.Dispose();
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
        bool wanted = keyboard != null && _box == null && _card == null && Field() is not { IsPassword: true };
        if (wanted) ShowBubble(keyboard!);
        else Remove(ref _bubble);
        Moved();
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

    /// <summary>Above the text row, so it never covers Send. The user can drag it, and it stays where it was put.</summary>
    private void ShowBubble(Rect keyboard)
    {
        int size = Dp(56);
        var screen = _windows!.CurrentWindowMetrics.Bounds;
        int right = _settings!.GetInt("bubbleRight", Dp(8)), above = _settings.GetInt("bubbleAbove", Dp(84));
        int x = Math.Clamp(screen.Width() - right - size, 0, screen.Width() - size), y = Math.Clamp(keyboard.Top - above - size, Dp(32), Math.Max(Dp(32), screen.Height() - size));
        if (_bubble != null)
        {
            if (_bubbleAt is { } at && at.Left == x && at.Top == y) return;
            _windows.UpdateViewLayout(_bubble, BubblePlace(x, y));
            return;
        }
        var button = MakeButton("", KeyStyle.Hebrew, OpenBox, raised: false);
        button.Icon = GetDrawable(Resource.Drawable.ic_mic_key);
        button.ContentDescription = Words.Get("Start dictation");
        button.Dragged = (dx, dy) =>
        {
            if (_bubble == button) _windows.UpdateViewLayout(button, BubblePlace(Math.Clamp(x + dx, 0, screen.Width() - size), Math.Clamp(y + dy, Dp(32), screen.Height() - size)));
        };
        button.Dropped = () =>
        {
            if (_bubbleAt is not { } at) return;
            (x, y) = (at.Left, at.Top);
            int top = Keyboard()?.Top ?? keyboard.Top;
            _settings.Edit()!.PutInt("bubbleRight", screen.Width() - x - size)!.PutInt("bubbleAbove", top - y - size)!.Apply();
        };
        _windows.AddView(button, BubblePlace(x, y));
        _bubble = button;
        CheckProblem();
        Log.Info(Tag, "bubble shown");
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

    private void OpenBox()
    {
        if (_box != null || _card != null || CheckLock()) return;
        _target = Field();
        if (_target is { IsPassword: true })
        {
            Say(Words.Get("Not for passwords"));
            return;
        }
        if (AlertFirst()) return;
        Remove(ref _bubble);
        ShowMarks([]);

        var language = _settings!.GetString(LanguageKey, null) == nameof(SpeechLanguage.English) && _models!.IsInstalled(SpeechLanguage.English) ? SpeechLanguage.English : SpeechLanguage.Hebrew;
        var dictation = _dictation = new DictationViewModel(this, language, KeptText());
        dictation.Error += name => Log.Error(Tag, "speech failed: " + name);
        dictation.Closed += CloseBox;
        DrawBox(dictation);
        Log.Info(Tag, $"box open, field known={_target != null}");
    }

    private string _drawnFor = "";

    /// <summary>Text size, language and light or dark: what an open box must be drawn again for.</summary>
    private string Appearance => $"{Resources!.Configuration!.FontScale} {Words.Hebrew} {Resources.Configuration.UiMode}";

    /// <summary>Draws the open box again. The text and the listening go on, because they live in the view model.</summary>
    private void RedrawBox()
    {
        var visibility = _box!.Visibility;
        Remove(ref _box);
        if (_dictation is { } dictation) DrawBox(dictation);
        else if (_note is { } note) DrawNote(note);
        if (_box != null) _box.Visibility = visibility;
    }

    private void DrawBox(DictationViewModel dictation)
    {
        var root = NewBox(Words.Get("Dictation"));
        // Each language is always written in its own letters.
        var hebrew = MakeButton("עברית", KeyStyle.Hebrew, () => Switch(SpeechLanguage.Hebrew));
        var english = MakeButton("English", KeyStyle.English, () => Switch(SpeechLanguage.English));
        root.AddView(LanguageSwitch(hebrew, english));
        var (status, text, scroll) = AddTextArea(root);
        var pause = MakeButton(Words.Get("Pause"), KeyStyle.Neutral, () => _dictation?.TogglePause());
        var undo = MakeButton(Words.Get("Undo"), KeyStyle.Neutral, () => _dictation?.Undo());
        var clear = MakeButton(Words.Get("Clear"), KeyStyle.Neutral, () => _dictation?.Clear());
        var close = MakeButton(Words.Get("Close"), KeyStyle.Danger, () => _dictation?.Close());
        var copy = MakeButton(Words.Get("Copy"), KeyStyle.Neutral, () => CopyText(_dictation?.State.Text));
        var insert = MakeButton(Words.Get("Insert"), KeyStyle.Primary, () => _dictation?.Insert());
        AddKeys(root, Row(pause, undo, clear), Row(close, copy, insert));
        AddBox(root);

        BoxState? shown = null;
        dictation.Changed += Show;
        Show(dictation.State);

        void Show(BoxState now)
        {
            // Drawn again since: the newer box shows the state.
            if (_box != root) return;
            if (shown?.Language != now.Language)
            {
                Paint(hebrew, now.Language == SpeechLanguage.Hebrew, KeyStyle.Hebrew);
                Paint(english, now.Language == SpeechLanguage.English, KeyStyle.English);
            }
            if (shown?.Status != now.Status) status.Text = now.Status;
            if (shown?.Listening != now.Listening)
            {
                pause.Text = Words.Get(now.Listening ? "Pause" : "Resume");
                // Otherwise the screen times out, and locks the phone, in the middle of a long dictation.
                root.KeepScreenOn = now.Listening;
            }
            pause.Enabled = now.CanPause;
            undo.Enabled = now.CanUndo;
            clear.Enabled = now.CanClear;
            insert.Enabled = now.CanInsert;
            copy.Visibility = now.CanCopy ? ViewStates.Visible : ViewStates.Gone;
            if (shown?.Confirming != now.Confirming)
            {
                close.Text = Words.Get(now.Confirming == BoxAction.Close ? "Discard?" : "Close");
                insert.Text = Words.Get(now.Confirming == BoxAction.Insert ? "Insert here?" : "Insert");
            }
            if (shown?.Text != now.Text)
            {
                text.Text = OfflineDictation.Core.TextDirection.ForInsert(now.Text);
                scroll.Post(() => { if (_box == root) scroll.ScrollTo(0, Math.Max(0, text.Height - scroll.Height)); });
            }
            shown = now;
        }
    }

    private void Switch(SpeechLanguage language)
    {
        if (!LanguageReady(language)) return;
        _dictation?.SwitchTo(language);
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

    private LinearLayout NewBox(string title)
    {
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical, Background = Rounded(Look.Of(this).Card, 28), AccessibilityPaneTitle = title };
        root.SetPadding(Dp(14), Dp(14), Dp(14), Dp(14));
        root.SetClipToPadding(false);
        return root;
    }

    private (TextView Status, TextView Text, ScrollView Scroll) AddTextArea(LinearLayout root)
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
        return (status, text, scroll);
    }

    private bool Sideways => _windows!.CurrentWindowMetrics.Bounds is var b && b.Width() > b.Height();

    private bool BigText => Resources!.Configuration!.FontScale > 1.3f;

    private void AddKeys(LinearLayout root, params LinearLayout[] rows)
    {
        _keys = new LinearLayout(this);
        _keys.SetClipChildren(false);
        _keys.SetClipToPadding(false);
        foreach (var row in rows) _keys.AddView(row);
        root.AddView(_keys, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        ArrangeKeys();
    }

    /// <summary>On a phone on its side the keys share one row, so there is room for the text.</summary>
    private void ArrangeKeys()
    {
        if (_keys == null) return;
        bool side = Sideways;
        _keys.Orientation = side ? Orientation.Horizontal : Orientation.Vertical;
        for (int i = 0; i < _keys.ChildCount; i++)
            _keys.GetChildAt(i)!.LayoutParameters = side ? new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1) : new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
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
    private string KeptText()
    {
        try
        {
            if (!File.Exists(KeptFile)) return "";
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(KeptFile) < TimeSpan.FromDays(1)) return File.ReadAllText(KeptFile);
            File.Delete(KeptFile);
        }
        catch (IOException ex) { Log.Warn(Tag, "kept text not read: " + ex.GetType().Name); }
        return "";
    }

    private readonly Lock _keepLock = new();
    private int _keepNumber;

    void IDictationPlatform.Keep(string text)
    {
        int number = ++_keepNumber;
        _ = Task.Run(() =>
        {
            lock (_keepLock)
            {
                if (number != Volatile.Read(ref _keepNumber)) return;
                try
                {
                    if (text.Length == 0) File.Delete(KeptFile);
                    else File.WriteAllText(KeptFile, text);
                }
                catch (IOException ex) { Log.Warn(Tag, "text not kept: " + ex.GetType().Name); }
            }
        });
    }

    int IDictationPlatform.QuestionMs(int atLeast) =>
        Math.Max(atLeast, (GetSystemService(AccessibilityService) as AccessibilityManager)?.GetRecommendedTimeoutMillis(atLeast, ContentMode.Controls | ContentMode.Text) ?? atLeast);

    private void CopyText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        var clip = ClipData.NewPlainText("", OfflineDictation.Core.TextDirection.ForInsert(text));
        // Keeps the text out of the clipboard preview that Android shows on the screen.
        var secret = new PersistableBundle();
        secret.PutBoolean(ClipDescription.ExtraIsSensitive, true);
        clip!.Description!.Extras = secret;
        (GetSystemService(ClipboardService) as ClipboardManager)!.PrimaryClip = clip;
        Say(Words.Get("Copied"));
    }

    private void CloseBox()
    {
        _dictation = null;
        _keys = null;
        Remove(ref _box);
        _handler?.Post(UpdateBubble);
    }

    IStreamingRecognizer IDictationPlatform.OpenModel(SpeechLanguage language) => _models!.Open(language);

    IDisposable IDictationPlatform.StartMic(Func<float[], bool> heard, Action<MicProblem> problem) => new MicSource(heard, problem);

    void IDictationPlatform.Post(Action action, int delayMs) => _handler!.PostDelayed(action, delayMs);

    long IDictationPlatform.NowMs => SystemClock.ElapsedRealtime();

    void IDictationPlatform.Insert(string draft, bool allowOtherField, string unconfirmed, Action<InsertResult> done)
    {
        var decision = InsertRules.Decide(_target, Field(), draft);
        if (decision == InsertDecision.AskFieldChanged && allowOtherField) decision = InsertDecision.Insert;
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
            return;
        }
        _ = Task.Run(async () =>
        {
            var result = InsertResult.NotConfirmed;
            try
            {
                string left = draft;
                if (unconfirmed.Length > 0)
                {
                    // The last try was not confirmed. Add only what did not arrive, so nothing is written twice.
                    left = InsertRules.Missing(Before(connection!, OfflineDictation.Core.TextDirection.ForInsert(unconfirmed).Length), unconfirmed, draft);
                    if (left.Length == 0)
                    {
                        Log.Info(Tag, "insert was already there");
                        done(InsertResult.Arrived);
                        return;
                    }
                }
                string text = left == draft ? InsertRules.Prepare(Before(connection!, 1) ?? "", draft) : left;
                connection!.CommitText(text, 1, null);
                for (int i = 0; i < 12 && result != InsertResult.Arrived; i++)
                {
                    await Task.Delay(50).ConfigureAwait(false);
                    if (InsertRules.Arrived(Before(connection, text.Length), text)) result = InsertResult.Arrived;
                }
                Log.Info(Tag, $"insert length={text.Length} result={result}");
            }
            catch (Exception ex) { Log.Error(Tag, "insert failed: " + ex.GetType().Name); }
            done(result);
        });
    }

    private static string? Before(Android.AccessibilityServices.InputMethod.AccessibilityInputConnection connection, int length)
    {
        var s = connection.GetSurroundingText(length, 0, 0);
        return s?.TextFormatted?.ToString() is { } t ? t[..Math.Clamp(s.SelectionStart, 0, t.Length)] : null;
    }

    private void Remove<T>(ref T? view) where T : View
    {
        if (view == null) return;
        _windows?.RemoveViewImmediate(view);
        view.Dispose();
        view = null;
    }

    private static WindowManagerLayoutParams Layout(int width, int height) => new(
        width, height, WindowManagerTypes.AccessibilityOverlay, WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchModal, Format.Translucent);

    private LinearLayout Row(params PressButton[] buttons)
    {
        // Very large text gets one key per line; words would be cut otherwise.
        bool stack = BigText && buttons.Length > 2 && !Sideways;
        var row = new LinearLayout(this) { Orientation = stack ? Orientation.Vertical : Orientation.Horizontal };
        // Lets the soft shadows show outside the row.
        row.SetClipChildren(false);
        row.SetClipToPadding(false);
        foreach (var button in buttons)
        {
            button.SetMinimumHeight(Dp(48));
            var lp = stack ? new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) : new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1);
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

    private PressButton MakeButton(string text, KeyStyle style, Action click, float textSize = 15, bool raised = true, int insetDp = 0)
    {
        var b = new PressButton(this, text, textSize, style, raised, insetDp);
        b.Click += (_, _) =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            click();
            if (clock.ElapsedMilliseconds > 16) Log.Warn(Tag, $"slow button {text}: {clock.ElapsedMilliseconds} ms");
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

    private int Dp(int value) => (int)(value * Resources!.DisplayMetrics!.Density);
}
