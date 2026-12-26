using System;
using System.Drawing;

internal static class TradeHudTest
{
    private static void Check(bool result, string message)
    {
        if (!result) throw new InvalidOperationException("Trade HUD: " + message);
    }

    internal static void Run()
    {
        Check(!TradeHud.Fits(Rectangle.Empty) && TradeHud.Fits(new Rectangle(0, 0, 1280, 720)), "minimum game area");
        Check(TradeHud.StateLabel("pause", 1) == "Paused 0.1s", "subsecond countdown");
        Check(TradeHud.StateLabel("pause", 600) == "Paused 1:00", "minute countdown");
        Check(TradeHud.StateLabel("pause", 36000) == "Paused 60:00", "hour countdown");
        foreach (float scale in new[] { .9f, 1f, 4f / 3f, 2f, 2.5f })
        {
            var arm = new Point((int)(275 * scale), (int)(29 * scale));
            var live = new Point((int)(359 * scale), (int)(29 * scale));
            var gap = new Point((int)(314 * scale), (int)(29 * scale));
            var eye = new Point((int)(425 * scale), (int)(29 * scale));
            var eyeGap = new Point((int)(404 * scale), (int)(29 * scale));
            Check(TradeHud.HitTest(arm, scale, "search", true) == TradeHud.Hit.Arm, "Arm hit area");
            Check(TradeHud.HitTest(live, scale, "wait", false) == TradeHud.Hit.Live, "start while waiting");
            Check(TradeHud.HitTest(gap, scale, "search", true) == TradeHud.Hit.None, "space between buttons");
            Check(TradeHud.HitTest(arm, scale, "pending", false) == TradeHud.Hit.None &&
                TradeHud.HitTest(live, scale, "pending", true) == TradeHud.Hit.None, "duplicate actions pending a reply");
            Check(TradeHud.HitTest(live, scale, "limited", false) == TradeHud.Hit.None &&
                TradeHud.HitTest(live, scale, "limited", true) == TradeHud.Hit.Live, "allow stopping while limited");
            foreach (var state in new[] { "search", "wait", "pause", "limited", "off", "error", "pending" })
            using (var image = TradeHud.Render(scale, state != "wait", state != "off", state, 39,
                state == "limited" ? "Chat Seller key" : "Ctrl+Space"))
            {
                Check(TradeHud.HitTest(eye, scale, state, false) == TradeHud.Hit.HideBar &&
                    TradeHud.HitTest(eyeGap, scale, state, true) == TradeHud.Hit.None,
                    "eye stays separate from Live and works even while waiting for a reply");
                Check(image.GetPixel(eye.X, eye.Y).A == 255, "eye is painted");
                Check(image.GetPixel(0, 0).A == 0, "transparent edge");
                Check(image.GetPixel(arm.X, arm.Y).A == 255 && image.GetPixel(live.X, live.Y).A == 255,
                    "opaque action targets");
            }
        }
        using (var logo = SystemIcons.Application.ToBitmap())
        {
            foreach (var client in new[] { new Rectangle(0, 0, 360, 220), new Rectangle(-1280, 36, 1280, 720),
                new Rectangle(120, 60, 1920, 1080), new Rectangle(0, 0, 3240, 1360),
                new Rectangle(-3440, -270, 3440, 1440), new Rectangle(0, 0, 3840, 2160) })
                Wheel(logo, client);
        }
    }

    private static void Wheel(Bitmap logo, Rectangle client)
    {
        float scale = OverlayWheel.ScaleFor(client);
        Point origin = OverlayWheel.Origin(client, scale);
        var hub = new Point((int)Math.Round(82 * scale), (int)Math.Round(96 * scale));
        var trade = new Point(hub.X, (int)Math.Round(48 * scale));
        var gap = new Point(hub.X, (int)Math.Round(74 * scale));
        var outside = new Point((int)(22 * scale), (int)(87 * scale));
        if (client.Height == 1360)
            Check(Math.Abs(origin.X + hub.X - 358) <= 1 && Math.Abs(origin.Y + hub.Y - (1360 - 222)) <= 1,
                "hub centered above the two flask slots");
        using (var closed = OverlayWheel.Render(logo, scale, false, false))
        using (var hide = OverlayWheel.Render(logo, scale, true, false))
        using (var show = OverlayWheel.Render(logo, scale, true, true, OverlayWheel.Hit.Trade))
        {
            Check(closed.Size == show.Size && client.Contains(new Rectangle(origin, show.Size)) &&
                origin.Y + show.Height < client.Bottom - 186 * client.Height / 1360.0,
                "the whole wheel stays in the game and clear of the flask frame");
            Check(closed.GetPixel(trade.X, trade.Y).A == 0 &&
                OverlayWheel.HitTest(trade, scale, false) == OverlayWheel.Hit.None, "closed wheel leaves game clickable");
            Check(hide.GetPixel(trade.X, trade.Y).A == 255 && show.GetPixel(trade.X, trade.Y).A == 255 &&
                OverlayWheel.HitTest(trade, scale, true) == OverlayWheel.Hit.Trade, "selectable Trade sector");
            Check(OverlayWheel.HitTest(hub, scale, false) == OverlayWheel.Hit.Hub &&
                OverlayWheel.HitTest(hub, scale, true) == OverlayWheel.Hit.Hub &&
                closed.GetPixel(hub.X, hub.Y).A == 255, "stable open and cancel target");
            foreach (Point p in new[] { Point.Empty, gap, outside })
                Check(show.GetPixel(p.X, p.Y).A == 0 && OverlayWheel.HitTest(p, scale, true) == OverlayWheel.Hit.None,
                    "transparent parts of the wheel cannot toggle trade");
        }
    }
}
