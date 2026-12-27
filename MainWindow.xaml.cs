using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CS2RegionPicker;

public partial class MainWindow : Window
{

    public enum RuleState { Unknown, Allowed, Blocked, Error }

    public partial class PopItem : INotifyPropertyChanged
    {
        public List<(string Code, List<string> Ips)> SubPops { get; set; } = new();
        public string Desc { get; set; } = "";

        public string CodeText => string.Join(", ", SubPops.Select(s => s.Code));
        public List<string> AllIps => SubPops.SelectMany(s => s.Ips).Distinct().ToList();
        public string PrimaryCode => SubPops.Count > 0 ? SubPops[0].Code : "";

        public string CountryCode => Flags.Country(PrimaryCode) ?? "";
        public bool HasCountry => !string.IsNullOrEmpty(CountryCode);

        public string? FlagPath => HasCountry
            ? $"pack://application:,,,/flags/{CountryCode.ToLowerInvariant()}.png"
            : null;

        public (double Lat, double Lon)? Coord { get; set; }

        bool _allowed = true;
        public bool IsAllowed
        {
            get => _allowed;
            set { _allowed = value; NotifyState(); }
        }

        RuleState _actual;
        public RuleState Actual
        {
            get => _actual;
            set { _actual = value; NotifyState(); }
        }

        bool _scopePending;
        public bool ScopePending
        {
            get => _scopePending;
            set { if (_scopePending != value) { _scopePending = value; NotifyState(); } }
        }
        public bool HasIssue => Actual is RuleState.Error or RuleState.Unknown;
        public bool IsPending => !HasIssue && (IsAllowed == (Actual == RuleState.Blocked)
            || (ScopePending && !IsAllowed));

        public string StateText => Loc.T(Actual == RuleState.Unknown ? "unknown" :
            Actual == RuleState.Error ? "rule_error" : IsPending ? "state_pending" :
            IsAllowed ? "state_allowed" : "state_blocked");

        public Brush StateBrush => Actual == RuleState.Unknown ? Muted :
            Actual == RuleState.Error ? Medium : IsPending ? Pending : IsAllowed ? Allowed : Blocked;

        void NotifyState()
        {
            Notify(nameof(IsAllowed));
            Notify(nameof(Actual));
            Notify(nameof(IsPending));
            Notify(nameof(StateText));
            Notify(nameof(StateBrush));
        }

        void Notify(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
        public event PropertyChangedEventHandler? PropertyChanged;

        static Brush Good => ColorResource("Success");
        static Brush Medium => ColorResource("Warning");
        static Brush Bad => ColorResource("Error");
        static Brush Muted => ColorResource("TextSecondary");
        static Brush Allowed => Good;
        static Brush Blocked => Bad;
        static Brush Pending => ColorResource("Pending");

        public void RefreshColors()
        {
            Notify(nameof(StateBrush));
            Notify(nameof(PingBrush));
        }
    }

    static Brush ColorResource(string key) => (Brush)Application.Current.Resources[key];

    readonly List<PopItem> _pops = new();
    AppSettings S => App.Settings;
    bool? _isDark;
    bool _syncingTheme;
    bool _busy;

    public MainWindow() : this(false) { }

    internal MainWindow(bool preview)
    {
        _started = preview;
        InitializeComponent();
        MinHeight = Math.Min(MinHeight, SystemParameters.WorkArea.Height);
        MinWidth = Math.Min(MinWidth, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);

        if (!preview) Updater.CleanupOldVersion();

        RefreshTheme();
        _scope = S.Scope.Copy();
        _policy = S.Policy.Copy();
        InitLanguage();

        InitWorkspace();
        Map.PopClicked += OnMapPopClicked;

        var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        if (v != null)
        {
            string ver = v.Major + "." + v.Minor + "." + v.Build;
            TitleVersion.Text = "  v" + ver;
            AboutVersion.Text = "Version " + ver;
        }

        InitAppliedPanel();
        if (!preview) InitTray();
        SyncPickerToggle();
        UpdatePickerUi();
    }

    Updater.ReleaseInfo? _pendingUpdate;
    bool _updateBusy;

