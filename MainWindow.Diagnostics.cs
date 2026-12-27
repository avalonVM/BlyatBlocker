using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;

namespace CS2RegionPicker;

public partial class MainWindow
{
    DateTime? _relayTime;
    bool _offline;

    void Diagnostics_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var dialog = Dialog("diagnostics", out var body, 570);
        Caption(body, Loc.T("repair_hint"));
        var result = Caption(body, Loc.T("working"));
        result.LineHeight = 24;
        var buttons = new WrapPanel();
        body.Children.Add(buttons);
        var check = ActionButton(buttons, "check", null);
        var repair = ActionButton(buttons, "repair", null, true);
        ActionButton(buttons, "close", dialog.Close);
        bool running = false;
        dialog.Closing += (_, args) => args.Cancel = running;

        async Task Inspect(bool fix)
        {
            if (running) return;
            running = true;
            check.IsEnabled = repair.IsEnabled = false;
            result.Text = Loc.T("working");
            var lines = new List<string>();
            void Line(bool pass, string label) => lines.Add((pass ? "✓  " : "!  ") + label);
            try
            {
                using var owner = WindowsIdentity.GetCurrent();
                var admin = new WindowsPrincipal(owner).IsInRole(WindowsBuiltInRole.Administrator);
                Line(admin, Loc.T("admin"));
                Line(!_offline && _relayTime != null, "Valve SDR · " + (_offline ? Loc.T("offline") :
                    _relayTime?.ToString("g") ?? Loc.T("unknown")));
                var snapshot = await ReadRules();
                DisplayRules(snapshot);
                Line(snapshot.Active, "Windows Firewall");
                bool valid = true;
                try { S.Scope.Targets(); }
                catch (Exception ex) { valid = false; Line(false, ex.Message); }
                if (valid) Line(true, Loc.T("programs") + " · " + ScopeName(S.Scope.Mode));
                bool known = !S.PickerEnabled || S.HasSelection && _pops.Count != 0 &&
                    Fingerprint(_pops) == S.AppliedFingerprint;
                if (!known || !valid && S.PickerEnabled)
                {
                    Line(false, Loc.T("no_plan"));
                    return;
                }
                var blocked = _pops.SelectMany(p => p.SubPops)
                    .Where(p => S.BlockedCodes.Contains(p.Code, StringComparer.OrdinalIgnoreCase)).ToList();
                var desired = !S.PickerEnabled || blocked.Count == 0 ? new List<Firewall.Rule>() :
                    Firewall.Desired(blocked, S.Scope);
                if (fix)
                {
                    S.PendingAction = S.PickerEnabled ? "apply" : "clear";
                    S.Commit();
                    snapshot = await Firewall.ApplyAsync(desired);
                    DisplayRules(snapshot);
                }
                var diff = Firewall.Compare(snapshot, desired);
                int duplicates = snapshot.Entries.Where(r => r.Value != null)
                    .GroupBy(r => r.Value).Sum(g => g.Count() - 1);
                Line(diff.Add.Count == 0, $"{Loc.T("rules")} · {desired.Count - diff.Add.Count}/{desired.Count}");
                Line(diff.Remove.Count == 0, $"{Loc.T("extra")} · {diff.Remove.Count}");
                Line(duplicates == 0, $"{Loc.T("duplicates")} · {duplicates}");
                bool ok = diff.Add.Count == 0 && diff.Remove.Count == 0 && (snapshot.Active || desired.Count == 0);
                if (fix && ok) { S.PendingAction = ""; S.Commit(); }
                if (!ok && S.NotifyRules) Alert(Loc.T("verify_error"));
                repair.IsEnabled = admin && (!ok || S.PendingAction != "");
            }
            catch (Exception ex)
            {
                Line(false, ex.Message);
                if (S.NotifyRules) Alert(Loc.T("verify_error"));
                DisplayRules(await InspectAsync());
                repair.IsEnabled = false;
            }
            finally
            {
                result.Text = string.Join(Environment.NewLine, lines) + Environment.NewLine + DateTime.Now.ToString("G");
                SyncPickerToggle();
                check.IsEnabled = true;
                running = false;
            }
        }

        check.Click += async (_, _) => await Inspect(false);
        repair.Click += async (_, _) => await Inspect(true);
        _ = Inspect(false);
        PresentDialog(dialog);
    }
}
