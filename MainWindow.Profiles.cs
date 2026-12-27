using Microsoft.Win32;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace CS2RegionPicker;

public partial class MainWindow
{
    string _profile = "";
    PingPolicy _policy = new();
    internal Action<Window> PresentDialog { get; set; } = window => window.ShowDialog();
    internal Func<Task<Firewall.Snapshot>> ReadRules { get; set; } = Firewall.ReadAsync;

    // A native modal window keeps the map and tray from changing the draft underneath it.
    Window Dialog(string key, out StackPanel body, double width = 520)
    {
        body = new StackPanel { Margin = new Thickness(24) };
        var dialog = new Window
        {
            Owner = this, Title = "BlyatBlocker · " + Loc.T(key), Icon = Icon,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Width = width,
            MaxHeight = Math.Min(700, SystemParameters.WorkArea.Height), SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, FontFamily = FontFamily, FontSize = 14,
            Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        dialog.SetResourceReference(BackgroundProperty, "CardBg");
        dialog.SetResourceReference(ForegroundProperty, "TextPrimary");
        dialog.SourceInitialized += (_, _) => ApplyTitleBarTheme(new System.Windows.Interop.WindowInteropHelper(dialog).Handle);
        body.Children.Add(new TextBlock { Text = Loc.T(key), FontSize = 28, FontWeight = FontWeights.Bold });
        return dialog;
    }

    Button ActionButton(Panel panel, string key, Action? action, bool primary = false)
    {
        var button = new Button { Content = Loc.T(key), Style = (Style)FindResource(primary ? "BtnPrimary" : "BtnSec"),
            Margin = new Thickness(0, 8, 8, 0), Padding = new Thickness(12, 4, 12, 4) };
        button.Click += (_, _) =>
        {
            try { action?.Invoke(); }
            catch (Exception ex) { MessageBox.Show(Window.GetWindow(button), ex.Message, "BlyatBlocker", MessageBoxButton.OK, MessageBoxImage.Error); }
        };
        panel.Children.Add(button);
        return button;
    }

    static TextBlock Caption(Panel panel, string text)
    {
        var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 5) };
        panel.Children.Add(label);
        return label;
    }

    static TextBox EntryBox(Panel panel, string value)
    {
        var box = new TextBox { Text = value, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 4, 0, 4) };
        box.SetResourceReference(BackgroundProperty, "InputBg");
        box.SetResourceReference(ForegroundProperty, "TextPrimary");
        box.SetResourceReference(BorderBrushProperty, "InputBorder");
        panel.Children.Add(box);
        return box;
    }

    static List<string> Codes(IEnumerable<PopItem> rows) =>
        rows.SelectMany(p => p.SubPops).Select(sp => sp.Code).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    static bool Matches(PopItem p, List<string> codes) =>
        p.SubPops.Any(sp => codes.Contains(sp.Code, StringComparer.OrdinalIgnoreCase));

    RegionProfile CaptureProfile() => new()
    {
        Allowed = Codes(_pops.Where(p => p.IsAllowed)), Scope = _scope.Copy(), Policy = _policy.Copy(),
        Favorites = Codes(_pops.Where(p => p.Favorite)), Excluded = Codes(_pops.Where(p => p.Excluded))
    };

    void LoadProfile(RegionProfile profile)
    {
        _scope = profile.Scope.Copy();
        _profile = profile.Name;
        _policy = profile.Policy.Copy();
        bool changed = ScopeChanged();
        foreach (var pop in _pops)
        {
            pop.ScopePending = changed;
            pop.SetFlags(Matches(pop, profile.Favorites), Matches(pop, profile.Excluded));
            pop.IsAllowed = Matches(pop, profile.Allowed);
        }
        ShowScope();
        ScheduleUiSync();
        if (S.PickerEnabled) Log(Loc.T("preview"), Warn);
    }

    void Profiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = Dialog("profiles", out var body, 600);
        Caption(body, Loc.T("preview"));
        var list = new ListBox { Height = 145, Padding = new Thickness(6) };
        list.SetResourceReference(BackgroundProperty, "InputBg");
        list.SetResourceReference(ForegroundProperty, "TextPrimary");
        body.Children.Add(list);
        Caption(body, Loc.T("profile_name"));
        var name = EntryBox(body, "");
        name.MaxLength = 48;
        var summary = Caption(body, "");
        var buttons = new WrapPanel();
        body.Children.Add(buttons);

        RegionProfile Selected() => list.SelectedIndex >= 0 ? S.Profiles[list.SelectedIndex] :
            throw new InvalidOperationException(Loc.T("choose_profile"));

        void Refresh(string selected)
        {
            list.ItemsSource = S.Profiles.Select(p => (p.Name == S.DefaultProfile ? "★  " : "") + p.Name).ToList();
            list.SelectedIndex = S.Profiles.FindIndex(p => p.Name == selected);
            if (list.SelectedIndex < 0) { name.Clear(); summary.Text = ""; }
        }

        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= S.Profiles.Count) return;
            var p = Selected();
            name.Text = p.Name;
            summary.Text = ScopeName(p.Scope.Mode) + " · " + _pops.Count(row => Matches(row, p.Allowed))
                + " " + Loc.T("state_allowed") + " · " + p.Policy.Limit + " ms";
        };

        void Store(RegionProfile p, string title, RegionProfile? replace = null)
        {
            p.Name = title.Trim();
            if (!p.Valid() || S.Profiles.Any(other => other != replace &&
                other.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException(Loc.T("invalid_profile"));
            if (replace == null) S.Profiles.Add(p);
            else
            {
                if (S.DefaultProfile == replace.Name) S.DefaultProfile = p.Name;
                if (_profile == replace.Name) _profile = p.Name;
                S.Profiles[S.Profiles.IndexOf(replace)] = p;
            }
            S.Save();
            Refresh(p.Name);
            ShowProfile();
        }

        ActionButton(buttons, "load_profile", () => { LoadProfile(Selected()); dialog.Close(); }, true);
        ActionButton(buttons, "new_profile", () => Store(CaptureProfile(), name.Text));
        ActionButton(buttons, "overwrite", () =>
        {
            var old = Selected();
            if (MessageBox.Show(dialog, Loc.T("overwrite") + " · " + old.Name + "?", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                Store(CaptureProfile(), name.Text, old);
        });
        ActionButton(buttons, "rename", () => Store(Selected().Copy(), name.Text, Selected()));
        ActionButton(buttons, "duplicate", () =>
        {
            var p = Selected().Copy();
            int suffix = 2;
            string title;
            do { title = p.Name[..Math.Min(40, p.Name.Length)] + " (" + suffix++ + ")"; }
            while (S.Profiles.Any(other => other.Name.Equals(title, StringComparison.OrdinalIgnoreCase)));
            Store(p, title);
        });
        ActionButton(buttons, "default_profile", () =>
        {
            var p = Selected();
            S.DefaultProfile = S.DefaultProfile == p.Name ? "" : p.Name;
            S.Save();
            Refresh(p.Name);
        });
        ActionButton(buttons, "delete", () =>
        {
            var p = Selected();
            if (MessageBox.Show(dialog, Loc.T("delete") + " · " + p.Name + "?", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (S.DefaultProfile == p.Name) S.DefaultProfile = "";
            if (_profile == p.Name) _profile = "";
            S.Profiles.Remove(p);
            S.Save();
            Refresh("");
            ShowProfile();
        });
        ActionButton(buttons, "import", () =>
        {
            var open = new OpenFileDialog { Filter = "JSON|*.json" };
            if (open.ShowDialog(dialog) != true) return;
            var p = RegionProfile.Import(open.FileName);
            Store(p, p.Name);
        });
        ActionButton(buttons, "export", () =>
        {
            var p = Selected();
            var save = new SaveFileDialog { Filter = "JSON|*.json", FileName = "BlyatBlocker.json" };
            if (save.ShowDialog(dialog) == true)
                File.WriteAllText(save.FileName, JsonSerializer.Serialize(p, new JsonSerializerOptions { WriteIndented = true }));
        });
        ActionButton(buttons, "close", dialog.Close);
        Refresh(_profile);
        PresentDialog(dialog);
    }

    void ShowProfile()
    {
        ProfileSummary.Text = _profile.Length == 0 ? "" : Loc.T("profiles") + " · " + _profile;
        ProfileSummary.ToolTip = _profile;
    }
}
