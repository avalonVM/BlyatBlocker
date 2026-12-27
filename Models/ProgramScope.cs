using System.Diagnostics;
using System.IO;

namespace CS2RegionPicker;

public enum ScopeMode { SystemWide, Cs2, Custom }

public sealed class ProgramScope
{
    public ScopeMode Mode { get; set; }
    public string Cs2Path { get; set; } = "";
    public List<string> Programs { get; set; } = new();

    public ProgramScope Copy() => new() { Mode = Mode, Cs2Path = Cs2Path, Programs = new(Programs) };

    public static bool Valid(string? path) => !string.IsNullOrWhiteSpace(path)
        && Path.IsPathFullyQualified(path) && char.IsAsciiLetter(path[0]) && path[1] == ':'
        && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path);

    public string[] Targets()
    {
        if (Mode == ScopeMode.SystemWide) return new[] { "" };
        if (Mode == ScopeMode.Cs2 && Valid(Cs2Path) &&
            string.Equals(Path.GetFileName(Cs2Path), "cs2.exe", StringComparison.OrdinalIgnoreCase))
            return new[] { Cs2Path };
        if (Mode == ScopeMode.Custom && Programs.Count > 0 && Programs.All(Valid))
            return Programs.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        throw new InvalidDataException(Loc.T("invalid_program"));
    }

    public static List<string> Running()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    var path = process.MainModule?.FileName;
                    if (Valid(path)) paths.Add(path!);
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException
                    or NotSupportedException or UnauthorizedAccessException) { /* exited or protected */ }
            }
        }
        return paths.OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase).ToList();
    }
}
