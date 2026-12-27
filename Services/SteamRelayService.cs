using System.IO;
using System.Text.Json;

namespace CS2RegionPicker;

internal static class SteamRelayService
{
    const string SdrUrl = "https://api.steampowered.com/ISteamApps/GetSDRConfig/v1?appid=730";
    static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };


    public static async Task<(List<(string Code, string Desc, List<string> Ips, (double Lat, double Lon)? Geo)> Pops, string? Warning, bool Offline)> FetchAsync()
    {
        string path = Path.Combine(AppSettings.Folder, "relays.json");
        try
        {
            string json = await Http.GetStringAsync(SdrUrl).ConfigureAwait(false);
            var data = Parse(json);
            try { AtomicFile.Write(path, json); }
            catch (Exception ex) { return (data, ex.Message, false); }
            return (data, null, false);
        }
        catch (Exception ex)
        {
            foreach (var file in new[] { path, path + ".bak" })
            {
                if (!File.Exists(file)) continue;
                try { return (Parse(await File.ReadAllTextAsync(file)), ex.Message, true); }
                catch (Exception cacheError) { System.Diagnostics.Trace.WriteLine(cacheError); }
            }
            throw;
        }
    }

    static List<(string Code, string Desc, List<string> Ips, (double Lat, double Lon)? Geo)> Parse(string json)
    {

        var result = new List<(string, string, List<string>, (double, double)?)>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("pops", out var pops)) throw new Exception("Unexpected SDR response.");
        foreach (var pop in pops.EnumerateObject())
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(pop.Name, "^[a-zA-Z0-9_-]{1,64}$"))
                throw new InvalidDataException("Invalid relay code.");
            var ips = new List<string>();
            if (pop.Value.TryGetProperty("relays", out var relays) && relays.ValueKind == JsonValueKind.Array)
                foreach (var relay in relays.EnumerateArray())
                    if (relay.TryGetProperty("ipv4", out var ip) && ip.ValueKind == JsonValueKind.String)
                    {
                        var v = ip.GetString();
                        if (!System.Net.IPAddress.TryParse(v, out var address) ||
                            address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || address.ToString() != v)
                            throw new InvalidDataException("Invalid relay IPv4 address.");
                        if (!ips.Contains(v)) ips.Add(v);
                    }
            if (ips.Count == 0) continue;
            string desc = pop.Value.TryGetProperty("desc", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() ?? pop.Name : pop.Name;

            (double, double)? geo = null;
            if (pop.Value.TryGetProperty("geo", out var g) && g.ValueKind == JsonValueKind.Array && g.GetArrayLength() >= 2)
            {
                try
                {
                    double a = g[0].GetDouble(), b = g[1].GetDouble();

                    geo = Math.Abs(b) <= 90 ? (b, a) : (a, b);
                }
                catch { }
            }

            result.Add((pop.Name, desc, ips, geo));
        }
        if (result.Count == 0) throw new Exception("SDR response had no relays.");
        return result;
    }

}
