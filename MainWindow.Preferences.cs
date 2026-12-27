using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace CS2RegionPicker;

public partial class MainWindow
{
    void CategoryChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SettingsPages == null) return;
        for (int i = 0; i < SettingsPages.Children.Count; i++)
            SettingsPages.Children[i].Visibility = i == CategoryList.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
    }

    void PreferenceLabels()
    {
        int page = CategoryList.SelectedIndex;
        CategoryList.ItemsSource = new[] { "general", "appearance", "map", "network", "notify", "advanced", "about" }
            .Select(k => Loc.T(k)).ToList();
        CategoryList.SelectedIndex = Math.Max(0, page);
        AnimationOption.Content = Loc.T("animations");
        LinesOption.Content = Loc.T("lines");
        RuleNoticeOption.Content = Loc.T("rule_error");
        RegionNoticeOption.Content = Loc.T("new_regions") + " / " + Loc.T("relay_update");
        UpdateNoticeOption.Content = "Updates";
        AnimationOption.IsChecked = S.Animations;
        LinesOption.IsChecked = S.Lines;
        RuleNoticeOption.IsChecked = S.NotifyRules;
        RegionNoticeOption.IsChecked = S.NotifyRegions;
        UpdateNoticeOption.IsChecked = S.NotifyUpdates;
        PositionText.Text = S.Latitude is double lat && S.Longitude is double lon
            ? $"{lat:F3}°, {lon:F3}°" : Loc.T("no_location");
        PickBtn.Content = Loc.T("pick_location");
        LocateBtn.Content = Loc.T("locate");
        ClearLocationBtn.Content = Loc.T("remove");
        ZoomBtn.Content = "Zoom · " + S.Zoom + "×";
        NetworkBtn.Content = $"{S.Interval} s  ·  {S.Timeout} ms  ·  {S.Samples} × ICMP";
        CacheBtn.Content = Loc.T("clear_cache");
        ResetBtn.Content = Loc.T("reset_options");
        LicensesBtn.Content = Loc.T("licenses");
        Zoom0.ToolTip = "Zoom +";
        Zoom1.ToolTip = "Zoom −";
        Zoom2.ToolTip = Loc.T("reset_view");
        DiscardBtn.Content = Loc.T("discard");
        ReviewBtn.Content = Loc.T("review");
        _timer.Interval = TimeSpan.FromSeconds(S.Interval);
        LiveOption.Content = Loc.T("live").Replace("30", S.Interval.ToString());
        UpdateSummary();
    }

    void SaveLocation(Point? point)
    {
        S.Latitude = point?.Y;
        S.Longitude = point?.X;
        S.Save();
        Map.Configure(false);
        MapHint.Text = Loc.T("map_hint");
        PreferenceLabels();
    }

    async void PreferenceAction(object sender, RoutedEventArgs e)
    {
        try
        {
            switch (((Button)sender).Tag)
            {
                case "Pick":
                    SettingsOverlay.Visibility = Visibility.Collapsed;
                    if (InTable) ToggleView(sender, e);
                    Map.Picking = true;
                    MapHint.Text = Loc.T("pick_hint");
                    break;
                case "Locate":
                    if (MessageBox.Show(this, Loc.T("location_confirm"), Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                    LocateBtn.IsEnabled = false;
                    using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) })
                    {
                        client.DefaultRequestHeaders.UserAgent.ParseAdd("BlyatBlocker");
                        using var data = JsonDocument.Parse(await client.GetStringAsync("https://ipapi.co/json/"));
                        double lat = data.RootElement.GetProperty("latitude").GetDouble();
                        double lon = data.RootElement.GetProperty("longitude").GetDouble();
                        if (Math.Abs(lat) > 90 || Math.Abs(lon) > 180) throw new InvalidDataException();
                        SaveLocation(new Point(lon, lat));
                    }
                    break;
                case "ClearLocation": SaveLocation(null); break;
                case "Network": NumericOptions(false); break;
                case "Zoom": NumericOptions(true); break;
                case "Cache":
                    foreach (string file in new[] { "relays.json", "relays.json.bak" })
                        File.Delete(Path.Combine(AppSettings.Folder, file));
                    S.GeoCache.Clear();
                    S.Save();
                    CacheBtn.Content = "✓ " + Loc.T("clear_cache");
                    break;
                case "Reset":
                    if (MessageBox.Show(this, Loc.T("reset_hint"), Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                    if (StartupOption.IsChecked == true) LoginTask.Set(false);
                    S.DarkMode = null;
                    S.Zoom = 1; S.Interval = 30; S.Timeout = 1000; S.Samples = 4;
                    S.Notifications = S.StartHidden = S.MinimizeToTray = false;
                    S.NotifyRules = S.NotifyRegions = S.NotifyUpdates = S.LivePing = S.Lines = S.Animations = true;
                    S.Policy = _policy = new();
                    S.Language = "en";
                    S.DefaultProfile = "";
                    Loc.Set(S.Language);
                    LangCombo.SelectedItem = Loc.Languages[0];
                    _timer.Start();
                    RefreshTheme();
                    ApplyLanguage();
                    ReadStartup();
                    SaveLocation(null);
                    Map.Configure(true);
                    break;
                case "Licenses":
                    var dialog = Dialog("licenses", out var panel, 650);
                    Caption(panel, "Map · Natural Earth 1:50m · Public domain · naturalearthdata.com");
                    foreach (var file in new[] { "Fonts/OFL.txt", "LICENSE" })
                    {
                        using var reader = new StreamReader(Application.GetResourceStream(new Uri(file, UriKind.Relative)).Stream);
                        Caption(panel, reader.ReadToEnd());
                    }
                    dialog.ShowDialog();
                    break;
            }
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
        finally { if ((Button)sender == LocateBtn) LocateBtn.IsEnabled = true; }
    }

    void NumericOptions(bool zoom)
    {
        var dialog = Dialog(zoom ? "map" : "network", out var body);
        TextBox Input(string title, int value)
        {
            Caption(body, title);
            return EntryBox(body, value.ToString());
        }
        int Read(TextBox box, int min, int max)
        {
            if (!int.TryParse(box.Text, out int n) || n < min || n > max) throw new ArgumentException($"{min} – {max}");
            return n;
        }
        var first = Input(zoom ? "Zoom (1–8)" : Loc.T("interval") + " (10–600 s)", zoom ? S.Zoom : S.Interval);
        var timeout = zoom ? null : Input("Timeout (250–5000 ms)", S.Timeout);
        var count = zoom ? null : Input(Loc.T("samples") + " (2–10)", S.Samples);
        ActionButton(body, "use_scope", () =>
        {
            if (zoom) { S.Zoom = Read(first, 1, 8); Map.Configure(true); }
            else (S.Interval, S.Timeout, S.Samples) = (Read(first, 10, 600), Read(timeout!, 250, 5000), Read(count!, 2, 10));
            S.Save();
            PreferenceLabels();
            dialog.Close();
        }, true);
        dialog.ShowDialog();
    }
}
