using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal static class UpdateDownloader
{
    private static readonly string Folder = Path.Combine(AppInfo.DataDirectory, "Updates");
    private const string Prefix = "Poe2Overlay-Setup-";
    private const long MaximumBytes = 64 * 1024 * 1024;

    internal static Task<UpdatePackage> DownloadAsync(Version target, IProgress<int> progress, CancellationToken token)
    {
        return DownloadAsync(ReleaseChecker.Client, ReleaseChecker.CurrentVersion, target, Folder, progress, token);
    }

    internal static async Task<UpdatePackage> DownloadAsync(HttpClient client, Version installed, Version target,
        string root, IProgress<int> progress, CancellationToken token)
    {
        // Recheck on click. Never silently substitute a different release for the one the user saw.
        var update = await ReleaseChecker.LatestAsync(client, installed, token).ConfigureAwait(false);
        if (update == null || update.Version != target || update.Size <= 0 || update.Size > MaximumBytes ||
            !Regex.IsMatch(update.Digest ?? "", @"\Asha256:[0-9a-fA-F]{64}\z"))
            throw new IOException("The selected release or its verification data is unavailable.");

        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, Prefix + Guid.NewGuid().ToString("N") + ".exe");
        bool created = false, complete = false;
        try
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeout.CancelAfter(TimeSpan.FromMinutes(2));
                using (var response = await GetInstallerAsync(client, new Uri(update.Url), timeout.Token).ConfigureAwait(false))
                {
                    timeout.Token.ThrowIfCancellationRequested();
                    if (response.StatusCode != HttpStatusCode.OK || response.Content == null ||
                        (response.Content.Headers.ContentLength.HasValue && response.Content.Headers.ContentLength != update.Size))
                        throw new IOException("Unexpected installer response.");
                    // On .NET Framework, cancellation alone may not interrupt an outstanding network read.
                    using (timeout.Token.Register(response.Dispose))
                    using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                    {
                        created = true;
                        var buffer = new byte[65536];
                        int count, last = -1;
                        while ((count = await input.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) > 0)
                        {
                            timeout.Token.ThrowIfCancellationRequested();
                            if (file.Length + count > update.Size) throw new IOException("Oversized installer.");
                            file.Write(buffer, 0, count);
                            int percent = (int)(file.Length * 99 / update.Size);
                            if (progress != null && percent > last) progress.Report(percent);
                            last = percent;
                        }
                        Verify(file, update);
                    }
                }
                timeout.Token.ThrowIfCancellationRequested();
            }
            if (progress != null) progress.Report(100);
            token.ThrowIfCancellationRequested();
            complete = true;
            return new UpdatePackage(path, update);
        }
        catch (OperationCanceledException ex)
        {
            token.ThrowIfCancellationRequested();
            throw new IOException("Installer download timed out.", ex);
        }
        catch (HttpRequestException ex)
        {
            token.ThrowIfCancellationRequested();
            throw new IOException("Could not download the installer.", ex);
        }
        catch (ObjectDisposedException ex)
        {
            token.ThrowIfCancellationRequested();
            throw new IOException("The connection closed during the download.", ex);
        }
        catch (IOException)
        {
            token.ThrowIfCancellationRequested();
            throw;
        }
        finally
        {
            if (created && !complete) TryDelete(path);
        }
    }

    private static async Task<HttpResponseMessage> GetInstallerAsync(HttpClient client, Uri url, CancellationToken token)
    {
        // Automatic redirects are disabled. Only GitHub's HTTPS asset service may receive the next request.
        var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.OK) return response;
        Uri location;
        using (response)
        {
            location = response.Headers.Location;
            if (response.StatusCode != HttpStatusCode.Found || location == null || !location.IsAbsoluteUri ||
                location.Scheme != Uri.UriSchemeHttps || location.Host != "release-assets.githubusercontent.com" ||
                !location.IsDefaultPort || location.UserInfo.Length != 0)
                throw new IOException("Unexpected GitHub download destination.");
        }
        return await client.GetAsync(location, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
    }

    internal static void Verify(FileStream file, ReleaseChecker.Update update)
    {
        if (file.Length != update.Size) throw new IOException("Installer length did not match.");
        file.Position = 0;
        using (var sha = SHA256.Create())
        {
            string digest = "sha256:" + BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
            if (!String.Equals(digest, update.Digest, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Installer checksum did not match.");
        }
    }

    internal static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static void CleanUp()
    {
        // In-use setup files may be locked until after the new overlay has started.
        try
        {
            if (!Directory.Exists(Folder) || (File.GetAttributes(Folder) & FileAttributes.ReparsePoint) != 0) return;
            foreach (var file in Directory.GetFiles(Folder, Prefix + "*.exe"))
                if (Regex.IsMatch(Path.GetFileName(file), @"\APoe2Overlay-Setup-[0-9a-f]{32}\.exe\z"))
                    TryDelete(file);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
