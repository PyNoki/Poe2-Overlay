using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal static class ReleaseChecker
{
    internal const string ReleasesUrl = AppInfo.Repository + "/releases/latest";
    private const string Api = "https://api.github.com/repos/PyNoki/Poe2-Overlay/releases/latest";
    internal const string Installer = "Poe2Overlay-Setup.exe";
    private static readonly Version AssemblyVersion = typeof(ReleaseChecker).Assembly.GetName().Version;
    internal static readonly Version CurrentVersion =
        new Version(AssemblyVersion.Major, AssemblyVersion.Minor, AssemblyVersion.Build);

    internal static readonly HttpClient Client = new HttpClient(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        SslProtocols = SslProtocols.Tls12
    })
    {
        Timeout = TimeSpan.FromSeconds(12),
        MaxResponseContentBufferSize = 1024 * 1024
    };

    internal static Task<Version> CheckAsync(CancellationToken token)
    {
        return CheckAsync(Client, CurrentVersion, token);
    }

    internal static async Task<Version> CheckAsync(HttpClient client, Version installed, CancellationToken token)
    {
        var update = await LatestAsync(client, installed, token).ConfigureAwait(false);
        return update == null ? null : update.Version;
    }

    internal static async Task<Update> LatestAsync(HttpClient client, Version installed, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, Api))
            {
                request.Headers.UserAgent.ParseAdd("Poe2Overlay/" + installed);
                request.Headers.Accept.ParseAdd("application/vnd.github+json");
                using (var response = await client.SendAsync(request, token).ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    if (response.StatusCode == HttpStatusCode.NotFound)
                        return null; // The repository has no stable releases yet.
                    if (response.StatusCode != HttpStatusCode.OK || response.Content == null)
                        throw new IOException("Unexpected GitHub response (HTTP " + (int)response.StatusCode + ").");
                    string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    return NewerRelease(json, installed);
                }
            }
        }
        catch (OperationCanceledException ex)
        {
            if (token.IsCancellationRequested) throw;
            throw new IOException("GitHub update check timed out.", ex);
        }
        catch (HttpRequestException ex)
        {
            token.ThrowIfCancellationRequested();
            throw new IOException("Could not check GitHub for updates.", ex);
        }
    }

    private static Update NewerRelease(string json, Version installed)
    {
        Release release;
        try { release = new JavaScriptSerializer().Deserialize<Release>(json); }
        catch (ArgumentException ex) { throw new IOException("Invalid GitHub release data.", ex); }
        catch (FormatException ex) { throw new IOException("Invalid GitHub release data.", ex); }
        catch (OverflowException ex) { throw new IOException("Invalid GitHub release data.", ex); }
        catch (InvalidOperationException ex) { throw new IOException("Invalid GitHub release data.", ex); }
        if (release == null || string.IsNullOrEmpty(release.tag_name) ||
            !release.draft.HasValue || !release.prerelease.HasValue || release.assets == null)
            throw new IOException("Incomplete GitHub release data.");

        // Accept canonical stable vX.Y.Z tags only. Never follow URLs from the response.
        Version version;
        if (release.draft.Value || release.prerelease.Value ||
            !Version.TryParse(release.tag_name.Substring(1), out version) ||
            version.Build < 0 || version.Revision >= 0 || release.tag_name != "v" + version ||
            version <= installed)
            return null;

        var setup = release.assets.FirstOrDefault(asset => asset != null && asset.name == Installer &&
            asset.state == "uploaded");
        if (setup == null) return null;
        return new Update { Version = version, Size = setup.size, Digest = setup.digest };
    }

    internal sealed class Update
    {
        public Version Version;
        public long Size;
        public string Digest;
        public string Url { get { return AppInfo.Repository + "/releases/download/v" + Version + "/" + Installer; } }
    }

    private sealed class Release
    {
        public string tag_name { get; set; }
        public bool? draft { get; set; }
        public bool? prerelease { get; set; }
        public Asset[] assets { get; set; }
    }

    private sealed class Asset
    {
        public string name { get; set; }
        public string state { get; set; }
        public long size { get; set; }
        public string digest { get; set; }
    }
}
