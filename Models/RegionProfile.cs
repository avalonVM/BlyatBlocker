using System.IO;
using System.Text.Json;

namespace CS2RegionPicker;

public sealed class PingPolicy
{
    public int Limit { get; set; } = 40;
    public int Top { get; set; }
    public bool KeepFavorites { get; set; } = true;
    public bool BlockTimeouts { get; set; }

    public PingPolicy Copy() => (PingPolicy)MemberwiseClone();
    public bool Valid => Limit is >= 1 and <= 2000 && Top is 0 or 3 or 5 or 10;
}

public sealed class RegionProfile
{
    public string Name { get; set; } = "";
    public ProgramScope Scope { get; set; } = new();
    public PingPolicy Policy { get; set; } = new();
    public List<string> Allowed { get; set; } = new();
    public List<string> Favorites { get; set; } = new();
    public List<string> Excluded { get; set; } = new();

    public bool Valid() => !string.IsNullOrWhiteSpace(Name) && Name.Length <= 48 && !Name.Any(char.IsControl)
        && Scope?.Programs != null && Scope.Cs2Path != null && Enum.IsDefined(Scope.Mode)
        && Scope.Programs.All(p => !string.IsNullOrWhiteSpace(p)) && Policy?.Valid == true
        && new[] { Allowed, Favorites, Excluded }.All(list => list != null &&
            list.All(c => !string.IsNullOrEmpty(c) && c.Length <= 64 && c.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')));

    public static RegionProfile Import(string path)
    {
        if (new FileInfo(path).Length > 1_048_576) throw new InvalidDataException(Loc.T("invalid_profile"));
        var profile = JsonSerializer.Deserialize<RegionProfile>(File.ReadAllText(path));
        if (profile?.Valid() != true) throw new InvalidDataException(Loc.T("invalid_profile"));
        return profile;
    }

    public RegionProfile Copy() => new()
    {
        Name = Name, Scope = Scope.Copy(), Policy = Policy.Copy(),
        Allowed = new(Allowed), Favorites = new(Favorites), Excluded = new(Excluded)
    };
}
