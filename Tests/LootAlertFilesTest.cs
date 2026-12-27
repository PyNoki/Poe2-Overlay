using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

// Only synthetic headers and local fixtures. No audio device or external HTTP.
internal static class LootAlertFilesTest
{
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Loot alerts: " + detail);
    }

    private sealed class Fake : HttpMessageHandler
    {
        internal int Requests;
        internal Func<Task<HttpResponseMessage>> Reply;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests++;
            Check(request.Method == HttpMethod.Get && request.Content == null &&
                request.RequestUri.AbsoluteUri == "https://www.filterblade.xyz/assets/sounds/AlertSound6.mp3",
                "unexpected request");
            return Reply();
        }
    }

    private static HttpResponseMessage Response(byte[] bytes, string type = "audio/mpeg", long? size = null)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(type);
        if (size.HasValue) content.Headers.ContentLength = size;
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private static void Reject(Task<string> operation, bool cancelled = false)
    {
        try { operation.GetAwaiter().GetResult(); }
        catch (IOException) { Check(!cancelled, "missed cancellation"); return; }
        catch (OperationCanceledException) { Check(cancelled, "unexpected cancellation"); return; }
        throw new InvalidOperationException("Accepted an invalid alert.");
    }

    private static void RejectImport(string root, string source)
    {
        int before = Directory.GetFiles(root).Length;
        try { LootAlertFiles.Import(root, source); }
        catch (IOException)
        {
            Check(Directory.GetFiles(root).Length == before, "failed import created a file");
            return;
        }
        throw new InvalidOperationException("Accepted an invalid recording.");
    }

    private static void Import(string root, Func<LootRule, Task<string>> get)
    {
        string downloads = Directory.CreateDirectory(Path.Combine(root, "downloads")).FullName;
        try
        {
            string source = Path.Combine(downloads, "My sound.MP3");
            RejectImport(root, source);
            var mp3 = new byte[300000]; // Larger than the remote preview cache limit.
            mp3[0] = 73; mp3[1] = 68; mp3[2] = 51; mp3[3] = 4; mp3[9] = 103;
            mp3[113] = 0xff; mp3[114] = 0xfb; mp3[115] = 0x54;
            File.WriteAllBytes(source, mp3);
            string name = LootAlertFiles.Import(root, source);
            var first = Path.Combine(root, name);
            Check(name == Path.GetFileName(source) && LootAlertFiles.Import(root, source) == name &&
                LootAlertFiles.Import(root, first) == name, "repeated import or existing sound in filter folder");
            mp3[200] = 42;
            File.WriteAllBytes(source, mp3);
            string next = LootAlertFiles.Import(root, source);
            Check(next != name && LootRules.SoundName(next) && LootAlertFiles.Import(root, source) == next &&
                File.ReadAllBytes(first)[200] == 0 && File.ReadAllBytes(source).SequenceEqual(mp3), "name collision overwrote audio");
            File.Delete(source);
            string local = get(new LootRule { CustomSound = next }).GetAwaiter().GetResult();
            Check(local == Path.Combine(root, next) && File.ReadAllBytes(local).SequenceEqual(mp3), "import depended on original");

            string wave = Path.Combine(downloads, "Bell;#1.wav");
            byte[] pcm = {
                82,73,70,70,38,0,0,0,87,65,86,69,102,109,116,32,16,0,0,0,
                1,0,1,0,64,31,0,0,128,62,0,0,2,0,16,0,100,97,116,97,2,0,0,0,0,0 };
            File.WriteAllBytes(wave, pcm);
            string safe = LootAlertFiles.Import(root, wave);
            Check(LootRules.SoundName(safe) && File.ReadAllBytes(Path.Combine(root, safe)).SequenceEqual(pcm),
                "WAV filename escaped filter syntax");
            File.WriteAllBytes(source, pcm);
            RejectImport(root, source);
            File.WriteAllBytes(source, mp3.Take(120).ToArray());
            RejectImport(root, source);
            File.WriteAllBytes(wave, mp3);
            RejectImport(root, wave);
            pcm[40] = 50;
            File.WriteAllBytes(wave, pcm);
            RejectImport(root, wave);
            string wrong = Path.Combine(downloads, "alert.exe");
            File.WriteAllBytes(wrong, mp3);
            RejectImport(root, wrong);
            Check(Directory.GetFiles(root, "*.tmp").Length == 0, "import left a partial file");
        }
        finally
        {
            foreach (string file in Directory.GetFiles(downloads)) File.Delete(file);
            Directory.Delete(downloads);
        }
    }

    private static void Exercise(HttpClient client, Fake fake, string root, string cache)
    {
        var alert = new LootRule { Sound = 6 };
        Func<LootRule, Task<string>> get = rule => LootAlertFiles.ResolveAsync(client, root, rule, cache, CancellationToken.None);
        Import(root, get);
        foreach (string name in new[] { "Bell.WAV", "Local alert.mp3" })
        {
            string custom = Path.Combine(root, name);
            File.WriteAllText(custom, "placeholder");
            Check(get(new LootRule { CustomSound = name, Sound = 6 }).GetAwaiter().GetResult() == custom, "local custom file");
        }
        foreach (string name in new[] { "missing.mp3", @"..\Bell.wav", "sound.wav;other.mp3", "file.ogg", "http://x/a.mp3" })
            Reject(get(new LootRule { CustomSound = name, Sound = 6 }));
        foreach (int id in new[] { -1, 0, 17 }) Reject(get(new LootRule { Sound = id }));
        Reject(LootAlertFiles.ResolveAsync(client, root, alert, cache, new CancellationToken(true)), true);
        Check(fake.Requests == 0 && !Directory.Exists(cache), "network or cache used before a valid remote request");

        var data = new byte[2048];
        data[0] = 73; data[1] = 68; data[2] = 51; data[3] = 3; data[8] = 1;
        data[138] = 0xff; data[139] = 0xfb; data[140] = 0xb2;
        var pending = new TaskCompletionSource<HttpResponseMessage>();
        fake.Reply = () => pending.Task;
        var first = get(alert);
        var second = get(alert);
        Check(fake.Requests == 1 && !second.IsCompleted, "duplicate in-flight request");
        pending.SetResult(Response(data));
        string path = first.GetAwaiter().GetResult();
        Check(Path.GetDirectoryName(path) == cache && File.ReadAllBytes(path).Length == data.Length &&
            second.GetAwaiter().GetResult() == path && get(alert).GetAwaiter().GetResult() == path &&
            fake.Requests == 1, "persistent cache or repeated preview");

        File.WriteAllText(path, "broken cache");
        fake.Reply = () => Task.FromResult(Response(data));
        Check(get(alert).GetAwaiter().GetResult() == path && fake.Requests == 2 &&
            File.ReadAllBytes(path).Length == data.Length, "replace broken cache");
        File.Delete(path);
        var shortTag = (byte[])data.Clone();
        shortTag[138] = 0;
        foreach (var response in new[] { new HttpResponseMessage(HttpStatusCode.Redirect),
            Response(data, "text/html"), Response(new byte[300000]), Response(new byte[4]),
            Response(shortTag), Response(data, "audio/mpeg", 3000) })
        {
            fake.Reply = () => Task.FromResult(response);
            Reject(get(alert));
        }
        fake.Reply = delegate { throw new TaskCanceledException(); };
        Reject(get(alert));
        fake.Reply = delegate { throw new HttpRequestException(); };
        Reject(get(alert));
        using (var cancel = new CancellationTokenSource())
        {
            fake.Reply = delegate { cancel.Cancel(); return Task.FromResult(Response(data)); };
            Reject(LootAlertFiles.ResolveAsync(client, root, alert, cache, cancel.Token), true);
        }
        Check(Directory.GetFiles(cache).Length == 0, "invalid or partial cache file");
    }

    internal static void Run()
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "LootAlerts-" + Guid.NewGuid().ToString("N"))).FullName;
        string cache = Path.Combine(root, "audio");
        try
        {
            var fake = new Fake();
            using (var client = new HttpClient(fake)) Exercise(client, fake, root, cache);
        }
        finally
        {
            if (Directory.Exists(cache))
            {
                foreach (string file in Directory.GetFiles(cache)) File.Delete(file);
                Directory.Delete(cache);
            }
            foreach (string file in Directory.GetFiles(root)) File.Delete(file);
            Directory.Delete(root);
        }
        Console.WriteLine("PASS  MP3 and WAV import, collisions, local and cached previews, invalid responses and cancellation.");
    }
}
