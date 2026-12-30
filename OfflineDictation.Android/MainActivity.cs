using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Widget;
using OfflineDictation.Core;
using Action = System.Action;

namespace OfflineDictation.Droid;

/// <summary>The setup screen. It has no card in recent apps: swiping that card away makes Xiaomi kill the bubble, even when it is padlocked.</summary>
[Activity(Name = "com.offlinedictation.app.MainActivity", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask, ExcludeFromRecents = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize,
    Theme = "@android:style/Theme.DeviceDefault.DayNight")]
public sealed class MainActivity : Activity, ISetupPlatform
{
    /// <summary>Set when a T icon was tapped before the folder was allowed: ask at once, then go back to WhatsApp.</summary>
    public const string AskFolder = "askFolder";
    /// <summary>Set when the user tapped "Fix it" on the bubble's alert: go straight to the fix.</summary>
    public const string FixNow = "fixNow";
    private const int PickFolder = 2;
    private const string VoiceNotes = "primary:Android/media/com.whatsapp/WhatsApp/Media/WhatsApp Voice Notes";

    private readonly Handler _handler = new(Looper.MainLooper!);
    private SetupViewModel? _setup;
    private SetupState? _shown;
    private ISharedPreferences? _settings;
    private LinearLayout? _status, _options, _ready;
    private Look _look = null!;
    private bool _tell, _askFolder, _goBack, _fixNow, _fromChat;

    internal static bool InFront { get; private set; }

    /// <summary>True while the user is in the phone's settings to switch the bubble on.</summary>
    internal static bool WaitsForService { get; private set; }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        RequestWindowFeature(WindowFeatures.NoTitle);
        DictationService.FollowPhoneLanguage(this);
        _look = Look.Of(this);
        _settings = GetSharedPreferences("settings", FileCreationMode.Private);
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };
        page.SetPadding(Dp(20), Dp(16), Dp(20), Dp(24));
        page.AddView(Label("Offline Dictation", 26, _look.Ink, bold: true, heading: true));
        // A screen reader says by itself what a repair is doing.
        _status = new LinearLayout(this) { Orientation = Orientation.Vertical, AccessibilityLiveRegion = AccessibilityLiveRegion.Polite };
        _status.SetClipToPadding(false);
        page.AddView(_status, CardPlace());
        // Shown only when nothing is wrong, so there is never more than one thing to do.
        _ready = new LinearLayout(this) { Orientation = Orientation.Vertical, Visibility = ViewStates.Gone };
        // Not a hint: that goes away with the first word, and the field would have no name.
        var name = Label(Words.Get("Try it here"), 16, _look.Ink, bold: true);
        name.LabelFor = 1001;
        _ready.AddView(name, CardPlace());
        _ready.AddView(new EditText(this) { TextSize = 20, Id = 1001 });
        var title = Label(Words.Get("Settings"), 20, _look.Ink, bold: true, heading: true);
        title.SetPadding(0, Dp(18), 0, 0);
        _ready.AddView(title);
        _options = new LinearLayout(this) { Orientation = Orientation.Vertical };
        _ready.AddView(_options);
        _ready.AddView(SideCard(), CardPlace());
        _ready.AddView(VolumeCard(), CardPlace());
        page.AddView(_ready);
        var scroll = new ScrollView(this) { Focusable = true, FocusableInTouchMode = true };
        scroll.SetBackgroundColor(_look.Page);
        scroll.AddView(page);
        scroll.SetOnApplyWindowInsetsListener(new Insets());
        SetContentView(scroll);
        // Otherwise the phone draws its own light strip behind the navigation buttons.
        Window!.NavigationBarContrastEnforced = false;
#pragma warning disable CA1422 // Newer phones ignore it and show the page's own colour.
        Window.SetNavigationBarColor(_look.Page);
#pragma warning restore CA1422
        const int bars = (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars);
        Window.InsetsController?.SetSystemBarsAppearance(_look.Dark ? 0 : bars, bars);
        _setup = new SetupViewModel(this);
        _setup.Changed += Show;
        if (savedInstanceState == null) Asked(Intent);
#if TEST_AUDIO
        TestPassword(Intent);
#endif
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        Asked(intent);
#if TEST_AUDIO
        TestPassword(intent);
#endif
    }

#if TEST_AUDIO
    /// <summary>Test builds: adb shell am start ... --ez password true turns the field into a password field. Never force-stop for it: that switches the bubble off.</summary>
    private void TestPassword(Intent? intent)
    {
        if (intent?.HasExtra("password") != true) return;
        FindViewById<EditText>(1001)!.InputType = Android.Text.InputTypes.ClassText | (intent.GetBooleanExtra("password", false) ? Android.Text.InputTypes.TextVariationPassword : 0);
    }
