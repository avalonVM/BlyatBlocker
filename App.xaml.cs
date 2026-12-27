using System;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace CS2RegionPicker;

public partial class App : Application
{
    public static AppSettings Settings { get; private set; } = new();

    readonly Mutex _instance = new(false, @"Local\BlyatBlocker");

    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            if (!_instance.WaitOne(TimeSpan.FromSeconds(4))) { Shutdown(); return; }
        }
        catch (AbandonedMutexException) { /* recover the persisted operation */ }
        Settings = AppSettings.Load();
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance.Dispose();
        base.OnExit(e);
    }
}

public static class ThemeManager
{

    public static bool WindowsAppsUseDarkMode()
    {
        try
        {
            const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
            return Microsoft.Win32.Registry.GetValue(key, "AppsUseLightTheme", 1) is 0;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            return false;
        }
    }

    static readonly (string Key, string Dark, string Light)[] Palette =
    {
        ("WinBg", "#181B20", "#FFFFFF"),
        ("CardBg", "#262A31", "#FFFFFF"),
        ("CardBorder", "#505660", "#C8CCD1"),
        ("InputBg", "#202329", "#F1F2F4"),
        ("InputBorder", "#9298A2", "#7F858E"),
        ("TextPrimary", "#FFFFFF", "#181B20"),
        ("TextSecondary", "#C8CCD1", "#4E545E"),
        ("Accent", "#FFB386", "#A33300"),
        ("AccentHover", "#FF762E", "#A33300"),
        ("Pending", "#8BC4FF", "#164E90"),
        ("Success", "#83E1B1", "#215E42"),
        ("Warning", "#FFB386", "#A33300"),
        ("Error", "#FF929B", "#A12632"),
        ("LogBg", "#202329", "#F1F2F4"),
        ("BtnSecBg", "#343941", "#F1F2F4"),
        ("BtnSecHover", "#494039", "#FFE0CC"),
        ("DropdownBg", "#262A31", "#FFFFFF"),
        ("DropdownHover", "#494039", "#FFE0CC"),
        ("ToggleTrackBg", "#7F858E", "#707680"),
        ("ToggleOnBg", "#FF762E", "#FF762E"),
        ("ToggleKnobBg", "#FFFFFF", "#FFFFFF"),
        ("ScrollThumb", "#9298A2", "#7F858E"),
        ("ScrollThumbHover", "#FFB386", "#A33300"),
        ("MapSea", "#202329", "#F1F2F4"),
        ("MapLand", "#464D58", "#C8CCD1"),
        ("MapGrid", "#69707A", "#9298A2"),
    };

    public static void Apply(bool dark)
    {
        var r = Application.Current.Resources;
        foreach (var (key, darkHex, lightHex) in Palette)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? darkHex : lightHex));
            b.Freeze();
            r[key] = b;
        }
    }
}