    async void Update_Click(object s, RoutedEventArgs e)
    {
        if (_updateBusy) return;
        _updateBusy = true;
        UpdateBtn.IsEnabled = false;

        try
        {
            if (_pendingUpdate == null)
            {
                UpdateStatus.Visibility = Visibility.Visible;
                UpdateStatus.Text = Loc.T("update_checking");

                var info = await Updater.CheckAsync();

                if (info == null)
                {
                    UpdateStatus.Text = Loc.T("update_failed", "Unexpected Response");
                    Updater.OpenReleasesPage();
                }
                else if (info.Version <= Updater.Current)
                {
                    UpdateStatus.Text = Loc.T("update_uptodate");
                }
                else if (info.ExeUrl == null)
                {
                    UpdateStatus.Text = Loc.T("update_available", info.Version) + " " + Loc.T("unsigned");
                }
                else
                {
                    _pendingUpdate = info;
                    UpdateStatus.Text = Loc.T("update_available", info.Version);
                    UpdateBtn.Content = Loc.T("update_download", info.Version);
                }
            }
            else
            {
                var progress = new Progress<int>(p =>
                    UpdateStatus.Text = Loc.T("update_downloading", p));
                UpdateStatus.Visibility = Visibility.Visible;
                UpdateStatus.Text = Loc.T("update_downloading", 0);

                await Updater.DownloadAndInstallAsync(_pendingUpdate.ExeUrl!, progress,
                    () => UpdateStatus.Text = Loc.T("update_installing"));
            }
        }
        catch (Exception ex)
        {
            UpdateStatus.Visibility = Visibility.Visible;
            UpdateStatus.Text = Loc.T("update_failed", ex.Message);
            _pendingUpdate = null;
            UpdateBtn.Content = Loc.T("update_check");
        }
        finally
        {
            _updateBusy = false;
            UpdateBtn.IsEnabled = true;
        }
    }

    bool _panelDrag;
    Point _panelDragStart;
    double _panelStartX, _panelStartY;

    bool _panelResizing;
    Point _panelResizeStart;
    double _panelStartW, _panelStartH;

    void InitAppliedPanel()
    {
        if (S.PanelW >= 170) AppliedPanel.Width = S.PanelW;
        if (S.PanelH >= 60)  AppliedScroll.MaxHeight = S.PanelH;

        MapHost.SizeChanged += (_, _) => ClampPanel();
        AppliedPanel.SizeChanged += (_, _) => ClampPanel();

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (S.PanelX >= 0 && S.PanelY >= 0)
            {
                PanelPos.X = S.PanelX;
                PanelPos.Y = S.PanelY;
            }
            else
            {
                ResetPanelPosition();
            }
            ClampPanel();
        }), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    void ResetPanelPosition()
    {

        PanelPos.X = 12;
        PanelPos.Y = Math.Max(0, MapHost.ActualHeight - AppliedPanel.ActualHeight - 12);
    }

    void PanelDrag_Down(object s, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {

            AppliedPanel.Width = 238;
            AppliedScroll.MaxHeight = 180;
            AppliedPanel.UpdateLayout();
            ResetPanelPosition();
            SavePanel();
            e.Handled = true;
            return;
        }

        _panelDrag = true;
        _panelDragStart = e.GetPosition(MapHost);
        _panelStartX = PanelPos.X;
        _panelStartY = PanelPos.Y;
        ((UIElement)s).CaptureMouse();
        e.Handled = true;
    }

    void PanelDrag_Move(object s, MouseEventArgs e)
    {
        if (!_panelDrag) return;
        Point p = e.GetPosition(MapHost);
        PanelPos.X = _panelStartX + (p.X - _panelDragStart.X);
        PanelPos.Y = _panelStartY + (p.Y - _panelDragStart.Y);
        ClampPanel();
    }

    void PanelDrag_Up(object s, MouseButtonEventArgs e)
    {
        if (!_panelDrag) return;
        _panelDrag = false;
        ((UIElement)s).ReleaseMouseCapture();
        SavePanel();
        e.Handled = true;
    }

    void PanelResize_Down(object s, MouseButtonEventArgs e)
    {
        _panelResizing = true;
        _panelResizeStart = e.GetPosition(MapHost);
        _panelStartW = AppliedPanel.ActualWidth;
        _panelStartH = AppliedScroll.MaxHeight;
        ((UIElement)s).CaptureMouse();
        e.Handled = true;
    }

    void PanelResize_Move(object s, MouseEventArgs e)
    {
        if (!_panelResizing) return;
        Point p = e.GetPosition(MapHost);
        AppliedPanel.Width      = Math.Max(170, Math.Min(480, _panelStartW + (p.X - _panelResizeStart.X)));
        AppliedScroll.MaxHeight = Math.Max(60,  Math.Min(560, _panelStartH + (p.Y - _panelResizeStart.Y)));
    }

    void PanelResize_Up(object s, MouseButtonEventArgs e)
    {
        if (!_panelResizing) return;
        _panelResizing = false;
        ((UIElement)s).ReleaseMouseCapture();
        AppliedPanel.UpdateLayout();
        ClampPanel();
        SavePanel();
        e.Handled = true;
    }

    void ClampPanel()
    {
        if (MapHost.ActualWidth < 50 || MapHost.ActualHeight < 50) return;
        double w = AppliedPanel.ActualWidth, h = AppliedPanel.ActualHeight;
        PanelPos.X = Math.Max(0, Math.Min(Math.Max(0, MapHost.ActualWidth - w), PanelPos.X));
        PanelPos.Y = Math.Max(0, Math.Min(Math.Max(0, MapHost.ActualHeight - h), PanelPos.Y));
    }

