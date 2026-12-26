using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;

// One short audition at a time. Only a deliberate change or Play can start
// one. Moving to another item, closing the editor or changing the sound stops it.
internal sealed class LootAlertPlayer
{
    private readonly string root, cache;
    private readonly Action<string> failed;
    private CancellationTokenSource pending;
    private MediaPlayer playing;

    internal LootAlertPlayer(string root, string cache, Action<string> failed)
    {
        this.root = root;
        this.cache = cache;
        this.failed = failed;
    }

    internal void Stop()
    {
        var previous = pending;
        pending = null;
        if (previous != null) previous.Cancel();
        var player = playing;
        playing = null;
        if (player != null) player.Close();
    }

    internal async void Preview(LootRule rule)
    {
        Stop();
        if (rule == null || rule.Volume <= 0 || rule.Sound == 0 && String.IsNullOrEmpty(rule.CustomSound)) return;
        using (var source = new CancellationTokenSource())
        {
            pending = source;
            var token = source.Token;
            try
            {
                // Avoid opening every intervening sound while scrolling through the list.
                await Task.Delay(90, token);
                string path = await LootAlertFiles.ResolveAsync(root, rule, cache, token);
                token.ThrowIfCancellationRequested();
                var player = new MediaPlayer();
                playing = player;
                player.MediaFailed += delegate
                {
                    if (player != playing) return;
                    Stop();
                    failed("Windows could not play this alert. Check the file and your audio output.");
                };
                player.MediaEnded += delegate { if (player == playing) Stop(); };
                player.Open(new Uri(path, UriKind.Absolute));
                // Set only this player's volume. Leave Windows and game audio alone.
                player.Volume = Math.Min(1.0, rule.Volume / 300.0);
                player.Play();
                await Task.Delay(6000, token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
                    failed(ex is IOException ? ex.Message : "Unable to preview the alert on this device.");
            }
            finally
            {
                if (pending == source) Stop();
            }
        }
    }
}

internal sealed partial class LootEditor
{
    internal void EnableAlertPreviews()
    {
        var player = new LootAlertPlayer(store.Root, Path.Combine(AppInfo.DataDirectory, "AlertPreviews"),
            message => { if (!IsDisposed && Visible) Report("Preview unavailable. " + message, true); });
        inspector.PreviewRequested += player.Preview;
        VisibleChanged += delegate { if (!Visible) player.Stop(); };
        Disposed += delegate { player.Stop(); };
    }
}