#endif

    private void Asked(Intent? intent)
    {
        if (intent?.GetBooleanExtra(FixNow, false) == true) _fixNow = _fromChat = true;
        if (intent?.GetBooleanExtra(AskFolder, false) != true || WhatsAppNotes.Folder(this) != null) return;
        // Asked in OnResume: opening this screen ends every guide, also one that started a moment before.
        _goBack = _askFolder = true;
    }

    protected override void OnResume()
    {
        base.OnResume();
        WaitsForService = false;
        InFront = _tell = true;
        DictationService.Current?.StopHelp();
        Guard.HideSteps(this);
        // After a repair that failed the user goes on by hand; trying again each time would only make them wait.
        if (DictationService.Current == null && Guard.State != BubbleRepair.Failed) _ = Guard.Check(ApplicationContext!, "setup screen");
        if (_askFolder)
        {
            _askFolder = false;
            ChooseFolder();
        }
        Follow();
    }

    protected override void OnPause()
    {
        base.OnPause();
        InFront = false;
        _handler.RemoveCallbacks(Follow);
    }

    protected override void OnStop()
    {
        base.OnStop();
        // Opened later from the launcher, it must stay open.
        if (!WaitsForService && !IsChangingConfigurations && DictationService.Current?.Helping != true) _fromChat = _fixNow = false;
    }

    /// <summary>While this screen is in front it always shows the truth, also when the phone or the guard changes something.</summary>
    private void Follow()
    {
        if (!InFront) return;
        _setup!.Refresh();
        _showSide?.Invoke();
        _handler.PostDelayed(Follow, 1000);
    }

    private void Show(SetupState now)
    {
        if (IsDestroyed) return;
        if (_tell)
        {
            // For the installer: the app's own word on what is still wrong.
            _tell = false;
            Android.Util.Log.Info("OfflineDictation", $"setup problems=[{string.Join(',', now.Problems.Select(p => p.Step))}] on=[{string.Join(',', now.Options.Where(o => o.On == true).Select(o => o.Step))}]");
        }
        bool sameProblems = _shown != null && _shown.Problems.Select(p => p.Title).SequenceEqual(now.Problems.Select(p => p.Title));
        // A line that only changes its switch stays, so a keyboard or screen reader does not lose its place.
        bool sameLines = _shown != null && _shown.Options.Select(o => o with { On = o.On == null ? null : true }).SequenceEqual(now.Options.Select(o => o with { On = o.On == null ? null : true }));
        _shown = now;
        if (!sameProblems)
        {
            _status!.RemoveAllViews();
            if (now.Problem is { } problem) ShowProblem(now.Headline, problem);
            else ShowReady(now.Headline);
            _ready!.Visibility = now.Problem == null ? ViewStates.Visible : ViewStates.Gone;
        }
        if (sameLines)
            foreach (var option in now.Options) _switches.GetValueOrDefault(option.Step)?.Invoke(option.On == true);
        else
        {
            _options!.RemoveAllViews();
            _switches.Clear();
            foreach (var option in now.Options) AddOption(option);
        }
        // While the app repairs the bubble by itself, the fix waits for the result.
        if (_fixNow && now.Problem is { Busy: false })
        {
            _fixNow = false;
            _setup!.Fix(now.Problem);
        }
        else if (now.Problem == null) _fixNow = false;
        if (_fromChat && now.Problem == null)
        {
            // Everything is right again: back to the chat.
            _fromChat = false;
            FinishAndRemoveTask();
        }
    }

    private void ShowReady(string headline)
    {
        _status!.Background = Card(Look.Good);
        _status.SetPadding(Dp(20), Dp(18), Dp(20), Dp(18));
        _status.AddView(Label("✓  " + headline, 22, Look.OnGood, bold: true, heading: true));
        _status.AddView(Label(Words.Get("Tap a text field, then the blue bubble."), 17, Look.OnGood));
    }

    private void ShowProblem(string headline, SetupProblem problem)
    {
        _status!.Background = Card(_look.Card);
        _status.SetPadding(Dp(20), Dp(18), Dp(20), Dp(20));
        _status.AddView(Label(headline, 16, _look.Warn, bold: true));
        var title = Label(problem.Title, 24, _look.Ink, bold: true, heading: true);
        title.SetPadding(0, Dp(6), 0, Dp(4));
        _status.AddView(title);
        _status.AddView(Label(problem.Why, 17, _look.Soft));
        var fix = new PressButton(this, Words.Get("Fix it"), 19, KeyStyle.Primary);
        fix.Click += (_, _) => _setup!.Fix(problem);
        fix.SetMinimumHeight(Dp(56));
        fix.Enabled = !problem.Busy;
        var place = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        place.SetMargins(0, Dp(16), 0, 0);
        _status.AddView(fix, place);
        // The bubble's own arrow shows the way. Only without the bubble must the steps be read here.
        if (problem.Step != SetupStep.Accessibility)
        {
            if (DictationService.Current != null)
            {
                _status.AddView(Spaced(Label(Words.Get("Follow the arrow."), 17, _look.Soft), 12));
                return;
            }
        }
        if (problem.How.Count > 0) _status.AddView(Spaced(Label(Words.Get("Then:"), 17, _look.Soft), 14));
        for (int i = 0; i < problem.How.Count; i++)
            _status.AddView(Spaced(Label(problem.How.Count == 1 ? problem.How[i] : $"{i + 1}.  {problem.How[i]}", 19, _look.Ink, bold: true), 8));
        if (!problem.MayBeGrey) return;
        // Android greys the switch out for apps that did not come from a store.
        var grey = new PressButton(this, Words.Get("Switch is grey?"), 15, KeyStyle.Neutral);
        grey.SetMinimumHeight(Dp(48));
        grey.Click += (_, _) => Start(new Intent(Settings.ActionApplicationDetailsSettings, Me()));
        _status.AddView(grey, CardPlace());
        _status.AddView(Spaced(Label(Words.Get("Tap ⋮ at the top, then Allow restricted settings."), 15, _look.Soft), 8));
    }

    private TextView Spaced(TextView label, int top)
    {
        label.SetPadding(0, Dp(top), 0, 0);
        return label;
    }

    private readonly Dictionary<SetupStep, Action<bool>> _switches = [];

    private void AddOption(SetupOption option)
    {
        var line = new LinearLayout(this) { Orientation = Orientation.Horizontal, Background = option.On == null ? Card(_look.Card) : FocusCard() };
        line.SetGravity(GravityFlags.CenterVertical);
        line.SetPadding(Dp(16), Dp(12), Dp(16), Dp(12));
        line.SetMinimumHeight(Dp(56));
        var words = new LinearLayout(this) { Orientation = Orientation.Vertical };
        words.SetPadding(0, 0, Dp(8), 0);
        words.AddView(Label(option.Title, 16, _look.Ink, bold: true));
        words.AddView(Label(option.Detail, 14, _look.Soft));
        line.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
        if (option.On is { } on)
        {
            // Shows only what is true. The tap opens or changes the setting, and the switch follows when that worked.
            var toggle = new Switch(this) { Checked = on, Clickable = false, Focusable = false, ImportantForAccessibility = ImportantForAccessibility.No };
            line.AddView(toggle);
            line.Click += (_, _) => _setup!.Choose(option);
            var spoken = new SwitchLine { On = on };
            line.SetAccessibilityDelegate(spoken);
            _switches[option.Step] = now =>
            {
                if (toggle.Checked == now) return;
                toggle.Checked = spoken.On = now;
                line.SendAccessibilityEvent(Android.Views.Accessibility.EventTypes.WindowContentChanged);
            };
        }
        _options!.AddView(line, CardPlace());
    }

    /// <summary>The whole line is one switch for a screen reader.</summary>
    private sealed class SwitchLine : View.AccessibilityDelegate
    {
        public bool On { get; set; }

        public override void OnInitializeAccessibilityNodeInfo(View host, Android.Views.Accessibility.AccessibilityNodeInfo info)
        {
            base.OnInitializeAccessibilityNodeInfo(host, info);
            info.ClassName = "android.widget.Switch";
            info.Checkable = true;
#pragma warning disable CA1422 // Its replacement needs Android 16.
            info.Checked = On;
#pragma warning restore CA1422
        }
    }

    private Action? _showSide;

    /// <summary>Left or right for the bubble, for people who cannot drag it.</summary>
    private View SideCard()
    {
        var card = new LinearLayout(this) { Orientation = Orientation.Vertical, Background = Card(_look.Card) };
        card.SetPadding(Dp(16), Dp(12), Dp(16), Dp(12));
        card.AddView(Label(Words.Get("Bubble side"), 16, _look.Ink, bold: true));
        // Always the real left and right, also in Hebrew.
        var track = new LinearLayout(this) { Orientation = Orientation.Horizontal, LayoutDirection = Android.Views.LayoutDirection.Ltr };
        track.SetClipToPadding(false);
        PressButton Side(string text, int right)
        {
            var key = new PressButton(this, text, 15, KeyStyle.Neutral);
            key.SetMinimumHeight(Dp(48));
            key.Click += (_, _) =>
            {
                _settings!.Edit()!.PutInt(DictationService.BubbleRight, right)!.Apply();
                _showSide!();
                DictationService.Current?.BubbleMoved();
            };
            var place = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1);
            place.SetMargins(Dp(4), Dp(8), Dp(4), Dp(4));
            track.AddView(key, place);
            return key;
        }
        var left = Side(Words.Get("Left"), BubbleSide.LeftEdge);
        var other = Side(Words.Get("Right"), Dp(8));
        card.AddView(track);
        bool? shown = null;
        _showSide = () =>
        {
            bool isLeft = BubbleSide.IsLeft(_settings!.GetInt(DictationService.BubbleRight, Dp(8)), WindowManager!.CurrentWindowMetrics.Bounds.Width(), Dp(56));
            if (isLeft == shown) return;
            shown = isLeft;
            foreach (var (key, on) in new[] { (left, isLeft), (other, !isLeft) })
            {
                key.SetStyle(on ? KeyStyle.Hebrew : KeyStyle.Neutral);
                key.Selected = on;
            }
        };
        _showSide();
        return card;
    }

    private View VolumeCard()
    {
        ClickSound.Load(this);
        var card = new LinearLayout(this) { Orientation = Orientation.Vertical, Background = Card(_look.Card) };
        card.SetPadding(Dp(16), Dp(12), Dp(16), Dp(12));
        var title = Label("", 16, _look.Ink, bold: true);
        card.AddView(title);
        card.AddView(Label(Words.Get("Silent in silent mode."), 14, _look.Soft));
        var slider = new SeekBar(this) { Max = 100, Progress = ClickSound.Volume, ContentDescription = Words.Get("Click sound volume") };
        slider.SetPadding(Dp(8), Dp(14), Dp(8), Dp(14));
        bool touched = false;
        slider.StartTrackingTouch += (_, _) => touched = true;
        slider.ProgressChanged += (_, e) =>
        {
            Name(e.Progress);
            // A screen reader or a keyboard changes it without a touch, so there is no end of touch to wait for.
            if (e.FromUser && !touched) Save();
        };
        slider.StopTrackingTouch += (_, _) =>
        {
            touched = false;
            Save();
        };
        card.AddView(slider);
        Name(slider.Progress);
        return card;

        void Name(int percent) => title.Text = Words.Get("Click sound: {0}", ClickVolume.Label(percent));

        void Save()
        {
            ClickSound.Volume = slider.Progress;
            ClickSound.Play();
        }
    }

    /// <summary>A card with a ring while a keyboard has it selected.</summary>
    private StateListDrawable FocusCard()
    {
        var states = new StateListDrawable();
        var focused = Card(_look.Card);
        focused.SetStroke(Dp(Look.FocusDp), _look.Ink);
        states.AddState([Android.Resource.Attribute.StateFocused], focused);
        states.AddState([], Card(_look.Card));
        return states;
    }

    private GradientDrawable Card(Color color)
    {
        var card = new GradientDrawable();
        card.SetColor(color);
        card.SetCornerRadius(Dp(20));
        return card;
    }

    private LinearLayout.LayoutParams CardPlace()
    {
        var place = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        place.SetMargins(0, Dp(10), 0, 0);
        return place;
    }

    private TextView Label(string text, float size, Color color, bool bold = false, bool heading = false)
    {
        // The side follows the phone's language, also for a text in English letters.
        var label = new TextView(this) { Text = text, TextSize = size, TextDirection = Android.Views.TextDirection.Locale, AccessibilityHeading = heading };
        label.SetTextColor(color);
        if (bold) label.SetTypeface(null, TypefaceStyle.Bold);
        return label;
    }

    private int Dp(int value) => (int)(value * Resources!.DisplayMetrics!.Density);

    void ISetupPlatform.Post(Action action) => _handler.Post(action);

    Task<SetupFacts> ISetupPlatform.ReadFacts() => Task.Run(() => PhoneFacts.Read(this));

    PhoneNames ISetupPlatform.Names => _names ??= PhoneFacts.Names(this);

    private PhoneNames? _names;

    void ISetupPlatform.Open(SetupStep step)
    {
        if (step == SetupStep.Accessibility && SetupViewModel.FixBubble(Guard.SwitchedOn(this), Guard.MayRepair(this), Guard.State) is var way && way != BubbleFix.OpenPage)
        {
            if (way == BubbleFix.Repair) _ = Guard.Check(ApplicationContext!, "fix");
            // Asked again when the repair ends: if it failed, the phone's page opens by itself.
            _fixNow = true;
            _setup!.Refresh();
            return;
        }
        _asking = false;
        bool opened = step switch
        {
            SetupStep.Microphone => Ask(Android.Manifest.Permission.RecordAudio, "seenMicrophone"),
            SetupStep.Alerts => Ask(Android.Manifest.Permission.PostNotifications, "seenAlerts")
                || Start(new Intent(Settings.ActionAppNotificationSettings).PutExtra(Settings.ExtraAppPackage, PackageName)!),
            SetupStep.Accessibility => Start(new Intent(Settings.ActionAccessibilitySettings)),
            // Xiaomi answers this with its own battery page for this app.
            SetupStep.Battery => Start(new Intent(Settings.ActionRequestIgnoreBatteryOptimizations, Me())),
            SetupStep.Autostart => Start(new Intent().SetComponent(new ComponentName("com.miui.securitycenter", "com.miui.permcenter.autostart.AutoStartManagementActivity"))!),
            SetupStep.WhatsAppIcons => ToggleIcons(),
            SetupStep.VoiceNoteFolder => ToggleFolder(),
            _ => true,
        };
        if (!opened) Start(new Intent(Settings.ActionApplicationDetailsSettings, Me()));
        WaitsForService = step == SetupStep.Accessibility;
        if (WaitsForService) _ = Guard.LeadToSwitch(ApplicationContext!);
        else if (step is SetupStep.Microphone or SetupStep.Alerts or SetupStep.Battery or SetupStep.Autostart) DictationService.Current?.HelpFix(step, _asking);
    }

    private bool _asking;

    private Android.Net.Uri Me() => Android.Net.Uri.Parse("package:" + PackageName)!;

    private bool Start(Intent intent)
    {
        try
        {
            StartActivity(intent);
            return true;
        }
        catch (Exception ex) when (ex is ActivityNotFoundException or Java.Lang.SecurityException) { return false; }
    }

    private bool Ask(string permission, string seen)
    {
        // After two refusals Android no longer shows the question, so go to the phone's own page.
        if (_settings!.GetBoolean(seen, false) && !ShouldShowRequestPermissionRationale(permission)) return false;
        _settings.Edit()!.PutBoolean(seen, true)!.Apply();
        RequestPermissions([permission], 1);
        return _asking = true;
    }

    private bool ToggleIcons()
    {
        WhatsAppNotes.SetIcons(this, !WhatsAppNotes.IconsOn(this));
        _setup!.Refresh();
        return true;
    }

    private bool ToggleFolder()
    {
        if (WhatsAppNotes.Folder(this) is { } allowed)
        {
            ContentResolver!.ReleasePersistableUriPermission(allowed, ActivityFlags.GrantReadUriPermission);
            _setup!.Refresh();
            return true;
        }
        ChooseFolder();
        return true;
    }

    private void ChooseFolder()
    {
        var start = DocumentsContract.BuildDocumentUri("com.android.externalstorage.documents", VoiceNotes);
        var pick = new Intent(Intent.ActionOpenDocumentTree).PutExtra(DocumentsContract.ExtraInitialUri, start)!;
        pick.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantPersistableUriPermission);
        StartActivityForResult(pick, PickFolder);
        DictationService.Current?.HelpFix(SetupStep.VoiceNoteFolder);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != PickFolder) return;
        var folder = resultCode == Result.Ok ? data?.Data : null;
        bool allowed = folder != null && Allow(folder), wrong = folder != null && !allowed;
        DictationService.Current?.StopHelp();
        if (wrong && !_goBack) DictationService.Current?.Say(Words.Get("Wrong folder. Turn on Voice note access again"));
        if (!_goBack) return;
        _goBack = false;
        DictationService.Current?.FolderAnswered(allowed, wrong);
        FinishAndRemoveTask();
    }

    private bool Allow(Android.Net.Uri folder)
    {
        if (DocumentsContract.GetTreeDocumentId(folder) != VoiceNotes) return false;
        ContentResolver!.TakePersistableUriPermission(folder, ActivityFlags.GrantReadUriPermission);
        _setup!.Refresh();
        return true;
    }

    private sealed class Insets : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View view, WindowInsets insets)
        {
            var bars = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.Ime() | WindowInsets.Type.DisplayCutout());
            view.SetPadding(bars.Left, bars.Top, bars.Right, bars.Bottom);
            return insets;
        }
    }
}
