using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CS2RegionPicker;

public partial class MainWindow
{
    ProgramScope _scope = new();
    ProgramScope _editing = new();
    List<string> _running = new();
    record ProgramRow(string Path)
    {
        public string Name => System.IO.Path.GetFileName(Path);
    }

    static string ScopeName(ScopeMode mode) => Loc.T(mode switch
    {
        ScopeMode.SystemWide => "systemwide",
        ScopeMode.Cs2 => "only_cs2",
        _ => "custom"
    });

    void ShowScope()
    {
        ProgramsBtn.Content = Loc.T("programs");
        ScopeSummary.Text = Loc.T("programs") + " · " + ScopeName(_scope.Mode)
            + (_scope.Mode == ScopeMode.Custom ? $" ({_scope.Programs.Count})" : "")
            + (ScopeChanged() ? " · " + Loc.T("state_pending") : "");
    }

    bool ScopeChanged() => _scope.Mode != S.Scope.Mode ||
        (_scope.Mode == ScopeMode.Cs2 && !string.Equals(S.Scope.Cs2Path, _scope.Cs2Path, StringComparison.OrdinalIgnoreCase)) ||
        (_scope.Mode == ScopeMode.Custom && !_scope.Programs.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(S.Scope.Programs));

    async void Programs_Click(object sender, RoutedEventArgs e)
    {
        OpenPrograms();
        await RefreshRunningAsync();
    }

    internal void OpenPrograms()
    {
        _editing = _scope.Copy();
        ProgramsTitle.Text = Loc.T("programs");
        ProgramsHint.Text = Loc.T("program_hint");
        BrowsePrograms.Content = Loc.T("browse_exe");
        RefreshPrograms.Content = Loc.T("refresh");
        AddPrograms.Content = Loc.T("add");
        RemovePrograms.Content = Loc.T("remove");
        CancelPrograms.Content = Loc.T("confirm_cancel");
        UsePrograms.Content = Loc.T("use_scope");
        RunningTitle.Text = Loc.T("running");
        SelectedTitle.Text = Loc.T("selection");
        ProgramFilter.ToolTip = Loc.T("filter");
        System.Windows.Automation.AutomationProperties.SetName(ProgramFilter, Loc.T("filter"));
        ProgramFilter.Text = "";
        _running.Clear();
        ModeBox.ItemsSource = Enum.GetValues<ScopeMode>().Select(ScopeName).ToArray();
        ModeBox.SelectedIndex = (int)_editing.Mode;
        ProgramsOverlay.Visibility = Visibility.Visible;
        ModeBox.Focus();
    }

    void ModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ModeBox.SelectedIndex < 0) return;
        _editing.Mode = (ScopeMode)ModeBox.SelectedIndex;
        ProgramEditor.Visibility = _editing.Mode == ScopeMode.SystemWide ? Visibility.Collapsed : Visibility.Visible;
        RunningList.SelectionMode = _editing.Mode == ScopeMode.Cs2 ? SelectionMode.Single : SelectionMode.Multiple;
        ProgramError.Text = "";
        RefreshLists();
    }

    void RefreshLists()
    {
        bool cs = _editing.Mode == ScopeMode.Cs2;
        var selected = cs ? new[] { _editing.Cs2Path }.Where(p => !string.IsNullOrEmpty(p)) : _editing.Programs.AsEnumerable();
        ProgramList.ItemsSource = selected.Select(p => new ProgramRow(p)).ToList();
        RunningList.ItemsSource = _running.Where(p => (!cs || IsCs2(p)) &&
            p.Contains(ProgramFilter.Text.Trim(), StringComparison.OrdinalIgnoreCase))
            .Select(p => new ProgramRow(p)).ToList();
    }

    static bool IsCs2(string path) => string.Equals(Path.GetFileName(path), "cs2.exe", StringComparison.OrdinalIgnoreCase);

    async Task RefreshRunningAsync()
    {
        if (!RefreshPrograms.IsEnabled) return;
        RefreshPrograms.IsEnabled = false;
        try
        {
            _running = await Task.Run(ProgramScope.Running);
            if (!ProgramScope.Valid(_editing.Cs2Path))
                _editing.Cs2Path = _running.FirstOrDefault(IsCs2) ?? _editing.Cs2Path;
            RefreshLists();
        }
        catch (Exception ex) { ProgramError.Text = ex.Message; }
        finally { RefreshPrograms.IsEnabled = true; }
    }

    async void RefreshPrograms_Click(object s, RoutedEventArgs e) => await RefreshRunningAsync();
    void ProgramFilter_Changed(object s, TextChangedEventArgs e) { if (RunningList != null) RefreshLists(); }

    void IncludePrograms(IEnumerable<string> paths)
    {
        ProgramError.Text = "";
        foreach (var path in paths.ToArray())
        {
            if (!ProgramScope.Valid(path) || (_editing.Mode == ScopeMode.Cs2 && !IsCs2(path)))
            {
                ProgramError.Text = Loc.T("invalid_program");
                continue;
            }
            if (_editing.Mode == ScopeMode.Cs2) _editing.Cs2Path = path;
            else if (!_editing.Programs.Contains(path, StringComparer.OrdinalIgnoreCase)) _editing.Programs.Add(path);
        }
        RefreshLists();
    }

    void BrowsePrograms_Click(object s, RoutedEventArgs e)
    {
        bool cs = _editing.Mode == ScopeMode.Cs2;
        var dialog = new OpenFileDialog
        {
            Filter = cs ? "CS2|cs2.exe" : "EXE|*.exe", Multiselect = !cs,
            CheckFileExists = true, Title = Loc.T("browse_exe")
        };
        if (dialog.ShowDialog(this) == true) IncludePrograms(dialog.FileNames);
    }

    void AddPrograms_Click(object s, RoutedEventArgs e) =>
        IncludePrograms(RunningList.SelectedItems.Cast<ProgramRow>().Select(p => p.Path));

    void RemovePrograms_Click(object s, RoutedEventArgs e)
    {
        foreach (var row in ProgramList.SelectedItems.Cast<ProgramRow>().ToArray())
            if (_editing.Mode == ScopeMode.Cs2) _editing.Cs2Path = "";
            else _editing.Programs.Remove(row.Path);
        RefreshLists();
    }

    void UsePrograms_Click(object s, RoutedEventArgs e)
    {
        try { _editing.Targets(); }
        catch (Exception ex) { ProgramError.Text = ex.Message; return; }
        _scope = _editing.Copy();
        ShowScope();
        bool changed = ScopeChanged();
        foreach (var pop in _pops) pop.ScopePending = changed;
        ScheduleUiSync();
        CancelPrograms_Click(s, e);
    }

    void CancelPrograms_Click(object s, RoutedEventArgs e)
    {
        ProgramsOverlay.Visibility = Visibility.Collapsed;
        ProgramsBtn.Focus();
    }

    void Programs_KeyDown(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { CancelPrograms_Click(s, e); e.Handled = true; }
    }
}