    void SavePanel()
    {
        S.PanelX = PanelPos.X;
        S.PanelY = PanelPos.Y;
        S.PanelW = AppliedPanel.ActualWidth;
        S.PanelH = AppliedScroll.MaxHeight;
        S.Save();
    }

    void Settings_Click(object s, RoutedEventArgs e)
    {
        ReadStartup();
        SettingsOverlay.Visibility = Visibility.Visible;
    }

    bool _langInit;

    void InitLanguage()
    {
        Loc.Set(S.Language);

        LangCombo.ItemsSource = Loc.Languages;
        LangCombo.SelectedItem = Loc.Languages.Find(l => l.Code == Loc.Current) ?? Loc.Languages[0];
        _langInit = true;

        ApplyLanguage();
    }

    void Lang_Changed(object s, SelectionChangedEventArgs e)
    {
        if (!_langInit) return;
        if (LangCombo.SelectedItem is not Loc.Language lang) return;
        if (lang.Code == Loc.Current) return;

        Loc.Set(lang.Code);
        S.Language = lang.Code;
        S.Save();

        LogBox.Document.Blocks.Clear();

        ApplyLanguage();
    }

    void ApplyLanguage()
    {
        FlowDirection = FlowDirection.LeftToRight;

        LogBox.FlowDirection = Loc.IsRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        ShowScope();
        RegionLanguage();
        PreferenceLabels();
        SettingsBtn.Content = Loc.T("settings");
        AboutBtn.Content    = Loc.T("about");
        SyncPickerToggle();

        if (!_updateBusy)
        {
            if (_pendingUpdate != null)
            {
                UpdateBtn.Content = Loc.T("update_download", _pendingUpdate.Version);
                UpdateStatus.Text = Loc.T("update_available", _pendingUpdate.Version);
                UpdateStatus.Visibility = Visibility.Visible;
            }
            else
            {
                UpdateBtn.Content = Loc.T("update_check");
                UpdateStatus.Visibility = Visibility.Collapsed;
            }
        }

        RegionsTab.Text = PageTitle.Text = Loc.T("regions");
        MapHint.Text = Loc.T("map_hint");
        FindLabel.Content = Loc.T("find");
        ActivityLabel.Text = Loc.T("activity");
        UpdateSummary();
        IssueLabel.Text = "! " + Loc.T("rule_error") + "    ? " + Loc.T("unknown");
        SearchPlaceholder.Text = Loc.T("search_placeholder");
        AllBtn.Content  = Loc.T("mark_all");
        NoneBtn.Content = Loc.T("unmark_all");

        LockBadgeText.Text = Loc.T("busy_badge");

        ActiveTitle.Text    = Loc.T("selection");
        AppliedEmpty.Text   = Loc.T("empty_selection");

        SettingsTitle.Text  = Loc.T("settings_title");
        _syncingTheme = true;
        ThemeCombo.ItemsSource = new[] { Loc.T("theme_system"), Loc.T("theme_light"), Loc.T("theme_dark") };
        ThemeCombo.SelectedIndex = S.DarkMode switch { null => 0, false => 1, true => 2 };
        _syncingTheme = false;
        ThemeLabel.Text     = Loc.T("appearance");
        ThemeSubLabel.Text  = Loc.T("appearance_sub");
        LangLabel.Text      = Loc.T("language");
        LangSubLabel.Text   = Loc.T("language_sub");

        AboutTitleText.Text = Loc.T("created_by");
        AboutBlurb.Text     = Loc.T("about_blurb");

        if (_pops.Count > 0)
        {
            RefreshAppliedPanel();
            Map.SetPops(_pops);
            ResultsList.Items.Refresh();
        }
    }
    void SettingsClose_Click(object s, RoutedEventArgs e) => SettingsOverlay.Visibility = Visibility.Collapsed;
    void About_Click(object s, RoutedEventArgs e) => AboutOverlay.Visibility = Visibility.Visible;
    void AboutClose_Click(object s, RoutedEventArgs e) => AboutOverlay.Visibility = Visibility.Collapsed;

    void AboutOverlay_Click(object s, MouseButtonEventArgs e) => AboutOverlay.Visibility = Visibility.Collapsed;
    void AboutCard_Click(object s, MouseButtonEventArgs e) => e.Handled = true;

    void Discord_Click(object s, RoutedEventArgs e) => OpenUrl("https://discord.com/invite/U7AuQhu");
    void Github_Click(object s, RoutedEventArgs e) => OpenUrl("https://github.com/oqyh");
    void Steam_Click(object s, RoutedEventArgs e) => OpenUrl("https://steamcommunity.com/id/oQYh");
    void Kofi_Click(object s, RoutedEventArgs e) => OpenUrl("https://ko-fi.com/goldkingz");

    static void OpenUrl(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { }
    }

