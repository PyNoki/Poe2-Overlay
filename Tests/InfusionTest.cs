using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using System.Xml.Serialization;

// Offline tests only. Optional arguments: screenshot path, Ice count, Lightning count,
// and the original client height if the screenshot contains only the top strip.
// Append --fire N, --frenzy N or --sand N to check additional counts and seconds.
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
            bool tearReplay = args.Length > 0 && args[0] == "--tear-replay";
            bool rainOfBladesReplay = args.Length == 2 && args[0] == "--rain-of-blades-replay";
            if (tearReplay && (args.Length < 3 || args.Length > 5))
                throw new ArgumentException("Expected --tear-replay <one> <two> [zero] [secondZero].");
            int? fire = null, frenzy = null, sand = null;
            while (!tearReplay && args.Length >= 5)
            {
                string option = args[args.Length - 2];
                if (option == "--fire" && !fire.HasValue)
                    fire = int.Parse(args[args.Length - 1]);
                else if (option == "--frenzy" && !frenzy.HasValue)
                    frenzy = int.Parse(args[args.Length - 1]);
                else if (option == "--sand" && !sand.HasValue)
                    sand = int.Parse(args[args.Length - 1]);
                else
                    throw new ArgumentException("Unknown or duplicate option " + option);
                Array.Resize(ref args, args.Length - 2);
            }
            if (!tearReplay && !rainOfBladesReplay && args.Length != 0 && args.Length != 3 && args.Length != 4)
                throw new ArgumentException("Expected screenshot path, Ice, Lightning, [original height] [--fire N] [--frenzy N] [--sand N].");
            TestSettings();
            TestTrackerSelection();
            TestTrackerControls();
            TestElementReading();
            TestTransparency();
            TestRings();
            TestBuffVisibility();
            TestFrenzyRings();
            TestResourceBadges();
            TestResourceColors();
            TestEclipseAndRainOfBlades();
            RageReaderTest.Run();
            GloryReaderTest.Run();
            ShroudReaderTest.Run();
            EclipseReaderTest.Run();
            RainOfBladesReaderTest.Run();
            TearReaderTest.Run();
            TearDisplayTest.Run();
            TearOptionsTest.Run();
            FrenzyReaderTest.Run();
            SandTimerTest.Run();
            TestSandCountdown();
            using (var empty = new Bitmap(800, 94, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(empty))
                    g.Clear(Color.CornflowerBlue);
                Check(InfusionReader.Read(empty, 1360) == InfusionStacks.Empty, "False positive on a solid blue strip.");
                Check(InfusionReader.Read(empty, 2160) == InfusionStacks.Empty, "Incomplete strip must be ignored.");
            }
            if (args.Length == 3 && args[0] == "--sand-replay")
                SandTimerTest.Replay(args[1], args[2]);
            else if (args.Length == 3 && args[0] == "--sand-rows")
                SandTimerTest.ReplayRows(args[1], args[2]);
            else if (args.Length == 3 && args[0] == "--shroud-replay")
                ShroudReaderTest.Replay(args[1], args[2]);
            else if (args.Length == 3 && args[0] == "--eclipse-replay")
                EclipseReaderTest.Replay(args[1], args[2]);
            else if (rainOfBladesReplay)
                RainOfBladesReaderTest.Replay(args[1]);
            else if (tearReplay)
                TearReaderTest.Replay(args[1], args[2], args.Length > 3 ? args[3] : null, args.Length > 4 ? args[4] : null);
            else if (args.Length > 0)
                TestCapture(args, fire, frenzy, sand);
            Console.WriteLine("PASS");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static void CheckNewDefaults(InfusionSettings settings)
    {
        Check(!settings.CanTrack && !settings.Enabled, "Live tracking requires a saved or checked master switch.");
        Check(settings.TrackIce && settings.TrackLightning && settings.TrackFire, "Missing default elements.");
        Check(settings.TrackFrenzy && settings.FrenzyMax == 3, "Frenzy should start enabled with three charges.");
        Check(settings.TrackSand, "The sand timer should start enabled.");
        Check(!settings.TrackRage && settings.RageMax == 30, "Rage should start disabled with a limit of 30.");
        Check(!settings.TrackGlory && settings.GlorySlot == 0 && settings.GloryReference == "",
            "Glory should start disabled without a reference.");
        Check(!settings.TrackShroud && settings.ShroudSlot == 7, "Shroud should default off in the upper-right slot.");
        Check(!settings.TrackEclipse && settings.EclipseSlot == 3 && !settings.TrackRainOfBlades,
            "Eclipse and Rain of Blades should default off with Eclipse in the fourth bottom slot.");
        Check(!settings.TrackTear && settings.TearSlot == 6, "Tear should default off in the upper middle slot.");
    }

    private static void TestSettings()
    {
        var xml = new XmlSerializer(typeof(ShopSettings));
        using (var input = new StringReader("<ShopSettings><Infusions><TrackVerisium>true</TrackVerisium>" +
            "</Infusions></ShopSettings>"))
        {
            var existing = ((ShopSettings)xml.Deserialize(input)).Infusions;
            Check(existing.TrackRainOfBlades && !existing.Enabled,
                "The v1.31.0 buff selection should survive the rename without enabling tracking.");
        }
        using (var input = new StringReader("<ShopSettings><Infusions><Enabled>true</Enabled>" +
            "<TrackSand>false</TrackSand></Infusions></ShopSettings>"))
        {
            var existing = ((ShopSettings)xml.Deserialize(input)).Infusions;
            Check(existing.CanTrack && existing.TrackIce && existing.TrackLightning && existing.TrackFire &&
                !existing.TrackSand && !existing.TrackShroud && existing.ShroudSlot == 7 &&
                !existing.TrackTear && existing.TearSlot == 6 && !existing.TrackEclipse && !existing.TrackRainOfBlades,
                "An upgrade must preserve enabled tracking and prior choices.");
        }
        using (var input = new StringReader("<ShopSettings><Infusions><Scale>115</Scale></Infusions></ShopSettings>"))
        {
            var existing = ((ShopSettings)xml.Deserialize(input)).Infusions;
            Check(existing.Scale == 115 && existing.Transparency == 0 && existing.OpacityAlpha == 255,
                "Existing ring settings should retain their scale and full opacity.");
            Check(existing.FireMax == 3, "Existing ring settings should default to three Fire stacks.");
            CheckNewDefaults(existing);
        }
        using (var input = new StringReader("<ShopSettings><League>Example</League></ShopSettings>"))
        using (var stream = new MemoryStream())
        {
            var old = (ShopSettings)xml.Deserialize(input);
            CheckNewDefaults(old.Infusions);
            Check(!old.Infusions.Enabled && old.Infusions.IceMax == 4 && old.Infusions.LightningMax == 3 &&
                old.Infusions.FireMax == 3,
                "Missing defaults in legacy settings.");
            Check(old.Infusions.Transparency == 0 && old.Infusions.OpacityAlpha == 255,
                "Legacy settings should preserve the original ring brightness.");
            old.Infusions.Split = true;
            old.Infusions.Enabled = false;
            old.Infusions.Scale = 125;
            old.Infusions.LightningMax = 5;
            old.Infusions.FireMax = 6;
            old.Infusions.TrackIce = old.Infusions.TrackFire = false;
            old.Infusions.TrackFrenzy = false;
            old.Infusions.TrackSand = false;
            old.Infusions.FrenzyMax = 7;
            old.Infusions.TrackRage = true;
            old.Infusions.RageMax = 48;
            old.Infusions.TrackGlory = true;
            old.Infusions.GlorySlot = 5;
            old.Infusions.GloryReference = "AAEC/w==";
            old.Infusions.TrackShroud = true;
            old.Infusions.ShroudSlot = 3;
            old.Infusions.TrackEclipse = old.Infusions.TrackRainOfBlades = true;
            old.Infusions.EclipseSlot = 1;
            old.Infusions.TrackTear = true;
            old.Infusions.TearSlot = 4;
            old.Infusions.RageColor = "#FF0033";
            old.Infusions.GloryColor = "#FF7722";
            old.Infusions.ShroudColor = "#115599";
            old.Infusions.TearColor = "#000000";
            old.Infusions.EclipseColor = "#FFFFFF";
            old.Infusions.RainColor = "#13AA90";
            old.Infusions.Transparency = 37;
            xml.Serialize(stream, old);
            stream.Position = 0;
            var saved = (ShopSettings)xml.Deserialize(stream);
            Check(saved.League == "Example" && saved.Infusions.Split && !saved.Infusions.Enabled &&
                saved.Infusions.Scale == 125 && saved.Infusions.LightningMax == 5, "Settings did not round trip.");
            Check(saved.Infusions.Transparency == 37, "Ring transparency did not round trip.");
            Check(saved.Infusions.FireMax == 6, "Fire stack limit did not round trip.");
            Check(!saved.Infusions.TrackIce && saved.Infusions.TrackLightning && !saved.Infusions.TrackFire &&
                !saved.Infusions.CanTrack, "Element selection or master switch did not round trip.");
            Check(!saved.Infusions.TrackFrenzy && saved.Infusions.FrenzyMax == 7, "Frenzy settings did not round trip.");
            Check(!saved.Infusions.TrackSand, "Sand timer setting did not round trip.");
            Check(saved.Infusions.TrackRage && saved.Infusions.RageMax == 48, "Rage settings did not round trip.");
            Check(saved.Infusions.TrackGlory && saved.Infusions.GlorySlot == 5 && saved.Infusions.GloryReference == "AAEC/w==",
                "Glory slot or reference did not round trip.");
            Check(saved.Infusions.TrackShroud && saved.Infusions.ShroudSlot == 3, "Shroud settings did not round trip.");
            Check(saved.Infusions.TrackEclipse && saved.Infusions.EclipseSlot == 1 && saved.Infusions.TrackRainOfBlades,
                "Eclipse and Rain of Blades settings did not round trip.");
            Check(saved.Infusions.TrackTear && saved.Infusions.TearSlot == 4, "Tear settings did not round trip.");
            Check(saved.Infusions.RageColor == "#FF0033" && saved.Infusions.GloryColor == "#FF7722" &&
                saved.Infusions.ShroudColor == "#115599" && saved.Infusions.TearColor == "#000000" &&
                saved.Infusions.EclipseColor == "#FFFFFF" && saved.Infusions.RainColor == "#13AA90",
                "Custom resource colors did not round trip.");
            saved.Infusions.FireMax = 0;
            saved.Infusions.FrenzyMax = 0;
            saved.Infusions.RageMax = -1;
            saved.Infusions.GlorySlot = 8;
            saved.Infusions.ShroudSlot = -1;
            saved.Infusions.EclipseSlot = 8;
            saved.Infusions.TearSlot = 8;
            saved.Infusions.Normalize();
            Check(saved.Infusions.FireMax == 1, "Fire stack limit must be at least one.");
            Check(saved.Infusions.FrenzyMax == 1 && saved.Infusions.RageMax == 1, "Invalid minimum buff limits.");
            Check(saved.Infusions.GlorySlot == 0 && saved.Infusions.GloryReference == "",
                "An invalid Glory slot must discard its reference.");
            Check(saved.Infusions.ShroudSlot == 7, "Invalid Shroud slot should reset to upper right.");
            Check(saved.Infusions.EclipseSlot == 3, "Invalid Eclipse slot should reset to the fourth bottom slot.");
            Check(saved.Infusions.TearSlot == 6, "Invalid Tear slot should reset to upper middle.");
            saved.Infusions.FireMax = 10;
            saved.Infusions.FrenzyMax = 10;
            saved.Infusions.RageMax = 201;
            saved.Infusions.Normalize();
            Check(saved.Infusions.FireMax == 9, "Fire stack limit must be at most nine.");
            Check(saved.Infusions.FrenzyMax == 9 && saved.Infusions.RageMax == 200, "Invalid maximum buff limits.");
        }
    }

    private static void TestTrackerSelection()
    {
        var client = new Size(1920, 1080);
        var settings = new InfusionSettings();
        var captures = new List<Rectangle>();
        Action read = delegate
        {
            captures.Clear();
            InfusionOverlay.ReadTrackers(client, settings, area => { captures.Add(area); return null; });
        };
        read();
        Check(captures.Count == 0, "The wheel alone must not start HUD reads.");
        settings.Enabled = true;
        read();
        Check(captures.Count == 1 && captures[0] == new Rectangle(Point.Empty, InfusionReader.StripSize(client)),
            "All buff icons should share one capture.");
        settings.TrackIce = settings.TrackLightning = settings.TrackFire = settings.TrackFrenzy = settings.TrackSand = false;
        read();
        Check(captures.Count == 0 && !new InfusionStacks(1, 1, 1, 1, sandSeconds: 3).HasActiveBuff(settings),
            "An empty selection should neither scan nor light up any rings.");
        settings.TrackEclipse = true;
        read();
        Check(captures.Count == 1 && captures[0] == SkillBar.Area(client, 3), "Eclipse should only scan its slot.");
        settings.EclipseSlot = 7;
        settings.TrackShroud = true;
        read();
        Check(captures.Count == 1 && captures[0] == SkillBar.Area(client, 7), "Eclipse should share a skill capture.");
        settings.TrackShroud = settings.TrackEclipse = false;
        settings.TrackRainOfBlades = true;
        foreach (bool sand in new[] { true, false })
        {
            settings.TrackSand = sand;
            read();
            Check(captures.Count == 1 && captures[0] == new Rectangle(Point.Empty, InfusionReader.StripSize(client, true)),
                "Rain of Blades requires one timed strip with or without Sand.");
        }
        settings.TrackRainOfBlades = false;
        settings.TrackGlory = true;
        read();
        Check(captures.Count == 0, "Glory must wait for calibration.");
        settings.TrackRage = true;
        read();
        Check(captures.Count == 1 && captures[0] == RageReader.Area(client), "Rage alone captured an extra region.");
        settings.TrackRage = false;
        settings.GloryReference = Convert.ToBase64String(new byte[108]);
        read();
        Check(captures.Count == 1 && captures[0] == SkillBar.Area(client, settings.GlorySlot),
            "Glory alone should only read its skill slot.");
        settings.TrackFire = true;
        read();
        Check(captures.Count == 2 && captures[0].Size == InfusionReader.StripSize(client, false),
            "A single element should use the shorter row without Sand.");
        settings.TrackFire = settings.TrackGlory = false;
        settings.TrackShroud = true;
        read();
        Check(captures.Count == 1 && captures[0] == SkillBar.Area(client, 7), "Shroud should read only its slot.");
        settings.TrackGlory = true;
        read();
        Check(captures.Count == 2 && captures[0] == SkillBar.Area(client, 0) && captures[1] == SkillBar.Area(client, 7),
            "Glory and Shroud should read their own slots.");
        settings.ShroudSlot = 0;
        read();
        Check(captures.Count == 1 && captures[0] == SkillBar.Area(client, 0), "A shared slot should only be captured once.");
        settings.TrackFire = true;
        settings.Transparency = 100;
        read();
        Check(captures.Count == 0, "Invisible rings must not scan.");
        settings.Transparency = 0;
        settings.Enabled = false;
        read();
        Check(captures.Count == 0, "The master switch must stop buff and resource reads.");
    }

    private static T Find<T>(Control parent, string name) where T : Control
    {
        foreach (Control child in parent.Controls)
        {
            if (child is T && (child.AccessibleName == name || child.Text == name)) return (T)child;
            var match = Find<T>(child, name);
            if (match != null) return match;
        }
        return null;
    }

    private static void TestTrackerControls()
    {
        bool save = true;
        var shop = ShopSettings.CreateDefault();
        using (var panel = new InfusionPanel(shop, delegate { return save; }))
        {
            var master = Find<CheckBox>(panel, "Show buff rings in PoE2");
            foreach (string name in new[] { "Ice", "Lightning", "Fire" })
            {
                var check = Find<CheckBox>(panel, "Track " + name);
                var limit = Find<NumericUpDown>(panel, name + " stack limit");
                check.Checked = false;
                Check(!limit.Enabled && !shop.Infusions.Enabled, "Changing " + name + " started scanning.");
            }
            Find<CheckBox>(panel, "Track Frenzy Charges").Checked = false;
            Find<CheckBox>(panel, "Track Sand timer").Checked = false;
            master.Checked = true;
            Check(!shop.Infusions.CanTrack && !Find<Button>(panel, "Cycle stacks").Enabled, "Empty preview still active.");
            var fire = Find<CheckBox>(panel, "Track Fire");
            fire.Checked = true;
            Check(shop.Infusions.CanTrack && shop.Infusions.TrackFire && !shop.Infusions.TrackIce &&
                !shop.Infusions.TrackLightning, "Fire-only selection did not persist.");
            Find<Button>(panel, "Reset layout").PerformClick();
            Check(shop.Infusions.TrackFire && !shop.Infusions.TrackSand && !shop.Infusions.TrackLightning,
                "Reset layout changed the selection.");
            save = false;
            fire.Checked = false;
            Check(fire.Checked && shop.Infusions.TrackFire, "Failed save should restore the previous selection.");
        }
        var options = new InfusionSettings { TrackGlory = true, GlorySlot = 1, GloryReference = "saved" };
        using (var dialog = new InfusionPanel.ResourceOptionsDialog(options))
        {
            var track = Find<CheckBox>(dialog, "Track Shroud readiness");
            var slot = Find<ComboBox>(dialog, "Shroud skill position");
            Check(!track.Checked && !slot.Enabled && slot.SelectedIndex == 7, "Shroud defaults missing in Resources.");
            track.Checked = true;
            Check(slot.Enabled, "Shroud skill position is unavailable.");
            slot.SelectedIndex = 4;
            dialog.Apply(options);
            Check(options.TrackShroud && options.ShroudSlot == 4 && !options.Enabled &&
                options.TrackGlory && options.GlorySlot == 1 && options.GloryReference == "saved",
                "Shroud must preserve Glory calibration and the master switch.");
            var eclipse = Find<CheckBox>(dialog, "Track Eclipse readiness");
            var position = Find<ComboBox>(dialog, "Eclipse skill position");
            var rainOfBlades = Find<CheckBox>(dialog, "Track Rain");
            Check(!eclipse.Checked && !rainOfBlades.Checked && !position.Enabled && position.SelectedIndex == 3,
                "New tracker defaults missing in Resources.");
            eclipse.Checked = rainOfBlades.Checked = true;
            Check(position.Enabled && position.Items.Count == 8, "Missing Eclipse skill positions.");
            position.SelectedIndex = 6;
            dialog.Apply(options);
            Check(options.TrackEclipse && options.EclipseSlot == 6 && options.TrackRainOfBlades &&
                options.TrackShroud && options.ShroudSlot == 4 && options.GloryReference == "saved" && !options.Enabled,
                "New resources should apply independently of existing skills.");
        }
    }

    private static void TestElementReading()
    {
        // Approximate coloured highlights and silver single-stack rims. Put one
        // of the icons on the second row and include padding in the row stride.
        using (var strip = new Bitmap(267, 224, PixelFormat.Format24bppRgb))
        {
            using (var g = Graphics.FromImage(strip))
            {
                g.Clear(Color.FromArgb(42, 38, 40));
                g.FillRectangle(Brushes.AliceBlue, 54, 41, 3, 3);
                g.FillRectangle(Brushes.White, 39, 56, 3, 3);
                g.FillRectangle(Brushes.LightGray, 29, 41, 3, 3);
                g.FillRectangle(Brushes.LightCyan, 49, 47, 3, 3);
                g.FillRectangle(Brushes.LightBlue, 34, 65, 3, 3);
                g.FillRectangle(Brushes.LightBlue, 60, 32, 3, 3);
                g.FillRectangle(Brushes.DarkBlue, 105, 124, 47, 47);
                g.FillRectangle(Brushes.LightBlue, 119, 154, 3, 3);
                g.FillRectangle(Brushes.LightBlue, 139, 149, 3, 3);
                g.FillRectangle(Brushes.RoyalBlue, 124, 133, 3, 3);
                g.FillRectangle(Brushes.RoyalBlue, 128, 152, 3, 3);
                g.FillRectangle(Brushes.LightSkyBlue, 108, 154, 3, 3);
                g.FillRectangle(Brushes.LightSkyBlue, 120, 159, 3, 3);
                g.FillRectangle(Brushes.MidnightBlue, 109, 124, 28, 5);
                g.FillRectangle(Brushes.LightYellow, 207, 59, 3, 3);
                g.FillRectangle(Brushes.LightYellow, 224, 43, 3, 3);
                g.FillRectangle(Brushes.LightYellow, 204, 41, 3, 3);
                g.FillRectangle(Brushes.Brown, 193, 55, 3, 3);
                g.FillRectangle(Brushes.Maroon, 228, 56, 3, 3);
                g.FillRectangle(Brushes.OrangeRed, 213, 49, 3, 3);
                g.FillRectangle(Brushes.Brown, 199, 46, 3, 3);
                g.FillRectangle(Brushes.Brown, 192, 66, 3, 3);
                g.FillRectangle(Brushes.Brown, 219, 63, 3, 3);
                foreach (var point in new[] { new Point(40, 51), new Point(128, 145), new Point(214, 51) })
                    g.DrawLine(Pens.Silver, point.X - 20, point.Y + 28, point.X + 20, point.Y + 28);
            }
            var options = new InfusionSettings { Enabled = true, TrackFrenzy = false, TrackSand = false };
            var all = InfusionReader.Read(strip, 1360, options);
            Check(all == new InfusionStacks(1, 1, 1), "Element highlights misread. " + all);
            options.TrackLightning = false;
            Check(InfusionReader.Read(strip, 1360, options) == new InfusionStacks(1, 0, 1), "Unchecked Lightning read.");
            options.TrackLightning = true;
            options.TrackIce = options.TrackFire = false;
            Check(InfusionReader.Read(strip, 1360, options) == new InfusionStacks(0, 1, 0), "Unchecked Ice or Fire read.");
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

    private static void TestBuffVisibility()
    {
        var options = new InfusionSettings();
        var frenzy = new InfusionStacks(0, 0, 0, 1);
        var rage = new InfusionStacks(0, 0, 0, rage: 10);
        var glory = new InfusionStacks(0, 0, 0, glory: 1);
        var shroud = new InfusionStacks(0, 0, 0, shroud: 1);
        Check(frenzy.HasActiveBuff(options) && frenzy != InfusionStacks.Empty &&
            frenzy != new InfusionStacks(0, 0, 0, 2), "Frenzy alone must show and update the overlay.");
        Check(!rage.HasActiveBuff(options) && !glory.HasActiveBuff(options) && !shroud.HasActiveBuff(options),
            "Disabled resources kept rings visible.");
        options.TrackFrenzy = false;
        Check(!frenzy.HasActiveBuff(options) && new InfusionStacks(0, 1, 0, 1).HasActiveBuff(options),
            "Disabling Frenzy should only suppress Frenzy.");
        options.TrackFrenzy = options.TrackRage = options.TrackGlory = options.TrackShroud = true;
        Check(rage.HasActiveBuff(options) && glory.HasActiveBuff(options) &&
            rage != InfusionStacks.Empty && glory != InfusionStacks.Empty, "Resource-only changes must update the overlay.");
        Check(shroud.HasActiveBuff(options) && shroud != InfusionStacks.Empty &&
            !new InfusionStacks(0, 0, 0, shroud: -1).HasActiveBuff(options), "Only ready Shroud should activate the overlay.");
        Check(!InfusionStacks.Empty.HasActiveBuff(options) &&
            !new InfusionStacks(0, 0, 0, -1, -1, -1).HasActiveBuff(options), "Empty or unreadable buffs appeared active.");
    }

    private static void TestFrenzyRings()
    {
        var client = new Size(3240, 1360);
        var options = new InfusionSettings { HideEmpty = true };
        foreach (bool split in new[] { false, true })
        {
            options.Split = split;
            options.TrackFrenzy = true;
            Rectangle rect = InfusionRings.Bounds(client, options);
            int partial = 0;
            foreach (int charges in new[] { 1, 5, 0, -1 })
            using (var rings = InfusionRings.Render(client, options, new InfusionStacks(0, 0, 0, charges)))
            {
                int green = 0;
                for (int y = 0; y < rings.Height; y += 2)
                for (int x = 0; x < rings.Width; x += 2)
                {
                    Color c = rings.GetPixel(x, y);
                    if (c.A == 0) continue;
                    Check(charges > 0, "An empty or unreadable Frenzy ring should be hidden.");
                    Check((x + rect.Left < 0) == split, "Frenzy ring is on the wrong side.");
                    if (c.A > 160 && c.G > 150 && c.G > c.R + 40 && c.G > c.B + 40) green++;
                }
                if (charges == 1)
                {
                    Check(green > 30, "One Frenzy charge should light a green segment.");
                    partial = green;
                }
                // The green symbol and rim stay lit at all positive counts.
                if (charges == 5)
                    Check(green > partial * 1.5, "A count above the configured limit should fill the Frenzy ring.");
            }
            options.TrackFrenzy = false;
            using (var rings = InfusionRings.Render(client, options, new InfusionStacks(0, 0, 0, 3)))
                for (int y = 0; y < rings.Height; y += 2)
                for (int x = 0; x < rings.Width; x += 2)
                    Check(rings.GetPixel(x, y).A == 0, "Disabled Frenzy must leave the overlay clear.");
        }
    }

    private static void TestResourceBadges()
    {
        var client = new Size(3240, 1360);
        var options = new InfusionSettings { HideEmpty = true, TrackRage = true, TrackGlory = true };
        foreach (bool split in new[] { false, true })
        {
            options.Split = split;
            foreach (var stacks in new[] { new InfusionStacks(0, 0, 0, rage: 12, glory: 1),
                new InfusionStacks(0, 0, 0, rage: 0, glory: 1), new InfusionStacks(0, 0, 0, rage: 15, glory: -1),
                InfusionStacks.Empty })
            using (var image = InfusionRings.Render(client, options, stacks))
            {
                Rectangle rect = InfusionRings.Bounds(client, options);
                Check((image.GetPixel(73 - rect.Left, -75 - rect.Top).A > 0) == (stacks.Rage > 0),
                    "Rage badge visibility is incorrect.");
                Check((image.GetPixel(73 - rect.Left, -112 - rect.Top).A > 0) == (stacks.Glory > 0),
                    "Glory badge visibility is incorrect.");
            }
        }

        options.TrackShroud = true;
        options.TrackFrenzy = false;
        options.HideEmpty = false;
        foreach (bool split in new[] { false, true })
        foreach (bool resources in new[] { false, true })
        foreach (bool sand in new[] { false, true })
        {
            options.Split = split;
            options.TrackRage = options.TrackGlory = resources;
            options.TrackSand = sand;
            Rectangle rect = InfusionRings.Bounds(client, options);
            int x = 73 - rect.Left, y = -(resources ? 149 : 75) - rect.Top;
            foreach (int ready in new[] { -1, 0, 1 })
            using (var image = InfusionRings.Render(client, options,
                new InfusionStacks(0, 0, 0, rage: 12, glory: 1, sandSeconds: 12, shroud: ready)))
            {
                Check((image.GetPixel(x, y).A > 0) == (ready == 1), "Only ready Shroud should paint a badge.");
                Check(x > 52 && y > 17 && image.GetPixel(x, 0).A == 0, "Shroud or Sand was clipped.");
                if (sand)
                    Check(image.GetPixel(x, y - 46).A > 0 && image.GetPixel(x, y - 20).A == 0,
                        "Sand must stay above the Shroud row, even on cooldown.");
            }
        }
    }

    private static void TestResourceColors()
    {
        var client = new Size(3240, 1360);
        var options = new InfusionSettings { TrackRage = true, TrackGlory = true, TrackShroud = true,
            TrackTear = true, TrackEclipse = true, TrackRainOfBlades = true, HideEmpty = true };
        var full = new InfusionStacks(0, 0, 0, rage: 30, glory: 1, shroud: 1, tear: 2, eclipse: 1, rainOfBladesSeconds: 14);
        var rect = InfusionRings.Bounds(client, options);
        // Sample the rim and fill just below the text on each fully lit badge.
        int[] bottoms = { -60, -97, -134, -171, -208, -245 };
        string[] defaults = { "#FF705D", "#FFD464", "#58F4D1", "#D171FF", "#9BECFF", "#65A4FF" };
        Action<InfusionSettings, string>[] set = {
            (s, c) => s.RageColor = c, (s, c) => s.GloryColor = c, (s, c) => s.ShroudColor = c,
            (s, c) => s.TearColor = c, (s, c) => s.EclipseColor = c, (s, c) => s.RainColor = c
        };
        using (var original = InfusionRings.Render(client, options, full))
        for (int target = 0; target < set.Length; target++)
        foreach (var color in new[] { "#00FF00", "#nothex", defaults[target] })
        {
            var custom = options.Copy();
            set[target](custom, color);
            custom.Normalize();
            using (var image = InfusionRings.Render(client, custom, full))
            for (int row = 0; row < bottoms.Length; row++)
            foreach (int inset in new[] { 0, 4 })
            {
                int x = 73 - rect.Left, y = bottoms[row] - inset - rect.Top;
                Color pixel = image.GetPixel(x, y);
                if (row == target && color == "#00FF00")
                    Check(pixel.G > pixel.R + 50 && pixel.G > pixel.B + 50, "Missing custom color on row " + row);
                else
                    Check(pixel == original.GetPixel(x, y), "Default badge color changed on row " + row);
            }
        }
    }

    private static void TestEclipseAndRainOfBlades()
    {
        var options = new InfusionSettings { Enabled = true, HideEmpty = true, TrackSand = false };
        var eclipse = new InfusionStacks(0, 0, 0, eclipse: 1);
        var rainOfBlades = new InfusionStacks(0, 0, 0, rainOfBladesSeconds: 14);
        var untimed = new InfusionStacks(0, 0, 0, rainOfBladesSeconds: -1);
        Check(!eclipse.HasActiveBuff(options) && !rainOfBlades.HasActiveBuff(options), "Disabled alerts became visible.");
        options.TrackEclipse = options.TrackRainOfBlades = true;
        Check(eclipse.HasActiveBuff(options) && eclipse != InfusionStacks.Empty &&
            !new InfusionStacks(0, 0, 0, eclipse: -1).HasActiveBuff(options), "Only ready Eclipse should appear.");
        Check(rainOfBlades.HasActiveBuff(options) && untimed.HasActiveBuff(options) &&
            rainOfBlades != untimed && untimed != InfusionStacks.Empty &&
            rainOfBlades != new InfusionStacks(0, 0, 0, rainOfBladesSeconds: 13), "Missing Rain of Blades redraw.");
        var expired = new InfusionStacks(0, 0, 0, rainOfBladesSeconds: SandTimer.Expired);
        Check(!expired.HasActiveBuff(options) && expired == InfusionStacks.Empty &&
            expired.GetHashCode() == InfusionStacks.Empty.GetHashCode(), "Expired Rain of Blades must disappear.");

        var timer = new SandCountdown();
        Check(timer.ObserveVisible(-1, 0) == -1 && timer.ObserveVisible(14, 150) == 14 &&
            timer.ObserveVisible(-1, 1250) == 13 && timer.ObserveVisible(SandTimer.Expired, 1400) == 13 &&
            timer.ObserveVisible(13, 1550) == 13, "An unreadable or spurious zero broke the timer.");
        Check(timer.ObserveVisible(0, 1700) == 0 && timer.ObserveVisible(-1, 1850) == -1,
            "The previous timer must clear as soon as the icon disappears.");
        Check(timer.ObserveVisible(1, 2000) == 1 && timer.ObserveVisible(SandTimer.Expired, 2150) == 0,
            "A real zero must hide the Rain of Blades badge.");

        var client = new Size(3240, 1360);
        // Check both the name-only and timed labels against the 100px badge.
        foreach (var sample in new[] { untimed, rainOfBlades })
        using (var image = InfusionRings.Render(client, options, sample))
        {
            var bounds = InfusionRings.Bounds(client, options);
            for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
                if (Math.Abs(x + bounds.Left - 73) > 53)
                    Check(image.GetPixel(x, y).A == 0, "Rain of Blades text overflowed its badge.");
        }
        options.TrackShroud = options.TrackTear = options.TrackRage = options.TrackGlory = true;
        foreach (bool split in new[] { false, true })
        foreach (int scale in new[] { 65, 100, 150 })
        foreach (bool sand in new[] { false, true })
        {
            options.Split = split;
            options.Scale = scale;
            options.TrackSand = sand;
            var rect = InfusionRings.Bounds(client, options);
            int row = split ? 186 : 223;
            int x = (int)Math.Round(73 * scale / 100.0) - rect.Left;
            Func<int, int> y = offset => -(int)Math.Round((row + offset) * scale / 100.0) - rect.Top;
            var full = new InfusionStacks(2, 2, 2, 2, 12, 1, 16, 1, 2, 1, 14);
            using (var active = InfusionRings.Render(client, options, full))
            using (var alone = InfusionRings.Render(client, options, untimed))
            {
                Check(active.GetPixel(x, 0).A == 0 && active.GetPixel(x, y(0)).A > 0 &&
                    active.GetPixel(x, y(47)).A > 0 && active.GetPixel(x, y(19)).A == 0,
                    "Eclipse and Rain of Blades badges overlap or clip.");
                Check(alone.GetPixel(x, y(0)).A == 0 && alone.GetPixel(x, y(47)).A > 0,
                    "Rain of Blades must keep its row when Eclipse and the timer are hidden.");
                if (sand)
                    Check(active.GetPixel(x, y(103)).A > 0 && active.GetPixel(x, y(76)).A == 0,
                        "Sand must remain above Rain of Blades.");
            }
            options.Vertical = -240;
            Check(InfusionRings.Bounds(client, options).Top + client.Height * 7 / 16 >= -1,
                "A tall badge stack can move above the game window.");
            options.Vertical = 0;
        }
    }

    private static void TestSandCountdown()
    {
        var timer = new SandCountdown();
        Check(timer.Observe(16, 0) == 16 && timer.Observe(15, 950) == 15, "Sand timer lost a second.");
        Check(timer.Observe(55, 1110) == 15 && timer.Observe(15, 1270) == 15, "Spurious timer jump.");
        Check(timer.Observe(-1, 1430) == 15 && timer.Observe(-1, 2330) == 14, "Briefly unreadable timer.");
        Check(timer.Observe(-1, 3340) == 13 && timer.Observe(-1, 3480) == 13, "Unreadable digits hid active Sand.");
        timer.Clear();
        Check(timer.Observe(5, 3640) == 5 && timer.Observe(16, 3800) == 5 && timer.Observe(16, 3960) == 16,
            "Sand refresh was ignored.");
        Check(timer.Observe(0, 4120) == 16 && timer.Observe(0, 4600) == 16 &&
            timer.Observe(0, 5080) == 15 && timer.Observe(0, 5720) == 0 && timer.Observe(-1, 5880) == 0,
            "Missing Sand icon grace period.");
        var options = new InfusionSettings { HideEmpty = true };
        var active = new InfusionStacks(0, 0, 0, sandSeconds: 16);
        var warning = new InfusionStacks(0, 0, 0, sandSeconds: 5);
        Check(active != warning && active.HasActiveBuff(options), "Sand alone should keep the overlay visible.");
        var client = new Size(1920, 1360);
        foreach (bool split in new[] { false, true })
        foreach (bool resources in new[] { false, true })
        {
            options.Split = split;
            options.TrackRage = options.TrackGlory = resources;
            options.TrackSand = true;
            var bounds = InfusionRings.Bounds(client, options);
            int x = 69 - bounds.Left, y = -(resources ? 158 : 84) - bounds.Top;
            using (var regular = InfusionRings.Render(client, options, active))
            using (var urgent = InfusionRings.Render(client, options, warning))
            using (var empty = InfusionRings.Render(client, options, InfusionStacks.Empty))
            {
                Color gold = regular.GetPixel(x, y - 21), red = urgent.GetPixel(x, y - 21);
                Check(gold.R > 200 && gold.G > 160 && red.R > 200 && red.G < 140, "Sand warning colour missing.");
                Check(empty.GetPixel(x, y).A == 0, "Expired sand timer visible.");
            }
            options.TrackSand = false;
            Check(!active.HasActiveBuff(options), "Disabled sand timer kept overlay active.");
        }
    }

    private static void TestCapture(string[] args, int? fire, int? frenzy, int? sand)
    {
        using (var picture = new Bitmap(args[0]))
        {
            int height = args.Length == 4 ? int.Parse(args[3]) : picture.Height;
            int ice = int.Parse(args[1]), lightning = int.Parse(args[2]);
            var size = InfusionReader.StripSize(new Size(picture.Width, height), sand.HasValue);
            // A cropped single-row sample is still useful for the first row.
            size.Height = Math.Min(size.Height, picture.Height);
            Check(size.Height >= height * 92.0 / 1360, "The screenshot is missing part of the buff row.");
            using (var strip = picture.Clone(new Rectangle(Point.Empty, size), PixelFormat.Format24bppRgb))
            {
                var actual = InfusionReader.Read(strip, height, trackSand: sand.HasValue);
                Console.WriteLine("{0}   Ice {1}   Lightning {2}   Fire {3}   Frenzy {4}{5}",
                    Path.GetFileName(args[0]), actual.Ice, actual.Lightning, actual.Fire, actual.Frenzy,
                    sand.HasValue ? "   Sand " + actual.SandSeconds + "s" : "");
                Check(actual.Ice == ice && actual.Lightning == lightning,
                    "Unexpected stack counts. Expected Ice " + ice + " and Lightning " + lightning + ".");
                if (fire.HasValue)
                    Check(actual.Fire == fire.Value, "Expected Fire " + fire.Value + ".");
                if (frenzy.HasValue)
                    Check(actual.Frenzy == frenzy.Value, "Expected Frenzy " + frenzy.Value + ".");
                if (sand.HasValue)
                    Check(actual.SandSeconds == sand.Value, "Expected Sand " + sand.Value + "s.");
            }
        }
    }
}
