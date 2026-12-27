using System;
using System.Drawing;

internal static class TearDisplayTest
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        var client = new Size(3240, 1360);
        var settings = new InfusionSettings
        {
            Enabled = true, TrackIce = false, TrackFire = false, TrackLightning = false,
            TrackFrenzy = false, TrackSand = false
        };
        var one = new InfusionStacks(0, 0, 0, tear: 1);
        var two = new InfusionStacks(0, 0, 0, tear: 2);
        Check(!settings.TrackTear && settings.TearSlot == 6 && !settings.CanTrack &&
            !one.HasActiveBuff(settings), "Tear must start off in the upper middle slot.");
        settings.TrackTear = true;
        settings.TearSlot = 8;
        settings.Normalize();
        Check(settings.TearSlot == 6 && settings.CanTrack && !settings.ReadBuffRow &&
            one.HasActiveBuff(settings) && two.HasActiveBuff(settings) && one != two,
            "Tear alone should track and update between one and two charges.");

        foreach (bool split in new[] { false, true })
        {
            settings.Split = split;
            var bounds = InfusionRings.Bounds(client, settings);
            int x = (split ? -73 : 73) - bounds.Left, y = -75 - bounds.Top;
            using (var half = InfusionRings.Render(client, settings, one))
            using (var full = InfusionRings.Render(client, settings, two))
            {
                Check(half.GetPixel(x - 26, y + 10).B > 80 && half.GetPixel(x + 26, y + 10).B < 50 &&
                    full.GetPixel(x + 26, y + 10).B > 80, "Tear should fill left to right on the selected side.");
                if (split) Check(full.GetPixel(73 - bounds.Left, y).A == 0, "Tear was duplicated on the right.");
            }
            foreach (int count in new[] { -1, 0 })
            {
                var empty = new InfusionStacks(0, 0, 0, tear: count);
                using (var image = InfusionRings.Render(client, settings, empty))
                    Check(!empty.HasActiveBuff(settings) && image.GetPixel(x, y).A == 0,
                        "Empty and unreadable Tear must disappear even when Hide empty is off.");
            }
        }

        settings.TrackRage = settings.TrackGlory = settings.TrackShroud = settings.TrackSand = true;
        foreach (bool split in new[] { false, true })
        foreach (int scale in new[] { 65, 100, 150 })
        foreach (int count in new[] { 0, 2 })
        {
            settings.Split = split;
            settings.Scale = scale;
            var bounds = InfusionRings.Bounds(client, settings);
            var stacks = new InfusionStacks(0, 0, 0, rage: 12, glory: 1, sandSeconds: 11, shroud: 1, tear: count);
            using (var image = InfusionRings.Render(client, settings, stacks))
            {
                int x = (int)Math.Round(73 * scale / 100f);
                Func<int, int> row = offset => -bounds.Top - (int)Math.Round(offset * scale / 100f);
                foreach (int offset in new[] { 75, 112, 149, split ? 195 : 232 })
                    Check(image.GetPixel(x - bounds.Left, row(offset)).A > 0, "Tear moved or clipped another resource.");
                Check((image.GetPixel((split ? -x : x) - bounds.Left, row(split ? 75 : 186)).A > 0) == (count > 0),
                    "Tear did not keep its own row.");
                Check(image.GetPixel(x - bounds.Left, 0).A == 0, "The Sand badge touches the top edge.");
            }
        }
        settings.Scale = 65;
        settings.Horizontal = -45;
        var narrow = InfusionRings.Bounds(client, settings);
        using (var image = InfusionRings.Render(client, settings, new InfusionStacks(0, 0, 0, rage: 15, tear: 2)))
            Check(image.GetPixel(-narrow.Left, -narrow.Top - 49).A == 0, "Split resource badges overlap at minimum size.");
    }
}
