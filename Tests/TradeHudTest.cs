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
                Check(image.GetPixel(0, 0).A == 0, "transparent edge");
                Check(image.GetPixel(arm.X, arm.Y).A == 255 && image.GetPixel(live.X, live.Y).A == 255,
                    "opaque action targets");
            }
        }
    }
}
