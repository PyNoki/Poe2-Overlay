using System;
using System.Drawing;
using WheelState = OverlayWheel.WheelState;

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
        Check(OverlayWheel.OptionsFor(null, true) == WheelState.LootOnly &&
            OverlayWheel.OptionsFor(null, false) == WheelState.LootOnly, "loot actions available without a trade tab");
        Check(OverlayWheel.OptionsFor("linked", false) == WheelState.HideTrade &&
            OverlayWheel.OptionsFor("linked", true) == WheelState.ShowTrade, "trade action follows bar visibility");
        using (var logo = SystemIcons.Application.ToBitmap())
        {
            foreach (var client in new[] { new Rectangle(0, 0, 360, 220), new Rectangle(0, 0, 640, 480),
                new Rectangle(-1280, 36, 1280, 720),
                new Rectangle(120, 60, 1920, 1080), new Rectangle(0, 0, 3240, 1360),
                new Rectangle(-3440, -270, 3440, 1440), new Rectangle(0, 0, 3840, 2160),
                new Rectangle(120, -4320, 7680, 4320) })
                Wheel(logo, client);
        }
    }

    private static void Wheel(Bitmap logo, Rectangle client)
    {
        float scale = OverlayWheel.ScaleFor(client);
        Point open = OverlayWheel.Origin(client, scale, WheelState.LootOnly);
        var hub = new Point((int)Math.Round(82 * scale), (int)Math.Round(106 * scale));
        var loot = new Point((int)Math.Round(55 * scale), (int)Math.Round(47 * scale));
        var pick = new Point((int)Math.Round(109 * scale), loot.Y);
        var target = new Point(pick.X, (int)Math.Round(22 * scale));
        var trade = new Point((int)Math.Round(156 * scale), (int)Math.Round(92 * scale));
        var lootGap = new Point(hub.X, (int)Math.Round(48 * scale));
        var tradeGap = new Point((int)Math.Round(139 * scale), (int)Math.Round(56 * scale));
        var gap = new Point(hub.X, (int)Math.Round(84 * scale));
        var outside = new Point((int)(22 * scale), (int)(87 * scale));
        if (client.Height == 1360)
            Check(Math.Abs(open.X + hub.X - 358) <= 1 && Math.Abs(open.Y + hub.Y - (1360 - 222)) <= 1,
                "hub centered above the two flask slots");
        foreach (WheelState state in Enum.GetValues(typeof(WheelState)))
        using (var image = OverlayWheel.Render(logo, scale, state))
        {
            Point origin = OverlayWheel.Origin(client, scale, state);
            var localHub = new Point(open.X + hub.X - origin.X, open.Y + hub.Y - origin.Y);
            Check(client.Contains(new Rectangle(origin, image.Size)) &&
                origin.Y + image.Height < client.Bottom - 186 * client.Height / 1360.0,
                "the whole wheel stays in the game and clear of the flask frame");
            for (int x = 0; origin.X + x < client.Left + 264 * client.Height / 1360.0; x++)
            for (int y = 0; y < image.Height; y++)
                Check(image.GetPixel(x, y).A == 0, "leave the Life, Shield and Ward numbers unobstructed");
            Check(OverlayWheel.HitTest(localHub, scale, state) == OverlayWheel.Hit.Hub &&
                image.GetPixel(localHub.X, localHub.Y).A == 255, "stable open and cancel target");
            if (state == WheelState.Closed)
            {
                int side = (int)Math.Ceiling(48 * scale);
                Check(image.Size == new Size(side, side) && Math.Abs(localHub.X - side / 2) <= 1 &&
                    Math.Abs(localHub.Y - side / 2) <= 1, "closed layer shrinks around the same screen position");
                for (int i = 0; i < side; i++)
                    Check(image.GetPixel(i, 0).A == 0 && image.GetPixel(i, side - 1).A == 0 &&
                        image.GetPixel(0, i).A == 0 && image.GetPixel(side - 1, i).A == 0, "no clipping at the hub rim");
                foreach (var p in new[] { loot, pick, target, trade, gap, lootGap, tradeGap, outside })
                {
                    var local = new Point(open.X + p.X - origin.X, open.Y + p.Y - origin.Y);
                    Check((!new Rectangle(Point.Empty, image.Size).Contains(local) || image.GetPixel(local.X, local.Y).A == 0) &&
                        OverlayWheel.HitTest(local, scale, state) == OverlayWheel.Hit.None, "closed menu has no extra targets");
                }
                continue;
            }
            Check(origin == open, "trade options keep the open wheel anchored");
            var leave = new OverlayWheel.LeaveDelay();
            leave.SetLayer(origin, image.Size, scale);
            int tick = 0;
            foreach (var p in new[] { localHub, gap, lootGap, loot, pick, target, tradeGap, trade })
            {
                var cursor = new Point(origin.X + p.X, origin.Y + p.Y);
                Check(!leave.ShouldClose(cursor, false, tick += 1000) &&
                    !leave.ShouldClose(cursor, false, tick += 1000), "indefinite hover on all buttons and gaps");
            }
            var edge = new Point(origin.X + target.X, origin.Y - (int)(20 * scale));
            var away = new Point(origin.X + target.X, origin.Y - (int)(40 * scale));
            Check(!leave.ShouldClose(edge, false, 0) && !leave.ShouldClose(edge, false, 2000),
                "a small overshoot stays inside the scaled dismissal margin");
            Check(!leave.ShouldClose(away, false, 2100) && !leave.ShouldClose(away, false, 2699) &&
                !leave.ShouldClose(edge, false, 2800) && !leave.ShouldClose(away, false, 3100),
                "brief departures and re-entry reset the grace period");
            Check(!leave.ShouldClose(away, true, 4700) && !leave.ShouldClose(away, false, 4900) &&
                leave.ShouldClose(away, false, 5500), "a press is protected and sustained departure cancels");
            leave.Reset();
            Check(!leave.ShouldClose(away, false, Int32.MaxValue - 200) &&
                !leave.ShouldClose(away, false, Int32.MinValue + 398) &&
                leave.ShouldClose(away, false, Int32.MinValue + 399), "reopening and tick wraparound");
            leave.Reset();
            Check(!leave.ShouldClose(away, false, 7000), "new departure starts a fresh delay");
            leave.Reset();
            Check(!leave.ShouldClose(away, false, 8000), "pointer activity between refreshes cancels dismissal");
            foreach (Point p in new[] { Point.Empty, gap, lootGap, tradeGap, outside })
                Check(image.GetPixel(p.X, p.Y).A == 0 && OverlayWheel.HitTest(p, scale, state) == OverlayWheel.Hit.None,
                    "transparent parts of the wheel leave the game clickable");
            Check(image.GetPixel(loot.X, loot.Y).A == 255 &&
                OverlayWheel.HitTest(loot, scale, state) == OverlayWheel.Hit.LootFilter, "left loot filter sector");
            foreach (var p in new[] { pick, target })
                Check(image.GetPixel(p.X, p.Y).A == 255 &&
                    OverlayWheel.HitTest(p, scale, state) == OverlayWheel.Hit.PickLoot,
                    "Pick loot icon and label stay clickable in the same place with or without Trade");
            if (state == WheelState.LootOnly)
                Check(image.GetPixel(trade.X, trade.Y).A == 0 &&
                    OverlayWheel.HitTest(trade, scale, state) == OverlayWheel.Hit.None, "unlinked Trade area is clear");
            else
                Check(image.GetPixel(trade.X, trade.Y).A == 255 &&
                    OverlayWheel.HitTest(trade, scale, state) == OverlayWheel.Hit.Trade, "right trade sector");
        }
    }
}
