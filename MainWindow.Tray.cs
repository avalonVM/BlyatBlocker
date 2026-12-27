using System.Windows;
using Forms = System.Windows.Forms;

namespace CS2RegionPicker;

public partial class MainWindow
{
    Forms.NotifyIcon? _tray;
    Forms.ContextMenuStrip? _menu;
    System.Drawing.Icon? _icon;
    bool _started;

    void InitTray()
    {
        _timer.Tick += async (_, _) =>
        {
            if (!_busy && S.LivePing) await RefreshPingsAsync();
        };
        if (S.LivePing) _timer.Start();
        try
        {
            using var stream = Application.GetResourceStream(new Uri("app.ico", UriKind.Relative)).Stream;
            using var icon = new System.Drawing.Icon(stream, 32, 32);
            _icon = (System.Drawing.Icon)icon.Clone();
            _menu = new Forms.ContextMenuStrip();
            _menu.Items.Add(Title);
            _menu.Opening += (_, _) => FillTrayMenu();
            _tray = new Forms.NotifyIcon { Icon = _icon, Text = Title, ContextMenuStrip = _menu, Visible = true };
            _tray.DoubleClick += (_, _) => RestoreWindow();
        }
        catch (Exception ex) { Log(Loc.T("log_error", ex.Message), Warn); }
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized && S.MinimizeToTray && _tray?.Visible == true) Hide();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _probes?.Cancel();
            _tray?.Dispose();
            _tray = null;
            _menu?.Dispose();
            _icon?.Dispose();
        };
    }

    void Alert(string text)
    {
        if (S.Notifications && _tray?.Visible == true)
            _tray.ShowBalloonTip(4500, Title, text, Forms.ToolTipIcon.Info);
    }

    void RestoreWindow()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        foreach (Window owned in OwnedWindows)
            if (owned.IsVisible) owned.Activate();
    }

    void FillTrayMenu()
    {
        if (_menu == null) return;
        var items = _menu.Items;
        while (items.Count > 0)
        {
            var item = items[0];
            items.RemoveAt(0);
            item.Dispose();
        }
        bool available = !_busy && !_updateBusy && OwnedWindows.Count == 0 &&
            new[] { ProgramsOverlay, ConfirmOverlay, SettingsOverlay, AboutOverlay }.All(p => p.Visibility != Visibility.Visible);
        Forms.ToolStripMenuItem Item(string title, Action run, bool enabled = true)
        {
            var item = new Forms.ToolStripMenuItem(title) { Enabled = enabled };
            item.Click += (_, _) => Dispatcher.InvokeAsync(run);
            items.Add(item);
            return item;
        }
        Item("BlyatBlocker · " + PowerLabel.Text, () => PickerToggle_Click(this, new RoutedEventArgs()), available).Checked = S.PickerEnabled;
        var profiles = Item(Loc.T("profiles"), () => { }, available && S.PickerEnabled && _pops.Count > 0);
        foreach (var profile in S.Profiles)
        {
            var entry = new Forms.ToolStripMenuItem(profile.Name.Replace("&", "&&")) { Checked = profile.Name == _profile };
            entry.Click += (_, _) => Dispatcher.InvokeAsync(() => { RestoreWindow(); LoadProfile(profile); });
            profiles.DropDownItems.Add(entry);
        }
        profiles.DropDownItems.Add(Loc.T("profiles") + "…", null, (_, _) =>
            Dispatcher.InvokeAsync(() => { RestoreWindow(); Profiles_Click(this, new RoutedEventArgs()); }));
        Item(Loc.T("ping_refresh"), () => Ping_Click(this, new RoutedEventArgs()), available && _pops.Count > 0 && _probes == null);
        Item(Loc.T("diagnostics"), () => { RestoreWindow(); Diagnostics_Click(this, new RoutedEventArgs()); }, available);
        items.Add(new Forms.ToolStripSeparator());
        Item(Loc.T("open_app"), RestoreWindow);
        Item(Loc.T("settings_title"), () => { RestoreWindow(); Settings_Click(this, new RoutedEventArgs()); }, available);
        Item(Loc.T("quit"), Close, available);
    }

    void SyncOptions()
    {
        LiveOption.Content = Loc.T("live").Replace("30", S.Interval.ToString());
        TrayOption.Content = Loc.T("tray");
        HiddenOption.Content = Loc.T("hidden");
        NotifyOption.Content = Loc.T("notify");
        StartupOption.Content = Loc.T("startup");
        LiveOption.IsChecked = S.LivePing;
        TrayOption.IsChecked = S.MinimizeToTray;
        HiddenOption.IsChecked = S.StartHidden;
        NotifyOption.IsChecked = S.Notifications;
    }

    void ReadStartup()
    {
        try
        {
            StartupOption.IsChecked = LoginTask.Enabled();
            StartupOption.IsEnabled = true;
        }
        catch (Exception ex)
        {
            StartupOption.IsEnabled = false;
            StartupOption.ToolTip = ex.Message;
        }
    }

    void Option_Click(object sender, RoutedEventArgs e)
    {
        if (sender == StartupOption)
        {
            try { LoginTask.Set(StartupOption.IsChecked == true); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
            ReadStartup();
            return;
        }
        S.Animations = AnimationOption.IsChecked == true;
        S.Lines = LinesOption.IsChecked == true;
        S.NotifyRules = RuleNoticeOption.IsChecked == true;
        S.NotifyRegions = RegionNoticeOption.IsChecked == true;
        S.NotifyUpdates = UpdateNoticeOption.IsChecked == true;
        Map.Configure(false);
        S.LivePing = LiveOption.IsChecked == true;
        S.MinimizeToTray = TrayOption.IsChecked == true;
        S.StartHidden = HiddenOption.IsChecked == true;
        S.Notifications = NotifyOption.IsChecked == true;
        if (S.LivePing) _timer.Start(); else _timer.Stop();
        S.Save();
    }
}
