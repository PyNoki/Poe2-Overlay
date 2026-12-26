using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Threading;
using System.Threading.Tasks;

// Only numbered game alerts use the network. An item, custom filename or
// filter can never supply the URL, and nothing is sent from the game folder.
internal static class LootAlertFiles
{
    private const string Source = "https://www.filterblade.xyz/assets/sounds/";
    private const int MaxBytes = 256 * 1024;
    private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
    private static readonly HttpClient Client = new HttpClient(new HttpClientHandler {
        AllowAutoRedirect = false, UseCookies = false, SslProtocols = SslProtocols.Tls12
    }) { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = MaxBytes };

    internal static Task<string> ResolveAsync(string root, LootRule rule, string cache, CancellationToken token)
    {
        return ResolveAsync(Client, root, rule, cache, token);
    }

    internal static async Task<string> ResolveAsync(HttpClient client, string root, LootRule rule,
        string cache, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!String.IsNullOrEmpty(rule.CustomSound))
        {
            if (!LootRules.SoundName(rule.CustomSound)) throw new IOException("Choose a local MP3 or WAV file.");
            var file = new FileInfo(Path.Combine(root, rule.CustomSound));
            if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Put the custom sound directly in the PoE2 filter folder.");
            return file.FullName;
        }
        int id = rule.Sound;
        if (id < 1 || id > 16) throw new IOException("Choose an alert to preview.");
        string name = "AlertSound" + id.ToString(CultureInfo.InvariantCulture) + ".mp3";
        string path = Path.GetFullPath(Path.Combine(cache, name));

        // A second click for the same alert waits for the first complete file.
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var folder = Directory.CreateDirectory(cache);
            if ((folder.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Cannot use a linked alert cache.");
            if (ValidCache(path)) return path;
            byte[] bytes = await FetchAsync(client, name, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool created = false;
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    file.Write(bytes, 0, bytes.Length);
                }
                token.ThrowIfCancellationRequested();
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                created = false;
            }
            finally { if (created) File.Delete(temp); }
            return path;
        }
        finally { Gate.Release(); }
    }

    private static bool ValidCache(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists) return false;
        if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Cannot use a linked sound file.");
        return file.Length <= MaxBytes && IsMp3(File.ReadAllBytes(path));
    }

    // A tag alone is insufficient. Skip the optional ID3v2 tag and check the
    // first MPEG Layer III frame, including version, bitrate and sample rate.
    private static bool IsMp3(byte[] data)
    {
        if (data.Length < 1024 || data.Length > MaxBytes) return false;
        int start = 0;
        if (data[0] == 'I' && data[1] == 'D' && data[2] == '3')
        {
            if (data[3] < 2 || data[3] > 4) return false;
            for (int i = 6; i <= 9; i++)
            {
                if (data[i] >= 128) return false;
                start = start * 128 + data[i];
            }
            start += 10;
        }
        return start + 4 <= data.Length && data[start] == 0xff &&
            (data[start + 1] & 0xe6) == 0xe2 && (data[start + 1] & 0x18) != 8 &&
            data[start + 2] >> 4 > 0 && data[start + 2] >> 4 < 15 && (data[start + 2] & 12) != 12;
    }

    private static async Task<byte[]> FetchAsync(HttpClient client, string name, CancellationToken token)
    {
        try
        {
            // ResponseContentRead lets HttpClient enforce its buffer limit and
            // timeout on the whole body, including responses without a length.
            using (var response = await client.GetAsync(Source + name, token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                if (response.StatusCode != HttpStatusCode.OK || response.Content == null)
                    throw new IOException("The FilterBlade preview is unavailable.");
                var type = response.Content.Headers.ContentType;
                long? length = response.Content.Headers.ContentLength;
                if (type == null || !String.Equals(type.MediaType, "audio/mpeg", StringComparison.OrdinalIgnoreCase)
                    || length > MaxBytes) throw new IOException("Unexpected alert preview response.");
                byte[] data = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                if ((length.HasValue && length.Value != data.Length) || !IsMp3(data))
                    throw new IOException("Invalid or incomplete alert preview.");
                return data;
            }
        }
        catch (OperationCanceledException ex)
        {
            token.ThrowIfCancellationRequested();
            throw new IOException("FilterBlade preview timed out.", ex);
        }
        catch (HttpRequestException ex)
        {
            token.ThrowIfCancellationRequested();
            throw new IOException("Could not reach FilterBlade for this preview.", ex);
        }
    }
}
