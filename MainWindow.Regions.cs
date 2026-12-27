using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;

namespace CS2RegionPicker;

public partial class MainWindow
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(30) };
    CancellationTokenSource? _probes;
    bool InTable => TablePane.Visibility == Visibility.Visible;

    void RegionLanguage()
    {
        ViewBtn.Content = Loc.T(InTable ? "map" : "table");
        ProfilesBtn.Content = Loc.T("profiles");
        PolicyBtn.Content = Loc.T("ping_rules");
        ContinentBtn.Content = Loc.T("continents");
        InvertBtn.Content = Loc.T("invert");
        RefreshPingBtn.Content = Loc.T(_probes == null ? "ping_refresh" : "measuring");
        DiagnosticsBtn.Content = Loc.T("diagnostics");
        AllowRows.Content = Loc.T("state_allowed");
        BlockRows.Content = Loc.T("state_blocked");
        StarRows.Content = "★ " + Loc.T("favorites");
        ExcludeRows.Content = "× " + Loc.T("excluded");
        int selected = TableFilter.SelectedIndex;
        TableFilter.ItemsSource = new[] { "all", "favorites", "excluded", "state_allowed", "state_blocked",
            "state_pending", "rule_error", "eu", "na", "sa", "as", "af", "oc" }.Select(key => Loc.T(key)).ToArray();
        TableFilter.SelectedIndex = Math.Max(0, selected);
        foreach (var (index, key) in new[] { (2, "regions"), (3, "country"), (6, "loss"), (7, "quality"),
            (8, "history"), (9, "status") }) RegionGrid.Columns[index].Header = Loc.T(key);
        RegionGrid.Items.Refresh();
        ShowProfile();
        SyncOptions();
    }

    void ToggleView(object s, RoutedEventArgs e)
    {
        bool table = !InTable;
        CloseResults();
        MapPane.Visibility = table ? Visibility.Collapsed : Visibility.Visible;
        TablePane.Visibility = table ? Visibility.Visible : Visibility.Collapsed;
        ViewBtn.Content = Loc.T(table ? "map" : "table");
        RefreshTable();
        if (!table) Map.SetPops(_pops);
    }

    void RefreshTable()
    {
        if (!InTable || RegionGrid.ItemsSource == null) return;
        var selected = RegionGrid.SelectedItems.Cast<PopItem>().ToArray();
        string query = SearchBox.Text.Trim();
        var view = CollectionViewSource.GetDefaultView(RegionGrid.ItemsSource);
        view.Filter = item =>
        {
            var p = (PopItem)item;
            if (!p.Desc.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !p.CodeText.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !p.CountryCode.Contains(query, StringComparison.OrdinalIgnoreCase)) return false;
            return TableFilter.SelectedIndex switch
            {
                1 => p.Favorite, 2 => p.Excluded, 3 => p.IsAllowed, 4 => !p.IsAllowed,
                5 => p.IsPending, 6 => p.HasIssue, 7 => p.Continent == "eu", 8 => p.Continent == "na",
                9 => p.Continent == "sa", 10 => p.Continent == "as", 11 => p.Continent == "af",
                12 => p.Continent == "oc", _ => true
            };
        };
        foreach (var row in selected)
            if (view.Contains(row) && !RegionGrid.SelectedItems.Contains(row)) RegionGrid.SelectedItems.Add(row);
    }

    void TableFilter_Changed(object s, SelectionChangedEventArgs e) => RefreshTable();

    void Rows_Click(object s, RoutedEventArgs e)
    {
        var rows = RegionGrid.SelectedItems.Cast<PopItem>().ToList();
        if (rows.Count == 0) { Log(Loc.T("pick_rows"), Warn); return; }
        string action = (string)((Button)s).Tag;
        bool favorite = !rows.All(p => p.Favorite);
        bool excluded = !rows.All(p => p.Excluded);
        foreach (var row in rows)
        {
            if (action == "star") row.SetFlags(favorite, row.Excluded);
            else if (action == "exclude") row.SetFlags(row.Favorite, excluded);
            else row.IsAllowed = action == "allow";
        }
        if (action is "star" or "exclude")
        {
            S.Favorites = Codes(_pops.Where(p => p.Favorite));
            S.Excluded = Codes(_pops.Where(p => p.Excluded));
            S.Save();
        }
        ScheduleUiSync();
    }

    void Invert_Click(object s, RoutedEventArgs e)
    {
        foreach (var p in _pops) p.IsAllowed = !p.IsAllowed;
    }

    void Continent_Click(object sender, RoutedEventArgs e)
    {
        var dialog = Dialog("continents", out var panel);
        Caption(panel, Loc.T("preview"));
        foreach (var key in new[] { "eu", "na", "sa", "as", "af", "oc", "unknown" })
        {
            var group = _pops.Where(p => p.Continent == key).ToList();
            if (group.Count == 0) continue;
            var row = new DockPanel();
            panel.Children.Add(row);
            var actions = new WrapPanel();
            DockPanel.SetDock(actions, Dock.Right);
            row.Children.Add(actions);
            var label = Caption(row, "");
            void Update(bool? allow)
            {
                if (allow.HasValue) foreach (var pop in group) pop.IsAllowed = allow.Value;
                label.Text = $"{Loc.T(key)}  {group.Count(p => p.IsAllowed)}/{group.Count}";
            }
            Update(null);
            ActionButton(actions, "state_allowed", () => Update(true));
            ActionButton(actions, "state_blocked", () => Update(false));
        }
        ActionButton(panel, "close", dialog.Close, true);
        PresentDialog(dialog);
    }

    CheckBox Option(Panel panel, string key, bool value)
    {
        var box = new CheckBox { Style = (Style)FindResource("OrbitOption"), Content = Loc.T(key), IsChecked = value, Margin = new Thickness(0, 6, 0, 6) };
        box.SetResourceReference(ForegroundProperty, "TextPrimary");
        panel.Children.Add(box);
        return box;
    }

    void Policy_Click(object sender, RoutedEventArgs e)
    {
        var dialog = Dialog("ping_rules", out var body);
        Caption(body, Loc.T("ping_help"));
        Caption(body, Loc.T("max_ping"));
        var limit = EntryBox(body, _policy.Limit.ToString());
        var values = new[] { 0, 3, 5, 10 };
        var top = new ComboBox
        {
            Style = (Style)FindResource("ThemedCombo"), ItemContainerStyle = (Style)FindResource("ThemedComboItem"),
            ItemsSource = values.Select(n => n == 0 ? Loc.T("all") : "Top " + n).ToArray(),
            SelectedIndex = Array.IndexOf(values, _policy.Top)
        };
        body.Children.Add(top);
        var favorites = Option(body, "keep_favorites", _policy.KeepFavorites);
        var timeouts = Option(body, "block_timeouts", _policy.BlockTimeouts);
        Caption(body, Loc.T("preview"));
        var buttons = new WrapPanel();
        body.Children.Add(buttons);
        ActionButton(buttons, "suggest", () =>
        {
            if (!int.TryParse(limit.Text, out int ms) || ms < 1 || ms > 2000)
                throw new ArgumentException(Loc.T("max_ping"));
            if (_probes != null || _pops.Any(p => p.Loss == null)) throw new InvalidOperationException(Loc.T("measuring"));
            _policy = new PingPolicy { Limit = ms, Top = values[top.SelectedIndex],
                KeepFavorites = favorites.IsChecked == true, BlockTimeouts = timeouts.IsChecked == true };
            S.Policy = _policy.Copy();
            S.Save();
            SuggestRegions(_pops, _policy);
            Log(Loc.T("preview"), Warn);
            dialog.Close();
        }, true);
        ActionButton(buttons, "confirm_cancel", dialog.Close);
        PresentDialog(dialog);
    }

    internal static void SuggestRegions(List<PopItem> rows, PingPolicy policy)
    {
            var allowed = rows.Where(p => !p.Excluded && p.PingMs <= policy.Limit)
                .OrderBy(p => p.PingMs).ThenBy(p => p.Desc)
                .Take(policy.Top == 0 ? int.MaxValue : policy.Top).ToHashSet();
            foreach (var p in rows)
                p.IsAllowed = !p.Excluded && (allowed.Contains(p) || p.Favorite && policy.KeepFavorites ||
                    p.PingMs == null && !policy.BlockTimeouts && p.IsAllowed);
    }

    async void Ping_Click(object s, RoutedEventArgs e) => await RefreshPingsAsync();

    async Task RefreshPingsAsync(bool suggest = false)
    {
        if (_pops.Count == 0 || (_probes != null && !suggest)) return;
        _probes?.Cancel();
        using var source = new CancellationTokenSource();
        _probes = source;
        var token = source.Token;
        RefreshPingBtn.IsEnabled = false;
        RefreshPingBtn.Content = Loc.T("measuring");
        try
        {
            int samples = S.Samples, timeout = S.Timeout;
            await Parallel.ForEachAsync(_pops.ToArray(), new ParallelOptions
            {
                MaxDegreeOfParallelism = 16, CancellationToken = token
            }, async (p, ct) =>
            {
                var sample = await PingService.MeasureAsync(p.AllIps, samples, timeout, ct);
                await Dispatcher.InvokeAsync(() => { if (!ct.IsCancellationRequested) p.Record(sample); });
            });
            if (token.IsCancellationRequested) return;
            ScheduleUiSync();
            if (suggest && S.PickerEnabled) SuggestMaxPing(WorstAllowedPing());
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { Log(Loc.T("log_error", ex.Message), Warn); }
        finally
        {
            if (_probes == source)
            {
                _probes = null;
                RefreshPingBtn.IsEnabled = true;
                RefreshPingBtn.Content = Loc.T("ping_refresh");
            }
        }
    }
}
