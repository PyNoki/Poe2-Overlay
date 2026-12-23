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

    private sealed class FakeGitHub : HttpMessageHandler
    {
        public string Json = Valid;
        public HttpStatusCode Status = HttpStatusCode.OK;
        public bool Timeout;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Check(request.Method == HttpMethod.Get &&
                request.RequestUri.AbsoluteUri == "https://api.github.com/repos/PyNoki/Poe2-Overlay/releases/latest" &&
                request.Headers.UserAgent.ToString() == "Poe2Overlay/" + Installed &&
                request.Content == null, "Unexpected request");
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
            Console.WriteLine("PASS");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