    void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingTheme || ThemeCombo.SelectedIndex < 0) return;
        S.DarkMode = ThemeCombo.SelectedIndex switch { 1 => false, 2 => true, _ => null };
        RefreshTheme();
        S.Save();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(hwnd)?.AddHook(OnWindowMessage);
        ApplyTitleBarTheme(hwnd);
    }

    IntPtr OnWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WmSettingChange = 0x001A;
        const int WmThemeChanged = 0x031A;
        if ((message == WmSettingChange || message == WmThemeChanged) && S.DarkMode is null)
            Dispatcher.InvokeAsync(RefreshTheme);
        return IntPtr.Zero;
    }

    void RefreshTheme()
    {
        bool dark = S.DarkMode ?? ThemeManager.WindowsAppsUseDarkMode();
        if (_isDark == dark) return;
        _isDark = dark;
        ThemeManager.Apply(dark);
        PushThemeToMap();
        UpdateSummary();
        ApplyTitleBarTheme(new WindowInteropHelper(this).Handle);
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    void ApplyTitleBarTheme(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763)) return;
        int dark = _isDark == true ? 1 : 0;
        int immersiveDarkMode = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) ? 20 : 19;
        DwmSetWindowAttribute(hwnd, immersiveDarkMode, ref dark, sizeof(int));
    }

    async void PickerToggle_Click(object s, RoutedEventArgs e)
    {
        if (_busy) return;

        if (S.PickerEnabled || S.PendingAction == "clear")
        {
            await ApplySelectionAsync(clear: true);
            return;
        }
        if (_pops.Count == 0) { await ReloadAsync(); return; }
        // Re-enable only the saved selection, never an unapplied draft.
        if (S.HasSelection)
        {
            RestoreSelection(null);
            S.PickerEnabled = true;
            await ApplySelectionAsync(automatic: true);
        }
        else
        {
            S.PickerEnabled = true;
            S.Save();
            SyncPickerToggle();
            UpdatePickerUi();
        }
    }

    void SyncPickerToggle()
    {
        bool on = S.PickerEnabled;
        PowerLabel.Text = S.PendingAction != "" && !_busy ? Loc.T("rule_error") : Loc.T(on ? "on" : "off");
        AnimateKnob(PickerKnobT, on ? 28 : 0);
        PickerToggle.SetResourceReference(Control.BackgroundProperty, on ? "ToggleOnBg" : "ToggleTrackBg");
        PickerKnobIcon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, on ? "AccentHover" : "ToggleTrackBg");
        PickerToggle.ToolTip = Loc.T(on ? "picker_tip_on" : "picker_tip_off");
    }

    void UpdatePickerUi()
    {
        bool on = S.PickerEnabled;
        bool en = on && !_busy && _pops.Count > 0;
        ProgramsBtn.IsEnabled = en;
        ResultsList.IsEnabled = en;
        TablePane.IsEnabled = en;
        ProfilesBtn.IsEnabled = ContinentBtn.IsEnabled = InvertBtn.IsEnabled = PolicyBtn.IsEnabled = en;
        ViewBtn.IsEnabled = _pops.Count > 0;
        DiagnosticsBtn.IsEnabled = !_busy;

        ApplyBtn.IsEnabled = en;
        AllBtn.IsEnabled = en;
        NoneBtn.IsEnabled = en;
        SearchBox.IsEnabled = en;
        Map.IsEnabled = en;
        AppliedPanel.IsEnabled = on;

        FinderRow.Opacity = !on ? 0.45 : (_busy ? 0.5 : 1.0);
        Map.Opacity = !on ? 0.45 : (_busy ? 0.6 : 1.0);
        AppliedPanel.Opacity = on ? 1.0 : 0.45;
        PickBtn.IsEnabled = en;
        UpdateSummary();
    }

    static void AnimateKnob(TranslateTransform t, double to)
        {
            if (!App.Settings.Animations) { t.BeginAnimation(TranslateTransform.XProperty, null); t.X = to; return; }
            t.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(to, TimeSpan.FromMilliseconds(140)) { EasingFunction = new QuadraticEase() });
        }

    void PushThemeToMap()
    {
        if (Map == null) return;
        Map.SetInfoColors(ColorResource("CardBg"), ColorResource("TextPrimary"), ColorResource("TextSecondary"));
        Map.SetTheme(ColorResource("MapSea"), ColorResource("MapLand"), ColorResource("MapGrid"),
            ColorResource("Accent"), Hex("#FF762E"), Ok, Warn, Err, ColorResource("Pending"));
        foreach (var pop in _pops) pop.RefreshColors();
    }

    static Brush Hex(string h)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h));
        b.Freeze();
        return b;
    }

    protected override async void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (_started) return;
        _started = true;
        Map.Configure(true);
        if (S.StartHidden && _tray?.Visible == true) Hide();
        if (AppSettings.LoadWarning != null) Log(Loc.T("log_error", AppSettings.LoadWarning), Warn);
        _ = StartupUpdateCheckAsync();
        await ReloadAsync();
    }

    async Task StartupUpdateCheckAsync()
    {
        Log(Loc.T("log_update_checking"));

        Task<Updater.ReleaseInfo?> check = CheckSafeAsync();
        Task done = await Task.WhenAny(check, Task.Delay(4000));

        if (done == check)
        {
            ApplyUpdateResult(check.Result);
        }
        else
        {
            _ = check.ContinueWith(
                t => Dispatcher.Invoke(() => ApplyUpdateResult(t.Result)),
                TaskScheduler.Default);
        }
    }

    static async Task<Updater.ReleaseInfo?> CheckSafeAsync()
    {
        try { return await Updater.CheckAsync(); }
        catch { return null; }
    }

    void ApplyUpdateResult(Updater.ReleaseInfo? info)
    {
        if (info == null)
        {
            Log(Loc.T("log_update_failed"), Warn);
            return;
        }

        if (info.Version <= Updater.Current)
        {
            Log(Loc.T("log_update_latest"), Ok);
            return;
        }

        if (info.ExeUrl != null)
        {
            _pendingUpdate = info;
            UpdateBtn.Content = Loc.T("update_download", info.Version);
            UpdateStatus.Text = Loc.T("update_available", info.Version);
            UpdateStatus.Visibility = Visibility.Visible;
        }
        if (S.NotifyUpdates) Alert(Loc.T("update_available", info.Version));
        Log(Loc.T("update_available", info.Version), Ok);
        Log(Loc.T(info.ExeUrl == null ? "unsigned" : "update_banner_how"), Warn);
    }

    async Task ReloadAsync()
    {
        SetBusy(true);
        Log(Loc.T("log_fetching"));
        var inspection = InspectAsync();
        try
        {
            var (raw, warning, offline) = await SteamRelayService.FetchAsync();
            _offline = offline;
            _relayTime = offline ? null : DateTime.Now;
            if (offline) Log(Loc.T("offline"), Warn);
            if (warning != null) Log(warning, Warn);
            var snapshot = await inspection;
            var pops = raw.GroupBy(p => p.Desc, StringComparer.OrdinalIgnoreCase)
                .Select(g => new PopItem
                {
                    Desc = g.Key,
                    SubPops = g.Select(p => (p.Code, p.Ips)).ToList(),
                    Coord = g.Select(p => p.Geo).FirstOrDefault(x => x != null)
                })
                .ToList();

            _pops.Clear();
            _pops.AddRange(pops.OrderBy(p => p.Desc, StringComparer.OrdinalIgnoreCase));
            RestoreSelection(snapshot);
            RegionGrid.ItemsSource = _pops;
            if (S.NotifyRegions && !offline && S.KnownCodes.Count != 0)
            {
                var added = _pops.Where(p => !Matches(p, S.KnownCodes)).Select(p => p.Desc).ToList();
                if (added.Count > 0) Alert(Loc.T("new_regions") + " · " + string.Join(", ", added.Take(6)));
                else if (S.AppliedFingerprint != Fingerprint(_pops)) Alert(Loc.T("relay_update"));
            }
            foreach (var pop in _pops)
                pop.PropertyChanged += (_, a) => { if (a.PropertyName == nameof(PopItem.IsAllowed)) ScheduleUiSync(); };

            foreach (var pop in _pops)
            {
                if (pop.Coord == null)
                {

                    var g = PopGeo.PositionFromCache(pop.PrimaryCode, S.GeoCache);
                    if (g != null) pop.Coord = (g.Value.Lat, g.Value.Lon);
                }
                else
                {

                    PopGeo.CountryFromCache(pop.PrimaryCode, pop.Coord.Value.Lat, pop.Coord.Value.Lon, S.GeoCache);
                }
            }

            Map.SetPops(_pops);
            RefreshAppliedPanel();
            Log(Loc.T("log_loaded", _pops.Count));

            _ = ResolveGeoAsync();

            _ = RefreshPingsAsync();

            await ReconcileAsync(snapshot, offline);
            var startup = S.Profiles.Find(p => p.Name == S.DefaultProfile);
            if (startup != null && S.PickerEnabled && S.PendingAction.Length == 0) LoadProfile(startup);
        }
        catch (Exception ex)
        {
            Log(Loc.T("log_error", ex.Message), Err);
            if (_pops.Count == 0 && !S.PickerEnabled)
                await ReconcileAsync(await inspection, true);
        }
        finally { SetBusy(false); }
    }

    void SearchBox_TextChanged(object s, TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility =
            SearchBox.Text.Trim().Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowResults();
    }

    void SearchBox_Focus(object s, RoutedEventArgs e) => ShowResults();

    void SearchBox_LostFocus(object s, RoutedEventArgs e) => CloseResults();

    void SearchBox_Click(object s, MouseButtonEventArgs e)
    {
        if (!SearchBox.IsKeyboardFocused) SearchBox.Focus();
        ShowResults();
    }

    void ShowResults()
    {
        if (InTable) { RefreshTable(); return; }
        string q = SearchBox.Text.Trim();

        var matches = q.Length == 0
            ? _pops.ToList()
            : _pops.Where(p =>
                p.Desc.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                p.CodeText.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                p.CountryCode.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        ResultsList.ItemsSource = matches;
        ResultsPanel.Visibility = matches.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void CloseResults() => ResultsPanel.Visibility = Visibility.Collapsed;

    void Result_Click(object s, MouseButtonEventArgs e)
    {
        if (!S.PickerEnabled) return;
        if (((FrameworkElement)s).Tag is PopItem pop)
        {
            pop.IsAllowed = !pop.IsAllowed;
            ResultsList.Items.Refresh();
        }
    }

    void OnMapPopClicked(PopItem pop)
    {
        if (!S.PickerEnabled) return;
        pop.IsAllowed = !pop.IsAllowed;
    }

    void SelectAll_Click(object s, RoutedEventArgs e) { if (!S.PickerEnabled) return; foreach (var p in _pops) p.IsAllowed = true; }
    void SelectNone_Click(object s, RoutedEventArgs e) { if (!S.PickerEnabled) return; foreach (var p in _pops) p.IsAllowed = false; }

    bool _uiSyncQueued;
    void ScheduleUiSync()
    {
        if (_uiSyncQueued) return;
        _uiSyncQueued = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _uiSyncQueued = false;
            UpdateSummary();
            Map.SetPops(_pops);
            RefreshAppliedPanel();
            RefreshTable();
            if (ResultsPanel.Visibility == Visibility.Visible)
                ResultsList.Items.Refresh();
        }), System.Windows.Threading.DispatcherPriority.Render);
    }

    async void Apply_Click(object s, RoutedEventArgs e)
    {
        if (!S.PickerEnabled) return;
        Map.FlushClick();
        if (_busy || _pops.Count == 0) return;
        if (_pops.All(p => !p.IsAllowed))
        {
            bool ok = await ConfirmAsync(
                Loc.T("confirm_all_blocked_title"),
                Loc.T("confirm_all_blocked_msg"),
                Loc.T("confirm_apply_anyway"),
                Loc.T("confirm_cancel"));
            if (!ok) return;
        }
        await ApplySelectionAsync();
    }

    TaskCompletionSource<bool>? _confirmTcs;

    Task<bool> ConfirmAsync(string title, string message, string yesText, string noText)
    {
        ConfirmTitle.Text   = title;
        ConfirmMessage.Text = message;
        ConfirmYes.Content  = yesText;
        ConfirmNo.Content   = noText;

        ConfirmOverlay.Visibility = Visibility.Visible;
        _confirmTcs = new TaskCompletionSource<bool>();
        return _confirmTcs.Task;
    }

    void ConfirmYes_Click(object s, RoutedEventArgs e) => CloseConfirm(true);
    void ConfirmNo_Click(object s, RoutedEventArgs e)  => CloseConfirm(false);

    void CloseConfirm(bool result)
    {
        ConfirmOverlay.Visibility = Visibility.Collapsed;
        _confirmTcs?.TrySetResult(result);
        _confirmTcs = null;
    }

    async Task<Firewall.Snapshot?> InspectAsync()
    {
        try { return await Firewall.ReadAsync(); }
        catch (Exception ex) { Log(Loc.T("log_fw_error", ex.Message), Err); return null; }
    }

    void DisplayRules(Firewall.Snapshot? snapshot)
    {
        foreach (var pop in _pops)
        {
            pop.ScopePending = ScopeChanged();
            var codes = pop.SubPops.Select(p => p.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var entries = snapshot?.Entries.Where(r => codes.Contains(r.Code)).ToList();
            RuleState state = RuleState.Unknown;
            if (entries != null && snapshot != null)
            {
                if (entries.Count == 0) state = RuleState.Allowed;
                else
                {
                    try
                    {
                        var diff = Firewall.Compare(new(entries, snapshot.Active), Firewall.Desired(pop.SubPops, S.Scope));
                        state = !snapshot.Active || diff.Add.Count != 0 || diff.Remove.Count != 0
                            ? RuleState.Error : RuleState.Blocked;
                    }
                    catch (System.IO.InvalidDataException) { state = RuleState.Error; }
                }
            }
            pop.Actual = state;
        }
        _lastRules = snapshot;
        UpdateSummary();
        IssueLabel.Visibility = _pops.Any(p => p.HasIssue) ? Visibility.Visible : Visibility.Collapsed;
        ShowScope();
        ScheduleUiSync();
    }

    async Task ApplySelectionAsync(bool clear = false, bool automatic = false)
    {
        if (!clear && _pops.Count == 0) return;
        SetBusy(true);
        var blocked = _pops.Where(p => !p.IsAllowed).ToList();
        try
        {
            var desired = clear || blocked.Count == 0 ? new List<Firewall.Rule>()
                : Firewall.Desired(blocked.SelectMany(p => p.SubPops), _scope);
            if (!clear)
            {
                S.Scope = _scope.Copy();
                S.Favorites = Codes(_pops.Where(p => p.Favorite));
                S.Excluded = Codes(_pops.Where(p => p.Excluded));
                S.Policy = _policy.Copy();
                S.BlockedCodes = blocked.SelectMany(p => p.SubPops).Select(sp => sp.Code).ToList();
                S.KnownCodes = _pops.SelectMany(p => p.SubPops).Select(sp => sp.Code).ToList();
                S.AppliedFingerprint = Fingerprint(_pops);
                S.HasSelection = true;
            }
            S.PickerEnabled = !clear;
            S.PendingAction = clear ? "clear" : "apply";
            S.Commit();
            SyncPickerToggle();
            Log(clear ? Loc.T("log_picker_off") : Loc.T("log_applying", blocked.Count));
            var after = await Firewall.ApplyAsync(desired);
            DisplayRules(after);
            var diff = Firewall.Compare(after, desired);
            if (diff.Add.Count > 0 || diff.Remove.Count > 0 || (desired.Count > 0 && !after.Active))
                throw new InvalidOperationException(Loc.T("verify_error"));

            S.PendingAction = "";
            S.Commit();
            Log(clear ? Loc.T("log_picker_off_done") : Loc.T("log_verify_ok", desired.Count, desired.Count), Ok);
            if (!clear && !automatic && _scope.Mode != ScopeMode.Custom)
            {
                _ = RefreshPingsAsync(suggest: true);
            }
        }
        catch (Exception ex)
        {
            Log(Loc.T("log_fw_error", ex.Message), Err);
            DisplayRules(await InspectAsync());
        }
        finally { SyncPickerToggle(); SetBusy(false); }
    }

    void RestoreSelection(Firewall.Snapshot? snapshot)
    {
        _scope = S.Scope.Copy();
        _profile = "";
        _policy = S.Policy.Copy();
        ShowProfile();
        foreach (var p in _pops)
        {
            p.SetFlags(Matches(p, S.Favorites), Matches(p, S.Excluded));
            bool saved = p.SubPops.Any(sp => S.BlockedCodes.Contains(sp.Code, StringComparer.OrdinalIgnoreCase));
            bool added = !p.SubPops.Any(sp => S.KnownCodes.Contains(sp.Code, StringComparer.OrdinalIgnoreCase));
            bool existing = snapshot?.Entries.Any(r => p.SubPops.Any(sp =>
                sp.Code.Equals(r.Code, StringComparison.OrdinalIgnoreCase))) == true;
            p.IsAllowed = S.HasSelection ? !(saved || (added && S.BlockedCodes.Count > 0)) : !existing;
        }
        DisplayRules(snapshot);
    }

    async Task ReconcileAsync(Firewall.Snapshot? snapshot, bool offline)
    {
        if (snapshot == null || AppSettings.LoadWarning != null) return;
        if (!S.PickerEnabled)
        {
            if (snapshot.Entries.Count > 0 || S.PendingAction != "") await ApplySelectionAsync(clear: true);
            return;
        }
        if (!S.HasSelection || (offline && Fingerprint(_pops) != S.AppliedFingerprint)) return;
        var blocked = _pops.Where(p => !p.IsAllowed).SelectMany(p => p.SubPops).ToList();
        var desired = blocked.Count == 0 ? new List<Firewall.Rule>() : Firewall.Desired(blocked, S.Scope);
        var diff = Firewall.Compare(snapshot, desired);
        if (S.PendingAction != "" || diff.Add.Count > 0 || diff.Remove.Count > 0 ||
            Fingerprint(_pops) != S.AppliedFingerprint)
        {
            Log(Loc.T("log_recover"), Warn);
            await ApplySelectionAsync(automatic: true);
        }
        else if (!snapshot.Active && desired.Count > 0) Log(Loc.T("verify_error"), Err);
    }

    int WorstAllowedPing()
    {
        var allowedPings = _pops
            .Where(p => p.IsAllowed)
            .Select(p => p.PingMs ?? -1)
            .Where(ms => ms > 0)
            .ToList();

        return allowedPings.Count == 0 ? -1 : allowedPings.Max();
    }

    void SuggestMaxPing(int worst)
    {
        if (worst <= 0)
        {
            Log(Loc.T("log_maxping_none"), Warn);
            return;
        }

        int suggested = ((worst / 25) + 2) * 25;

        LogCommand(Loc.T("log_maxping"), $"mm_dedicated_search_maxping {suggested}", Warn);
        Log(Loc.T("log_maxping_hint", worst), Warn);
    }

    bool _resolvingGeo;

    async Task ResolveGeoAsync()
    {
        if (_resolvingGeo) return;
        _resolvingGeo = true;
        try
        {
            bool changed = false;

            var unknown = _pops.Where(p => p.Coord == null).ToList();
            foreach (var pop in unknown)
            {
                var geo = await PopGeo.ResolvePositionAsync(pop.PrimaryCode, pop.AllIps, S.GeoCache);
                if (geo != null)
                {
                    pop.Coord = (geo.Value.Lat, geo.Value.Lon);
                    changed = true;
                }
            }

            if (unknown.Any(p => p.Coord != null))
                Log(Loc.T("log_located", unknown.Count(p => p.Coord != null)));

            var still = unknown.Where(p => p.Coord == null).Select(p => p.CodeText).ToList();
            if (still.Count > 0)
                Log(Loc.T("log_unlocated", still.Count, string.Join(", ", still)), Warn);

            foreach (var pop in _pops)
            {
                if (pop.Coord == null || pop.HasCountry) continue;
                string? cc = await PopGeo.ResolveCountryAsync(
                    pop.PrimaryCode, pop.Coord.Value.Lat, pop.Coord.Value.Lon, pop.AllIps, S.GeoCache);
                if (cc != null) changed = true;
            }

            if (changed)
            {
                S.Save();
                RefreshTable();
                Dispatcher.Invoke(() =>
                {
                    Map.SetPops(_pops);
                    ResultsList.Items.Refresh();
                });
            }
        }
        finally { _resolvingGeo = false; }
    }

    void RefreshAppliedPanel()
    {
        var active = _pops
            .Where(p => p.IsAllowed)
            .OrderBy(p => PingSortKey(p))
            .ThenBy(p => p.Desc, StringComparer.OrdinalIgnoreCase)
            .ToList();

        AppliedCount.Text = active.Count.ToString();
        AppliedList.ItemsSource = active;

        bool any = active.Count > 0;
        AppliedScroll.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        AppliedEmpty.Visibility  = any ? Visibility.Collapsed : Visibility.Visible;
    }

    static int PingSortKey(PopItem p) => p.PingMs ?? int.MaxValue;

    static string Fingerprint(List<PopItem> pops)
    {
        var parts = pops.SelectMany(p => p.SubPops).OrderBy(s => s.Code, StringComparer.OrdinalIgnoreCase)
            .Select(s => s.Code + ":" + string.Join(",", s.Ips.OrderBy(i => i, StringComparer.Ordinal)));
        byte[] hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("|", parts)));
        return Convert.ToHexString(hash);
    }

    void SetBusy(bool busy)
    {
        _busy = busy;
        SyncPickerToggle();
        Legend.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        LockBadge.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        SettingsBtn.IsEnabled = !busy;
        AboutBtn.IsEnabled = !busy;
        PickerToggle.IsEnabled = !busy;
        PickerToggle.Opacity = busy ? 0.5 : 1.0;
        ApplyBtn.Content = busy ? Loc.T("working") : Loc.T("apply");
        UpdatePickerUi();
    }

    Brush Ok   => (Brush)Application.Current.Resources["Success"];
    Brush Warn => (Brush)Application.Current.Resources["Warning"];
    Brush Err  => (Brush)Application.Current.Resources["Error"];

    void SetLogColor(System.Windows.Documents.Run run, Brush? color)
    {
        if (color != null)
            run.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty,
                color == Ok ? "Success" : color == Err ? "Error" : "Warning");
    }

    void Log(string msg, Brush? color = null)
    {
        Dispatcher.Invoke(() =>
        {
            var run = new System.Windows.Documents.Run($"[{DateTime.Now:HH:mm:ss}]  {msg}");
            if (color == Err && S.NotifyRules) Alert(msg);
            if (color == Err && LogPanel.Visibility != Visibility.Visible) ToggleLog(this, new RoutedEventArgs());
            SetLogColor(run, color);
            var para = new System.Windows.Documents.Paragraph(run) { Margin = new Thickness(0) };
            LogBox.Document.Blocks.Add(para);
            TrimLog();
            LogBox.ScrollToEnd();
        });
    }

    void TrimLog()
    {
        while (LogBox.Document.Blocks.Count > 300)
            LogBox.Document.Blocks.Remove(LogBox.Document.Blocks.FirstBlock);
    }

    void LogCommand(string msg, string command, Brush? color = null)
    {
        Dispatcher.Invoke(() =>
        {
            var head = new System.Windows.Documents.Run($"[{DateTime.Now:HH:mm:ss}]  {msg}");
            SetLogColor(head, color);

            var cmd = new System.Windows.Documents.Run(command)
            {
                FontWeight = FontWeights.Bold
            };

            cmd.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Accent");
            var para = new System.Windows.Documents.Paragraph { Margin = new Thickness(0) };
            para.Inlines.Add(head);
            para.Inlines.Add(cmd);
            LogBox.Document.Blocks.Add(para);
            TrimLog();
            LogBox.ScrollToEnd();
        });
    }
}
