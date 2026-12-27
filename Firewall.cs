using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace CS2RegionPicker;

internal static class Firewall
{
    const string LegacyPrefix = "CS2RegionPicker_";
    static readonly Regex Current = new(
        @"^BlyatBlocker - (?<code>[a-z0-9_-]+) - (TCP|UDP) (IN|OUT)(?: #\d+)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    const int AllProfiles = int.MaxValue;
    static readonly Regex Legacy = new(
        @"^CS2RegionPicker_(?<code>[a-z0-9_-]+?)_(?:(?:tcp|udp)_)?(?:in|out)(?:_[a-f0-9]{32})?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal record Rule(string Code, string Addresses, string Program, int Protocol, int Direction);
    internal record Entry(string Name, string Code, Rule? Value);
    internal record Snapshot(List<Entry> Entries, bool Active);
    internal record Plan(List<Rule> Add, List<Entry> Remove);

    internal static string? RegionCode(string name)
    {
        var match = Current.Match(name);
        if (!match.Success) match = Legacy.Match(name);
        return match.Success ? match.Groups["code"].Value.ToLowerInvariant() : null;
    }

    internal static string ReserveName(Rule spec, HashSet<string> used)
    {
        string proto = spec.Protocol == 6 ? "TCP" : "UDP";
        string direction = spec.Direction == 1 ? "IN" : "OUT";
        string label = $"BlyatBlocker - {spec.Code.ToUpperInvariant()} - {proto} {direction}";
        string name = label;
        // Windows removes by name. Reserve distinct names for other EXEs and staged replacements.
        for (int i = 2; !used.Add(name); i++) name = $"{label} #{i}";
        return name;
    }

    static string Addresses(string raw) => string.Join(",", raw.Split(',', StringSplitOptions.TrimEntries)
        .Select(ip => Regex.Replace(ip, @"/(?:32|255\.255\.255\.255)$", ""))
        .Distinct().OrderBy(ip => ip, StringComparer.Ordinal));

    public static List<Rule> Desired(IEnumerable<(string Code, List<string> Ips)> regions, ProgramScope scope)
    {
        var programs = scope.Targets();
        return (from region in regions
                let addresses = Addresses(string.Join(",", region.Ips))
                from program in programs
                from protocol in new[] { 6, 17 }
                from direction in new[] { 1, 2 }
                select new Rule(region.Code.ToLowerInvariant(), addresses, program.ToUpperInvariant(), protocol, direction))
                .Distinct().ToList();
    }

    public static Plan Compare(Snapshot actual, IEnumerable<Rule> desired)
    {
        var missing = desired.ToHashSet();
        var obsolete = new List<Entry>();
        // Remove(name) cannot distinguish duplicate names. Replace the whole group.
        foreach (var group in actual.Entries.GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
        {
            var first = group.First();
            if (!first.Name.StartsWith(LegacyPrefix, StringComparison.OrdinalIgnoreCase) &&
                group.Count() == 1 && first.Value != null && missing.Remove(first.Value)) continue;
            obsolete.AddRange(group);
        }
        return new(missing.ToList(), obsolete);
    }

    static dynamic Create(string id) => Activator.CreateInstance(Type.GetTypeFromProgID(id, true)!)!;
    static bool Any(string? s) => string.IsNullOrEmpty(s) || s == "*";

    static Snapshot Read(object instance)
    {
        dynamic policy = instance;
        int profiles = policy.CurrentProfileTypes;
        bool active = profiles != 0 && (int)policy.LocalPolicyModifyState == 0;
        foreach (int profile in new[] { 1, 2, 4 })
            if ((profiles & profile) != 0 && !(bool)policy.FirewallEnabled[profile]) active = false;

        var entries = new List<Entry>();
        foreach (dynamic rule in (IEnumerable)policy.Rules)
        {
            try
            {
                string name = rule.Name;
                if (name.Equals(LegacyPrefix + "selftest", StringComparison.OrdinalIgnoreCase))
                {
                    entries.Add(new(name, "", null));
                    continue;
                }
                string? code = RegionCode(name);
                if (code == null) continue;
                int protocol = rule.Protocol;
                Rule? value = null;
                if ((protocol == 6 || protocol == 17) && (bool)rule.Enabled && (int)rule.Action == 0
                    && ((int)rule.Profiles & 7) == 7 && Any((string?)rule.LocalPorts)
                    && Any((string?)rule.RemotePorts) && Any((string?)rule.LocalAddresses)
                    && Any((string?)rule.ServiceName) && rule.Interfaces == null
                    && string.Equals((string?)rule.InterfaceTypes, "All", StringComparison.OrdinalIgnoreCase))
                {
                    string program = (string?)rule.ApplicationName ?? "";
                    value = new(code, Addresses((string)rule.RemoteAddresses), program.ToUpperInvariant(),
                        protocol, (int)rule.Direction);
                }
                entries.Add(new(name, code, value));
            }
            finally { Marshal.ReleaseComObject((object)rule); }
        }
        return new(entries, active);
    }

    public static Task<Snapshot> ReadAsync() => Task.Run(() =>
    {
        object policy = Create("HNetCfg.FwPolicy2");
        try { return Read(policy); }
        finally { Marshal.ReleaseComObject(policy); }
    });

    static string Add(object collection, Rule spec, string name)
    {
        dynamic rule = Create("HNetCfg.FWRule");
        try
        {
            rule.Name = name;
            rule.Description = "BlyatBlocker · Valve SDR · " + spec.Code;
            rule.Protocol = spec.Protocol;
            rule.Direction = spec.Direction;
            rule.RemoteAddresses = spec.Addresses;
            if (spec.Program.Length > 0) rule.ApplicationName = spec.Program;
            rule.Profiles = AllProfiles;
            rule.Action = 0;
            rule.Enabled = true;
            ((dynamic)collection).Add(rule);
            return name;
        }
        finally { Marshal.ReleaseComObject((object)rule); }
    }

    public static Task<Snapshot> ApplyAsync(List<Rule> desired) => Task.Run(() =>
    {
        object policy = Create("HNetCfg.FwPolicy2");
        try
        {
            var before = Read(policy);
            var plan = Compare(before, desired);
            if (plan.Add.Count == 0 && plan.Remove.Count == 0) return before;
            dynamic rules = ((dynamic)policy).Rules;
            try
            {
                // Commit replacements first. Never remove prior coverage if staging failed.
                var staged = new List<string>();
                try
                {
                    var used = before.Entries.Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    foreach (var spec in plan.Add) staged.Add(Add((object)rules, spec, ReserveName(spec, used)));
                    if (staged.Count > 0 && Compare(Read(policy), desired).Add.Count != 0)
                        throw new InvalidDataException(Loc.T("verify_error"));
                }
                catch
                {
                    foreach (string name in staged)
                    {
                        try { rules.Remove(name); }
                        catch (COMException ex) { System.Diagnostics.Trace.WriteLine(ex); }
                    }
                    throw;
                }
                foreach (var entry in plan.Remove) rules.Remove(entry.Name);
            }
            finally { Marshal.ReleaseComObject((object)rules); }
            return Read(policy);
        }
        finally { Marshal.ReleaseComObject(policy); }
    });
}
