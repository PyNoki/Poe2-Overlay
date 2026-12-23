using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

// The handler serves every response locally, including redirects and errors.
internal static class ReleaseCheckerTest
{
    private static readonly Version Installed = new Version(1, 9, 3);
    private const string Valid = @"{""tag_name"":""v1.10.0"",""draft"":false,""prerelease"":false,
        ""assets"":[{""name"":""SHA256SUMS""},{""name"":""Poe2Overlay-Setup.exe"",""state"":""uploaded""}]}";
    private const string DownloadUrl = "https://github.com/PyNoki/Poe2-Overlay/releases/download/v1.10.0/Poe2Overlay-Setup.exe";
    private const string AssetUrl = "https://release-assets.githubusercontent.com/github-production-release-asset/1/setup?token=test";
    // SHA-256 test vector for the three ASCII bytes "abc".
    private const string Digest = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
    private static readonly string Downloadable = Valid.Replace("\"uploaded\"", "\"uploaded\",\"size\":3," +
        "\"digest\":\"sha256:" + Digest + "\",\"browser_download_url\":\"https://example.invalid/untrusted.exe\"");

    private sealed class FakeGitHub : HttpMessageHandler
    {
        public string Json = Valid;
        public HttpStatusCode Status = HttpStatusCode.OK;
        public bool Timeout;
        public string Redirect = AssetUrl;
        public int InstallerRequests, AssetRequests;
        public CancellationTokenSource CancelAtAsset;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Check(request.Method == HttpMethod.Get && request.Content == null, "Unexpected request");
            if (request.RequestUri.AbsoluteUri == DownloadUrl)
            {
                InstallerRequests++;
                var redirect = new HttpResponseMessage(HttpStatusCode.Redirect);
                redirect.Headers.Location = new Uri(Redirect);
                return Task.FromResult(redirect);
            }
            if (request.RequestUri.AbsoluteUri == AssetUrl)
            {
                AssetRequests++;
                if (CancelAtAsset != null) CancelAtAsset.Cancel();
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new ByteArrayContent(new byte[] { 97, 98, 99 }) });
            }
            Check(request.RequestUri.AbsoluteUri == "https://api.github.com/repos/PyNoki/Poe2-Overlay/releases/latest" &&
                request.Headers.UserAgent.ToString() == "Poe2Overlay/" + Installed, "Unexpected GitHub request");
            if (Timeout) throw new TaskCanceledException();
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Json) });
        }
    }

    private static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
    }

    private static Version Latest(HttpClient client)
    {
        return ReleaseChecker.CheckAsync(client, Installed, CancellationToken.None).GetAwaiter().GetResult();
    }

    private static void ExpectFailure(HttpClient client)
    {
        try { Latest(client); }
        catch (IOException) { return; }
        throw new InvalidOperationException("A failed check should not indicate that the app is up to date.");
    }

    private sealed class ProgressRecorder : IProgress<int>
    {
        public int Last = -1;
        public void Report(int value)
        {
            Check(value >= 0 && value <= 100 && value >= Last, "Invalid download progress");
            Last = value;
        }
    }

    private static string Download(HttpClient client, string root, IProgress<int> progress, CancellationToken token)
    {
        return UpdateDownloader.DownloadAsync(client, Installed, new Version(1, 10, 0), root, progress, token)
            .GetAwaiter().GetResult().FilePath;
    }

    private static void Reject(HttpClient client, string root, CancellationToken token)
    {
        try
        {
            Download(client, root, new ProgressRecorder(), token);
            throw new InvalidOperationException("An invalid or cancelled download was accepted.");
        }
        catch (OperationCanceledException) { Check(token.IsCancellationRequested, "Unexpected cancellation"); }
        catch (IOException) { Check(!token.IsCancellationRequested, "Cancellation reported as download failure"); }
        Check(Directory.GetFiles(root, "*", SearchOption.AllDirectories).Length == 0, "Partial installer left behind");
    }

    private static void Downloads()
    {
        string root = Path.Combine(Path.GetTempPath(), "OverlayUpdateTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var handler = new FakeGitHub();
            using (var client = new HttpClient(handler))
            {
                foreach (string json in new[] { Downloadable.Replace("v1.10.0", "v1.11.0"),
                    Downloadable.Replace("\"digest\"", "\"missing\""), Downloadable.Replace(Digest, "abc"),
                    Downloadable.Replace("\"size\":3", "\"size\":0"), Downloadable.Replace("\"size\":3", "\"size\":67108865") })
                {
                    handler.Json = json;
                    Reject(client, root, CancellationToken.None);
                }
                Check(handler.InstallerRequests == 0, "Downloaded despite missing verification data or changed version");
                handler.Json = Downloadable;
                foreach (string redirect in new[] { "http://release-assets.githubusercontent.com/setup",
                    "https://release-assets.githubusercontent.com.example.invalid/setup", "https://example.invalid/setup",
                    "https://release-assets.githubusercontent.com:8443/setup", "https://user@release-assets.githubusercontent.com/setup" })
                {
                    handler.Redirect = redirect;
                    Reject(client, root, CancellationToken.None);
                }
                handler.Redirect = AssetUrl;
                foreach (string json in new[] { Downloadable.Replace(Digest, new string('0', 64)),
                    Downloadable.Replace("\"size\":3", "\"size\":4"), Downloadable.Replace("\"size\":3", "\"size\":2") })
                {
                    handler.Json = json;
                    Reject(client, root, CancellationToken.None);
                }
                handler.Json = Downloadable;
                using (var cancel = new CancellationTokenSource())
                {
                    handler.CancelAtAsset = cancel;
                    Reject(client, root, cancel.Token);
                    Check(cancel.IsCancellationRequested, "Cancellation test never reached the asset");
                    handler.CancelAtAsset = null;
                }
                handler.InstallerRequests = handler.AssetRequests = 0;
                var progress = new ProgressRecorder();
                string path = Download(client, root, progress, CancellationToken.None);
                Check(handler.InstallerRequests == 1 && handler.AssetRequests == 1, "Unexpected download route");
                Check(progress.Last == 100, "Verified download did not finish reporting progress");
                Check(Path.GetFullPath(path).StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                    File.ReadAllText(path) == "abc" && Directory.GetFiles(root, "*", SearchOption.AllDirectories).Length == 1,
                    "Expected only the verified installer in the update directory");
            }
        }
        finally { Directory.Delete(root, true); }
    }

    private static int Main()
    {
        try
        {
            Check(ReleaseChecker.CurrentVersion.ToString() ==
                typeof(ReleaseChecker).Assembly.GetName().Version.ToString(3), "Assembly version");
            Check(ReleaseChecker.ReleasesUrl == "https://github.com/PyNoki/Poe2-Overlay/releases/latest",
                "Unexpected destination");
            var handler = new FakeGitHub();
            using (var client = new HttpClient(handler))
            {
                Check(Latest(client) == new Version(1, 10, 0), "Compare components numerically");
                handler.Json = Valid.Replace("v1.10.0", "v1.9.4");
                Check(Latest(client) == new Version(1, 9, 4), "Patch update");
                foreach (string tag in new[] { "v1.9.3", "v1.8.9", "v2.0", "v2.0.0.1", "v2.0.0-rc1",
                    "v2.0.0+test", "2.0.0", "v2.00.0", "v2147483648.0.0", "v" })
                {
                    handler.Json = Valid.Replace("v1.10.0", tag);
                    Check(Latest(client) == null, "Unexpected update for " + tag);
                }
                foreach (string json in new[] { Valid.Replace("draft\":false", "draft\":true"),
                    Valid.Replace("prerelease\":false", "prerelease\":true"),
                    Valid.Replace("Setup.exe", "Setup.zip"), Valid.Replace("uploaded", "starter") })
                {
                    handler.Json = json;
                    Check(Latest(client) == null, "Draft, prerelease or missing installer");
                }
                foreach (string json in new[] { "null", "{}", "<html>", "{broken",
                    Valid.Replace("false", "\"invalid\""), Valid.Replace("assets", "files") })
                {
                    handler.Json = json;
                    ExpectFailure(client);
                }
                handler.Status = HttpStatusCode.NotFound;
                Check(Latest(client) == null, "No GitHub release yet");
                handler.Json = Valid;
                handler.Status = HttpStatusCode.Forbidden;
                ExpectFailure(client);
                handler.Status = HttpStatusCode.Redirect;
                ExpectFailure(client);
                handler.Timeout = true;
                ExpectFailure(client);
            }

            var canceled = ReleaseChecker.CheckAsync(new CancellationToken(true));
            Check(canceled.IsCanceled, "Caller cancellation");
            Downloads();
            Console.WriteLine("PASS  GitHub version checks, redirects, installer verification, progress and cancellation.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
