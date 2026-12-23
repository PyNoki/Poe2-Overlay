using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Xml.Serialization;

// Offline tests only. Optional arguments: screenshot path, Ice count, Lightning count,
// and the original client height if the screenshot contains only the top strip.
// Append --fire N to also check the Fire count.
internal static class InfusionTest
{
    private static void Check(bool ok, string message)
    {
        if (!ok)
            throw new InvalidOperationException(message);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            int? fire = null;
            if (args.Length >= 5 && args[args.Length - 2] == "--fire")
            {
                fire = int.Parse(args[args.Length - 1]);
                Array.Resize(ref args, args.Length - 2);
            }
            if (args.Length != 0 && args.Length != 3 && args.Length != 4)
                throw new ArgumentException("Expected screenshot path, Ice, Lightning, optional original height and optional --fire N.");
            TestSettings();
            TestTransparency();
            TestRings();
            using (var empty = new Bitmap(800, 94, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(empty))
                    g.Clear(Color.CornflowerBlue);
                Check(InfusionReader.Read(empty, 1360) == InfusionStacks.Empty, "False positive on a solid blue strip.");
                Check(InfusionReader.Read(empty, 2160) == InfusionStacks.Empty, "Incomplete strip must be ignored.");
            }
            if (args.Length > 0)
                TestCapture(args, fire);
            Console.WriteLine("PASS");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static void TestSettings()
    {
        var xml = new XmlSerializer(typeof(ShopSettings));
        using (var input = new StringReader("<ShopSettings><Infusions><Scale>115</Scale></Infusions></ShopSettings>"))
        {
            var existing = ((ShopSettings)xml.Deserialize(input)).Infusions;
            Check(existing.Scale == 115 && existing.Transparency == 0 && existing.OpacityAlpha == 255,
                "Existing ring settings should retain their scale and full opacity.");
            Check(existing.FireMax == 3, "Existing ring settings should default to three Fire stacks.");
        }
        using (var input = new StringReader("<ShopSettings><League>Example</League></ShopSettings>"))
        using (var stream = new MemoryStream())
        {
            var old = (ShopSettings)xml.Deserialize(input);
            Check(old.Infusions.Enabled && old.Infusions.IceMax == 4 && old.Infusions.LightningMax == 3 &&
                old.Infusions.FireMax == 3,
                "Missing defaults in legacy settings.");
            Check(old.Infusions.Transparency == 0 && old.Infusions.OpacityAlpha == 255,
                "Legacy settings should preserve the original ring brightness.");
            old.Infusions.Split = true;
            old.Infusions.Enabled = false;
            old.Infusions.Scale = 125;
            old.Infusions.LightningMax = 5;
            old.Infusions.FireMax = 6;
            old.Infusions.Transparency = 37;
            xml.Serialize(stream, old);
            stream.Position = 0;
            var saved = (ShopSettings)xml.Deserialize(stream);
            Check(saved.League == "Example" && saved.Infusions.Split && !saved.Infusions.Enabled &&
                saved.Infusions.Scale == 125 && saved.Infusions.LightningMax == 5, "Settings did not round trip.");
            Check(saved.Infusions.Transparency == 37, "Ring transparency did not round trip.");
            Check(saved.Infusions.FireMax == 6, "Fire stack limit did not round trip.");
            saved.Infusions.FireMax = 0;
            saved.Infusions.Normalize();
            Check(saved.Infusions.FireMax == 1, "Fire stack limit must be at least one.");
            saved.Infusions.FireMax = 10;
            saved.Infusions.Normalize();
            Check(saved.Infusions.FireMax == 9, "Fire stack limit must be at most nine.");
        }
    }

    private static void TestTransparency()
    {
        var options = new InfusionSettings { Transparency = -1 };
        options.Normalize();
        Check(options.Transparency == 0 && options.OpacityAlpha == 255, "Minimum transparency should be opaque.");
        options.Transparency = 50;
        options.Normalize();
        Check(options.Transparency == 50 && options.OpacityAlpha == 128, "Expected half opacity at 50%.");
        options.Transparency = 101;
        options.Normalize();
        Check(options.Transparency == 100 && options.OpacityAlpha == 0, "Maximum transparency should hide the rings.");
    }

    private static void TestRings()
    {
        var client = new Size(3240, 1360);
        var options = new InfusionSettings();
        Rectangle rect = InfusionRings.Bounds(client, options);
        Check(rect.Left > 0, "Default arcs should be on the right.");
        using (var rings = InfusionRings.Render(client, options, new InfusionStacks(2, 1, 0)))
        {
            Check(rings.Size == rect.Size && rings.GetPixel(0, 0).A == 0, "Unexpected overlay bounds or opacity.");
            Color lit = rings.GetPixel(182 - rect.Left, 33 - rect.Top);
            Color unlit = rings.GetPixel(182 - rect.Left, -33 - rect.Top);
            Check(lit.B > unlit.B + 60, "Ice should fill from the bottom up.");
        }
        options.Split = true;
        options.HideEmpty = true;
        rect = InfusionRings.Bounds(client, options);
        Check(rect.Left == -rect.Right, "Split layout should be symmetric.");
        using (var rings = InfusionRings.Render(client, options, new InfusionStacks(0, 3, 0)))
        {
            Check(rings.GetPixel(-185 - rect.Left, -rect.Top).A == 0, "Empty Ice should be hidden.");
            Check(rings.GetPixel(185 - rect.Left, -rect.Top).A > 200, "Lightning ring is missing.");
        }
        var fireOnly = new InfusionStacks(0, 0, 3);
        Check(fireOnly != InfusionStacks.Empty, "Fire alone should keep the overlay active.");
        foreach (bool split in new[] { false, true })
        {
            options.Split = split;
            using (var rings = InfusionRings.Render(client, options, fireOnly))
            {
                int orange = 0;
                for (int y = 0; y < rings.Height; y += 2)
                    for (int x = 0; x < rings.Width; x += 2)
                    {
                        Color c = rings.GetPixel(x, y);
                        if (c.A > 160 && c.R > 200 && c.G > 60 && c.G < 210 && c.B < 130)
                            orange++;
                    }
                Check(orange > 30, "Fire alone should light the " + (split ? "split" : "stacked") + " layout.");
            }
        }
    }

    private static void TestCapture(string[] args, int? fire)
    {
        using (var picture = new Bitmap(args[0]))
        {
            int height = args.Length == 4 ? int.Parse(args[3]) : picture.Height;
            int ice = int.Parse(args[1]), lightning = int.Parse(args[2]);
            var size = InfusionReader.StripSize(new Size(picture.Width, height));
            Check(picture.Height >= size.Height, "The screenshot is missing part of the buff row.");
            using (var strip = picture.Clone(new Rectangle(Point.Empty, size), PixelFormat.Format24bppRgb))
            {
                var actual = InfusionReader.Read(strip, height);
                Console.WriteLine("{0}   Ice {1}   Lightning {2}   Fire {3}",
                    Path.GetFileName(args[0]), actual.Ice, actual.Lightning, actual.Fire);
                Check(actual.Ice == ice && actual.Lightning == lightning,
                    "Unexpected stack counts. Expected Ice " + ice + " and Lightning " + lightning + ".");
                if (fire.HasValue)
                    Check(actual.Fire == fire.Value, "Expected Fire " + fire.Value + ".");
            }
        }
    }
}
