using System.Windows;
using System.Windows.Controls;

namespace CS2RegionPicker;

public partial class MainWindow
{
    Firewall.Snapshot? _lastRules;
    bool SavedAllowed(PopItem p) => S.HasSelection
        ? !Matches(p, S.BlockedCodes) && (Matches(p, S.KnownCodes) || S.BlockedCodes.Count == 0)
        : !(_lastRules?.Entries.Any(r => p.SubPops.Any(sp => sp.Code.Equals(r.Code, StringComparison.OrdinalIgnoreCase))) == true);

    bool DraftChanged() => S.PickerEnabled && _pops.Count > 0 &&
        (ScopeChanged() || _pops.Any(p => p.IsAllowed != SavedAllowed(p)));

    void UpdateSummary()
    {
        bool scope = ScopeChanged();
        int count = _pops.Count(p => p.IsAllowed != SavedAllowed(p)) + (scope ? 1 : 0);
        int allowed = _pops.Count(p => p.Actual == RuleState.Allowed);
        int blocked = _pops.Count(p => p.Actual == RuleState.Blocked);
        int pending = _pops.Count(p => p.IsPending);
        AllowedLabel.Text = $"{allowed} {Loc.T("state_allowed")}";
        BlockedLabel.Text = $"{blocked} {Loc.T("state_blocked")}";
        PendingLabel.Text = $"{pending} {Loc.T("state_pending")}";
        bool healthy = _lastRules?.Active == true && !_pops.Any(p => p.HasIssue) && S.PendingAction.Length == 0;
        FirewallLabel.Text = "Firewall · " + (_lastRules == null ? Loc.T("unknown") : healthy ? "OK" : Loc.T("rule_error"));
        FirewallLabel.Foreground = healthy ? Ok : Warn;
        ApplyBtn.Content = _busy ? Loc.T("working") : Loc.T("apply") + (count > 0 && S.PickerEnabled ? $" ({count})" : "");
        DiscardBtn.IsEnabled = !_busy && DraftChanged();
        DiscardBtn.Visibility = DiscardBtn.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
        ReviewBtn.IsEnabled = ApplyBtn.IsEnabled;
    }

    void MapZoom(object sender, RoutedEventArgs e) =>
        Map.Zoom(((Button)sender).Tag switch { "0" => 1.5, "1" => 1 / 1.5, _ => 0 });

    void ToggleLog(object sender, RoutedEventArgs e)
    {
        bool open = LogPanel.Visibility != Visibility.Visible;
        LogPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        Chevron.RenderTransformOrigin = new Point(.5, .5);
        Chevron.RenderTransform = new System.Windows.Media.RotateTransform(open ? 180 : 0);
        if (open) LogBox.ScrollToEnd();
    }

    void Discard_Click(object sender, RoutedEventArgs e)
    {
        Map.FlushClick();
        RestoreSelection(_lastRules);
        UpdateSummary();
    }

    async void Review_Click(object sender, RoutedEventArgs e)
    {
        Map.FlushClick();
        SetBusy(true);
        try
        {
            var snapshot = await ReadRules();
            DisplayRules(snapshot);
            var blocked = _pops.Where(p => !p.IsAllowed).SelectMany(p => p.SubPops).ToList();
            var desired = blocked.Count == 0 ? new List<Firewall.Rule>() : Firewall.Desired(blocked, _scope);
            var plan = Firewall.Compare(snapshot, desired);
            var dialog = Dialog("review", out var body, 590);
            Caption(body, ScopeName(S.Scope.Mode) + " → " + ScopeName(_scope.Mode));
            if (_scope.Mode != ScopeMode.SystemWide)
                Caption(body, string.Join(Environment.NewLine, _scope.Targets()));
            Caption(body, $"{Loc.T("rules")}    +{plan.Add.Count}    −{plan.Remove.Count}");
            foreach (var p in _pops.Where(p => p.IsPending || p.HasIssue || p.IsAllowed != SavedAllowed(p)))
            {
                string before = p.HasIssue ? p.StateText : Loc.T(p.Actual == RuleState.Allowed ? "state_allowed" : "state_blocked");
                Caption(body, p.Desc + "    " + before + " → " + Loc.T(p.IsAllowed ? "state_allowed" : "state_blocked"));
            }
            ActionButton(body, "close", dialog.Close, true);
            PresentDialog(dialog);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
        finally { SetBusy(false); }
    }

    void InitWorkspace()
    {
        Map.LocationChosen += p => SaveLocation(p);
        Map.FavoriteClicked += p =>
        {
            p.SetFlags(!p.Favorite, p.Excluded);
            S.Favorites = Codes(_pops.Where(row => row.Favorite));
            S.Save();
            ScheduleUiSync();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (Map.Picking && e.Key == System.Windows.Input.Key.Escape)
            {
                Map.Picking = false;
                MapHint.Text = Loc.T("map_hint");
                e.Handled = true;
            }
        };
        Closing += (_, e) =>
        {
            Map.FlushClick();
            if (DraftChanged() && MessageBox.Show(this, Loc.T("discard_confirm"), Title, MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) e.Cancel = true;
        };
    }
}
