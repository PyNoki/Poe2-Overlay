using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class InfusionOverlay : GameOverlay
{
    private bool reading;
    private int revision;
    private Rectangle lastClient;
    private InfusionStacks lastStacks;
    private InfusionSettings lastSettings;
    private readonly SandCountdown sand = new SandCountdown();
    private readonly Stopwatch clock = Stopwatch.StartNew();

    public InfusionOverlay() : base("PoE2 buff rings") { }

    public void ClearRings()
    {
        revision++;
        sand.Clear();
        if (Visible)
            Hide();
    }

    // Called by Poe2 Overlay's foreground timer. Never queue more than one capture.
    public async void Track(IntPtr game, Rectangle client, InfusionSettings settings)
    {
        if (reading)
            return;

        if (settings.OpacityAlpha == 0 || client.Height < 480 || client.Width < 640)
        {
            ClearRings();
            return;
        }

        int request = revision;
        reading = true;
        try
        {
            var strip = new Rectangle(client.Location, InfusionReader.StripSize(client.Size, settings.TrackSand));
            var screen = Screen.FromHandle(game).Bounds;
            if (strip.Y < screen.Y || strip.Bottom > screen.Bottom)
            {
                ClearRings();
                return;
            }
            strip = Rectangle.Intersect(screen, strip);
            InfusionStacks stacks = await Task.Run(delegate
            {
                Rectangle current;
                if (GameWindows.Foreground != game || !GameWindows.TryGetClientBounds(game, out current) || current != client)
                    return InfusionStacks.Empty;
                InfusionStacks buffs;
                using (Bitmap image = VendorScreenCapture.Capture(strip))
                    buffs = InfusionReader.Read(image, client.Height, settings.TrackFrenzy, settings.TrackSand);
                int rage = -1, glory = -1;
                if (settings.TrackRage)
                {
                    using (var bar = CaptureRegion(game, client, screen, RageReader.Area(client.Size)))
                        if (bar != null) rage = RageReader.Read(bar, client.Size, settings.RageMax);
                }
                if (settings.TrackGlory && !String.IsNullOrEmpty(settings.GloryReference))
                {
                    using (var icon = CaptureRegion(game, client, screen, GloryReader.Area(client.Size, settings.GlorySlot)))
                        if (icon != null) glory = GloryReader.Read(icon, settings.GloryReference);
                }
                return new InfusionStacks(buffs.Ice, buffs.Lightning, buffs.Fire, buffs.Frenzy, rage, glory, buffs.SandSample);
            });

            if (IsDisposed || request != revision)
                return;
            Rectangle now;
            if (GameWindows.Foreground != game || !GameWindows.TryGetGameArea(game, out now) || now != client)
            {
                ClearRings();
                return;
            }
            if (!settings.TrackSand || client != lastClient || lastSettings != settings) sand.Clear();
            int seconds = sand.Observe(stacks.SandSample, clock.ElapsedMilliseconds);
            if (Visible && lastClient == client && lastSettings == settings && lastStacks.SandSeconds > 1 &&
                seconds == 0 && settings.TrackSand && stacks.SandSample != SandTimer.Expired)
                DebugLog.Write("Sand", stacks.SandSample == 0
                    ? "Icon no longer detected. Countdown cleared."
                    : "Timer unreadable for too long. Countdown cleared.");
            if (seconds != stacks.SandSeconds)
                stacks = new InfusionStacks(stacks.Ice, stacks.Lightning, stacks.Fire, stacks.Frenzy,
                    stacks.Rage, stacks.Glory, seconds);
            Present(client, settings, stacks);
        }
        catch (InvalidOperationException) { ClearRings(); }
        catch (ArgumentException) { ClearRings(); }
        catch (ExternalException) { ClearRings(); }
        finally { reading = false; }
    }

    internal static Bitmap CaptureRegion(IntPtr game, Rectangle client, Rectangle screen, Rectangle area)
    {
        area.Offset(client.Location);
        if (area.Width <= 0 || area.Height <= 0 || !client.Contains(area) || !screen.Contains(area) ||
            GameWindows.Foreground != game) return null;
        return VendorScreenCapture.Capture(area);
    }

    internal void Present(Rectangle client, InfusionSettings settings, InfusionStacks stacks)
    {
        if (settings.OpacityAlpha == 0 || !stacks.HasActiveBuff(settings))
        {
            ClearRings();
            return;
        }
        if (Visible && lastClient == client && lastStacks == stacks && lastSettings == settings)
            return;

        Rectangle rect = InfusionRings.Bounds(client.Size, settings);
        // PoE2 centres the camera at the character's feet.
        rect.Offset(client.X + client.Width / 2, client.Y + client.Height * 7 / 16);
        using (Bitmap rings = InfusionRings.Render(client.Size, settings, stacks))
            PaintLayer(rings, rect.Location, settings.OpacityAlpha);
        if (!Visible)
            Show();
        lastClient = client;
        lastStacks = stacks;
        lastSettings = settings;
    }
}
