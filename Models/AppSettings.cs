using System.IO;
using System.Text.Json;
using System.Windows;

namespace CS2RegionPicker;

public class AppSettings
{
    // null follows Windows. Existing true/false settings remain manual overrides.
    public bool? DarkMode { get; set; }
    public List<RegionProfile> Profiles { get; set; } = new();
    public string DefaultProfile { get; set; } = "";
    public PingPolicy Policy { get; set; } = new();
    public List<string> Favorites { get; set; } = new();
    public List<string> Excluded { get; set; } = new();
    public bool Animations { get; set; } = true;
    public bool Lines { get; set; } = true;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public int Zoom { get; set; } = 1;
    public int Interval { get; set; } = 30;
    public int Timeout { get; set; } = 1000;
    public int Samples { get; set; } = 4;
    public bool NotifyRules { get; set; } = true;
    public bool NotifyRegions { get; set; } = true;
    public bool NotifyUpdates { get; set; } = true;
    public bool LivePing { get; set; } = true;
    public bool MinimizeToTray { get; set; }
    public bool StartHidden { get; set; }
    public bool Notifications { get; set; }
    public ProgramScope Scope { get; set; } = new();
    public bool PickerEnabled { get; set; } = true;
    public string PendingAction { get; set; } = "";
    public string Language { get; set; } = "en";

    public List<string> BlockedCodes { get; set; } = new();
    public List<string> KnownCodes { get; set; } = new();
    public bool HasSelection { get; set; } = false;
    public string AppliedFingerprint { get; set; } = "";

    public Dictionary<string, string> GeoCache { get; set; } = new();

    public double PanelX { get; set; } = -1;
    public double PanelY { get; set; } = -1;
    public double PanelW { get; set; } = 238;
    public double PanelH { get; set; } = 180;

    internal static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CS2RegionPicker");

    static string FilePath => Path.Combine(Folder, "settings.json");

    public static string? LoadWarning { get; private set; }

    public static AppSettings Load() => Load(FilePath);

    internal static AppSettings Load(string file)
    {
        LoadWarning = null;
        foreach (var path in new[] { file, file + ".bak" })
        {
            if (!File.Exists(path)) continue;
            try
            {
                var value = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path));
                if (value?.Scope?.Programs == null || value.KnownCodes == null || value.BlockedCodes == null
                    || value.GeoCache == null || value.Language == null || value.PendingAction == null
                    || !Enum.IsDefined(value.Scope.Mode)) throw new InvalidDataException(path);
                value.Interval = Math.Clamp(value.Interval, 10, 600);
                value.Timeout = Math.Clamp(value.Timeout, 250, 5000);
                value.Samples = Math.Clamp(value.Samples, 2, 10);
                value.Zoom = Math.Clamp(value.Zoom, 1, 8);
                value.Profiles ??= new();
                value.Profiles.RemoveAll(p => p == null || !p.Valid());
                value.Favorites ??= new();
                value.Excluded ??= new();
                if (value.Policy?.Valid != true) value.Policy = new();
                return value;
            }
            catch (Exception ex) { LoadWarning = ex.Message; }
        }
        return new();
    }

    public void Commit() => AtomicFile.Write(FilePath, JsonSerializer.Serialize(this,
        new JsonSerializerOptions { WriteIndented = true }));

    public void Save()
    {
        try { Commit(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "BlyatBlocker", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
}

internal static class AtomicFile
{
    public static void Write(string path, string data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(System.Text.Encoding.UTF8.GetBytes(data));
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
            else File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
