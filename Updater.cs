using System;
using System.Diagnostics;
using System.Security.Cryptography;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;

namespace CS2RegionPicker;

public static class Updater
{
    public const string Repo = "avalonVM/BlyatBlocker";
    const string ApiLatest = "https://api.github.com/repos/" + Repo + "/releases/latest";
    public const string ReleasesPage = "https://github.com/" + Repo + "/releases/latest";

    static readonly HttpClient Http = CreateClient(TimeSpan.FromMinutes(5), true);
    static readonly HttpClient NoRedirect = CreateClient(TimeSpan.FromSeconds(15), false);

    static HttpClient CreateClient(TimeSpan timeout, bool followRedirects)
    {
        var c = new HttpClient(new System.Net.Http.HttpClientHandler { AllowAutoRedirect = followRedirects })
        {
            Timeout = timeout
        };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("BlyatBlocker");
        return c;
    }

    public static Version Current
    {
        get
        {
            Version v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
        }
    }

    public sealed record ReleaseInfo(Version Version, string Tag, string? ExeUrl);

    static readonly string? ReleaseKey = ReadKey();
    static string? ReadKey()
    {
        using var stream = typeof(Updater).Assembly.GetManifestResourceStream("BlyatBlocker.ReleaseKey");
        if (stream == null) return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static async Task<ReleaseInfo?> CheckAsync()
    {
        ReleaseInfo? info = await CheckViaRedirectAsync();
        if (info != null) return info;
        return await CheckViaApiAsync();
    }

    static async Task<ReleaseInfo?> CheckViaRedirectAsync()
    {
        try
        {
            using HttpResponseMessage resp = await NoRedirect.GetAsync(
                "https://github.com/" + Repo + "/releases/latest");

            Uri? loc = resp.Headers.Location;
            if (loc == null) return null;

            string path = loc.ToString();
            int i = path.LastIndexOf("/tag/", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;

            string tag = Uri.UnescapeDataString(path.Substring(i + 5).Trim('/'));
            Version? v = ParseTag(tag);
            if (v == null) return null;

            string exeUrl = "https://github.com/" + Repo + "/releases/download/" +
                            Uri.EscapeDataString(tag) + "/BlyatBlocker.exe";
            return new ReleaseInfo(v, tag, ReleaseKey == null ? null : exeUrl);
        }
        catch { return null; }
    }

    static Version? ParseTag(string tag)
    {
        string clean = tag.TrimStart('v', 'V').Trim();
        if (clean.Length == 0) return null;
        if (!clean.Contains('.')) clean += ".0";
        if (!Version.TryParse(clean, out Version? v)) return null;
        return new Version(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0));
    }

    static async Task<ReleaseInfo?> CheckViaApiAsync()
    {
        string json = await Http.GetStringAsync(ApiLatest);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        string tag = root.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String
            ? t.GetString() ?? "" : "";
        Version? latest = ParseTag(tag);
        if (latest == null) return null;

        string? exeUrl = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in assets.EnumerateArray())
            {
                string name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                if (name.Equals("BlyatBlocker.exe", StringComparison.OrdinalIgnoreCase) &&
                    a.TryGetProperty("browser_download_url", out var u))
                {
                    exeUrl = u.GetString();
                    break;
                }
            }
        }

        return new ReleaseInfo(latest, tag, ReleaseKey == null ? null : exeUrl);
    }

    public static async Task DownloadAndInstallAsync(string exeUrl, IProgress<int>? progress, Action? onInstalling = null)
    {
        string currentExe = Environment.ProcessPath ?? throw new Exception("Cannot resolve exe path.");
        if (ReleaseKey == null) throw new InvalidOperationException(Loc.T("unsigned"));
        if (!string.Equals(Path.GetFileName(currentExe), "BlyatBlocker.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(currentExe);

        string temp = currentExe + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string old = currentExe + ".old";
        try
        {
            using (HttpResponseMessage resp = await Http.GetAsync(exeUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? -1;
                await using Stream src = await resp.Content.ReadAsStreamAsync();
                await using FileStream dst = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                byte[] buf = new byte[81920];
                long done = 0;
                int lastPct = -1;
                int read;
                while ((read = await src.ReadAsync(buf)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, read));
                    done += read;
                    if (total > 0)
                    {
                        int pct = (int)(done * 100 / total);
                        if (pct != lastPct)
                        {
                            lastPct = pct;
                            progress?.Report(pct);
                        }
                    }
                }
            }

            byte[] signature = await Http.GetByteArrayAsync(exeUrl + ".sig");
            using var rsa = RSA.Create();
            rsa.ImportFromPem(ReleaseKey);
            using (var file = File.OpenRead(temp))
            {
                if (!rsa.VerifyData(file, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
                    throw new CryptographicException(Loc.T("unsigned"));
            }
            var version = FileVersionInfo.GetVersionInfo(temp);
            if (new Version(version.FileMajorPart, version.FileMinorPart, version.FileBuildPart) <= Current)
                throw new InvalidDataException(Loc.T("unsigned"));

            onInstalling?.Invoke();
            File.Replace(temp, currentExe, old);
            try
            {
                using var process = Process.Start(new ProcessStartInfo(currentExe) { UseShellExecute = true })
                    ?? throw new InvalidOperationException(currentExe);
            }
            catch
            {
                File.Replace(old, currentExe, null);
                throw;
            }
            Application.Current.Shutdown();
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static void CleanupOldVersion()
    {
        string? path = Environment.ProcessPath;
        if (!string.Equals(Path.GetFileName(path), "BlyatBlocker.exe", StringComparison.OrdinalIgnoreCase)) return;
        try { File.Delete(path + ".old"); }
        catch (Exception ex) { Trace.WriteLine(ex); }
    }

    public static void OpenReleasesPage()
    {
        try { Process.Start(new ProcessStartInfo(ReleasesPage) { UseShellExecute = true }); }
        catch { }
    }
}
