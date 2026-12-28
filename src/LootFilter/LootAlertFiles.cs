using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

// Only numbered game alerts use the network. An item, custom filename or
// filter can never supply the URL, and nothing is sent from the game folder.
internal static class LootAlertFiles
{
    private const string Source = "https://www.filterblade.xyz/assets/sounds/";
    private const int MaxBytes = 256 * 1024;
    internal const int MaxImportBytes = 16 * 1024 * 1024;
    private static readonly Regex DeviceName = new Regex(
        @"\A(?:CON|AUX|NUL|PRN|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³]) *\.",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
    private static readonly HttpClient Client = new HttpClient(new HttpClientHandler {
        AllowAutoRedirect = false, UseCookies = false, SslProtocols = SslProtocols.Tls12
    }) { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = MaxBytes };

    internal static bool ValidName(string name)
    {
        return LootRules.SoundName(name) && !DeviceName.IsMatch(name);
    }

    private static void CheckFolder(string root)
    {
        var folder = new DirectoryInfo(root);
        if (!folder.Exists) throw new IOException("Open PoE2 once to create the filter folder.");
        if ((folder.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Cannot import sounds into a linked filter folder.");
    }

    internal static byte[] ReadRecording(FileInfo input)
    {
        if (!input.Exists || (input.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Select an available local MP3 or WAV file.");
        using (var reader = new BinaryReader(input.OpenRead()))
        {
            long length = reader.BaseStream.Length;
            if (length > MaxImportBytes) throw new IOException("Choose a shorter alert (16 MB or smaller).");
            var data = reader.ReadBytes((int)length);
            if (data.Length != length) throw new IOException("Could not read the entire sound file.");
            return data;
        }
    }

    internal static void ValidateRecording(string name, byte[] data)
    {
        if (data.Length > MaxImportBytes) throw new IOException("Choose a shorter alert (16 MB or smaller).");
        string extension = Path.GetExtension(name);
        bool valid = extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase) ? IsMp3(data) :
            extension.Equals(".wav", StringComparison.OrdinalIgnoreCase) && IsWave(data);
        if (!valid)
            throw new IOException("This file does not look like a complete MP3 or WAV recording.");
    }

    // Rules keep a leaf name, so moving the original recording won't
    // break the filter or its preview.
    internal static string Import(string root, string source)
    {
        var input = new FileInfo(source);
        string name = input.Name.Replace(';', '_').Replace('#', '_').Trim();
        if (!ValidName(name)) throw new IOException("Select an MP3 or WAV file with a valid filename.");
        return Install(root, name, ReadRecording(input), null);
    }

    internal static string Install(string root, string name, byte[] data, List<string> created)
    {
        CheckFolder(root);
        if (!ValidName(name)) throw new IOException("Select an MP3 or WAV file with a valid filename.");
        ValidateRecording(name, data);
        string folder = Path.GetFullPath(root);
        string extension = Path.GetExtension(name);

        // Reuse repeat imports. Never replace another preset's audio, even if
        // the source recording changed without changing its filename.
        string stem = Path.GetFileNameWithoutExtension(name);
        for (int n = 2; ; n++)
        {
            string path = Path.Combine(folder, name);
            var existing = new FileInfo(path);
            if (!existing.Exists && !Directory.Exists(path))
            {
                Publish(path, data, false);
                if (created != null) created.Add(path);
                return name;
            }
            if (existing.Exists && (existing.Attributes & FileAttributes.ReparsePoint) == 0 &&
                existing.Length == data.Length && File.ReadAllBytes(path).SequenceEqual(data)) return name;
            name = stem + " (" + n.ToString(CultureInfo.InvariantCulture) + ")" + extension;
            if (!LootRules.SoundName(name)) throw new IOException("Choose a shorter filename for this alert.");
        }
    }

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
            Publish(path, bytes, true, token);
            return path;
        }
        finally { Gate.Release(); }
    }

    internal static void Publish(string path, byte[] bytes, bool replace, CancellationToken token = default(CancellationToken))
    {
        string temp = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".tmp");
        bool created = false;
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                file.Write(bytes, 0, bytes.Length);
            }
            token.ThrowIfCancellationRequested();
            if (replace && File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
            created = false;
        }
        finally { if (created) File.Delete(temp); }
    }

    private static bool ValidCache(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists) return false;
        if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Cannot use a linked sound file.");
        return file.Length >= 1024 && file.Length <= MaxBytes && IsMp3(File.ReadAllBytes(path));
    }

    // A tag alone is insufficient. Skip the optional ID3v2 tag and check the
    // first MPEG Layer III frame, including version, bitrate and sample rate.
    private static bool IsMp3(byte[] data)
    {
        if (data.Length < 10) return false;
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
            if (data[3] == 4 && (data[5] & 0x10) != 0) start += 10; // Optional ID3v2.4 footer.
        }
        if (start + 4 > data.Length || data[start] != 0xff || (data[start + 1] & 0xe6) != 0xe2) return false;
        int version = (data[start + 1] >> 3) & 3, rate = (data[start + 2] >> 2) & 3, index = data[start + 2] >> 4;
        if (version == 1 || rate == 3 || index == 0 || index == 15) return false;
        int[] rates = { 44100, 48000, 32000 };
        int[] kbps = version == 3 ? new[] { 0,32,40,48,56,64,80,96,112,128,160,192,224,256,320 } :
            new[] { 0,8,16,24,32,40,48,56,64,80,96,112,128,144,160 };
        int frame = (version == 0 ? 288000 : 144000) * kbps[index] / rates[rate] + ((data[start + 2] >> 1) & 1);
        return start + frame <= data.Length;
    }

    private static bool IsWave(byte[] data)
    {
        if (data.Length < 44 || System.Text.Encoding.ASCII.GetString(data, 0, 4) != "RIFF" ||
            System.Text.Encoding.ASCII.GetString(data, 8, 4) != "WAVE") return false;
        int sizeField = BitConverter.ToInt32(data, 4);
        if (sizeField < 36 || sizeField > data.Length - 8) return false;
        bool format = false;
        for (int pos = 12; pos <= sizeField; )
        {
            string tag = System.Text.Encoding.ASCII.GetString(data, pos, 4);
            int size = BitConverter.ToInt32(data, pos + 4);
            if (size < 0 || size > sizeField - pos) return false;
            if (tag == "fmt ") format = size >= 16 && BitConverter.ToUInt16(data, pos + 10) > 0 &&
                BitConverter.ToUInt32(data, pos + 12) > 0;
            if (tag == "data") return format && size > 0;
            pos += 8 + size + size % 2;
        }
        return false;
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
                if ((length.HasValue && length.Value != data.Length) || data.Length < 1024 ||
                    data.Length > MaxBytes || !IsMp3(data))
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
