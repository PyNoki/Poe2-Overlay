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
    private readonly SandCountdown rainOfBlades = new SandCountdown();
    private readonly Stopwatch clock = Stopwatch.StartNew();

    public InfusionOverlay() : base("PoE2 buff rings") { }

    public void ClearRings()
    {
        revision++;
        sand.Clear();
        rainOfBlades.Clear();
        if (Visible)
            Hide();
    }

    // Called by Poe2 Overlay's foreground timer. Never queue more than one capture.
    public async void Track(IntPtr game, Rectangle client, InfusionSettings settings)
    {
        if (reading)
            return;

        if (!settings.CanTrack || client.Height < 480 || client.Width < 640)
        {
            ClearRings();
            return;
        }

        int request = revision;
        reading = true;
        try
        {
            var screen = Screen.FromHandle(game).Bounds;
            InfusionStacks stacks = await Task.Run(delegate
            {
                Rectangle current;
                if (GameWindows.Foreground != game || !GameWindows.TryGetClientBounds(game, out current) || current != client)
                    return InfusionStacks.Empty;
                return ReadTrackers(client.Size, settings, area => CaptureRegion(game, client, screen, area));
            });

            if (IsDisposed || request != revision)
                return;
            Rectangle now;
            if (GameWindows.Foreground != game || !GameWindows.TryGetGameArea(game, out now) || now != client)
            {
                ClearRings();
                return;
            }
            bool reset = client != lastClient || lastSettings != settings;
            if (!settings.TrackSand || reset) sand.Clear();
            if (!settings.TrackRainOfBlades || reset) rainOfBlades.Clear();
            long time = clock.ElapsedMilliseconds;
            int seconds = sand.Observe(stacks.SandSample, time);
            int bladeSeconds = rainOfBlades.ObserveVisible(stacks.RainOfBladesSample, time);
            if (Visible && lastClient == client && lastSettings == settings && lastStacks.SandSeconds > 1 &&
                seconds == 0 && settings.TrackSand && stacks.SandSample == 0)
                DebugLog.Write("Sand", "Icon missing for over 1.6 seconds. Countdown cleared.");
            if (seconds != stacks.SandSeconds || bladeSeconds != stacks.RainOfBladesSample)
                stacks = new InfusionStacks(stacks.Ice, stacks.Lightning, stacks.Fire, stacks.Frenzy,
                    stacks.Rage, stacks.Glory, seconds, stacks.Shroud, stacks.Tear, stacks.Eclipse, bladeSeconds);
            Present(client, settings, stacks);
        }
        catch (InvalidOperationException) { ClearRings(); }
        catch (ArgumentException) { ClearRings(); }
        catch (ExternalException) { ClearRings(); }
        finally { reading = false; }
    }

    internal static InfusionStacks ReadTrackers(Size client, InfusionSettings settings, Func<Rectangle, Bitmap> capture)
    {
        if (!settings.CanTrack) return InfusionStacks.Empty;
        InfusionStacks buffs = InfusionStacks.Empty;
        if (settings.ReadBuffRow)
        {
            var strip = new Rectangle(Point.Empty, InfusionReader.StripSize(client, settings.TrackSand || settings.TrackRainOfBlades));
            using (var image = capture(strip))
                if (image != null) buffs = InfusionReader.Read(image, client.Height, settings);
        }
        int rage = -1, glory = -1, shroud = -1, tear = -1, eclipse = -1;
        if (settings.TrackRage)
        {
            using (var bar = capture(RageReader.Area(client)))
                if (bar != null) rage = RageReader.Read(bar, client, settings.RageMax);
        }
        // One capture per selected slot, including when multiple readers share it.
        for (int slot = 0; slot <= SkillBar.UpperRight; slot++)
        {
            bool readGlory = settings.GlorySlot == slot && settings.ReadGlory;
            bool readShroud = settings.TrackShroud && settings.ShroudSlot == slot;
            bool readTear = settings.TrackTear && settings.TearSlot == slot;
            bool readEclipse = settings.TrackEclipse && settings.EclipseSlot == slot;
            if (!readGlory && !readShroud && !readTear && !readEclipse) continue;
            Rectangle square = SkillBar.Area(client, slot);
            Rectangle area = readTear ? TearReader.Area(square) : square;
            using (var icon = capture(area))
            {
                if (icon == null) continue;
                if (readTear) tear = TearReader.Read(icon);
                if (!readGlory && !readShroud && !readEclipse) continue;
                // Keep the calibrated square exact even when Tear needs the top-left margin.
                square.Offset(-area.X, -area.Y);
                if (icon.Width < square.Right || icon.Height < square.Bottom) continue;
                using (var crop = readTear ? icon.Clone(square, icon.PixelFormat) : null)
                {
                    if (readGlory) glory = GloryReader.Read(crop ?? icon, settings.GloryReference);
                    if (readShroud) shroud = ShroudReader.Read(crop ?? icon);
                    if (readEclipse) eclipse = EclipseReader.Read(crop ?? icon);
                }
            }
        }
        return new InfusionStacks(buffs.Ice, buffs.Lightning, buffs.Fire, buffs.Frenzy, rage, glory,
            buffs.SandSample, shroud, tear, eclipse, buffs.RainOfBladesSample);
    }

    internal static Bitmap CaptureRegion(IntPtr game, Rectangle client, Rectangle screen, Rectangle area)
    {
        area.Offset(client.Location);
        // Buff icons can be read across a partially visible row. Resource
        // gauges require their entire original rectangle for calibration.
        if (area.Top == client.Top && area.Width == client.Width && area.Top >= screen.Top && area.Bottom <= screen.Bottom)
            area = Rectangle.Intersect(screen, area);
        if (area.Width <= 0 || area.Height <= 0 || !client.Contains(area) || !screen.Contains(area) ||
            GameWindows.Foreground != game) return null;
        return VendorScreenCapture.Capture(area);
    }

    internal void Present(Rectangle client, InfusionSettings settings, InfusionStacks stacks)
    {
        if (!settings.CanTrack || !stacks.HasActiveBuff(settings))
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
