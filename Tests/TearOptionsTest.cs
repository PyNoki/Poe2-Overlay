using System;
using System.Drawing;
using System.Windows.Forms;

internal static class TearOptionsTest
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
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

    internal static void Run()
    {
        var options = new InfusionSettings { TrackShroud = true, ShroudSlot = 2,
            TrackGlory = true, GlorySlot = 1, GloryReference = "saved", Split = true };
        const string tracker = "Track Tear Through Reality charges";
        const string position = "Tear skill position";
        using (var dialog = new InfusionPanel.ResourceOptionsDialog(options))
        {
            var track = Find<CheckBox>(dialog, tracker);
            var slot = Find<ComboBox>(dialog, position);
            Check(!track.Checked && !slot.Enabled && slot.SelectedIndex == 6 && slot.Text == "Upper row · middle",
                "Tear must default off in the upper middle slot.");
            track.Checked = true;
            Check(slot.Enabled && slot.Items.Count == 8, "Tear slot control is unavailable.");
            slot.SelectedIndex = 4;
            Check(!options.TrackTear && options.TearSlot == 6, "Unsaved edits changed tracking.");
            dialog.Apply(options);
            Check(options.TrackTear && options.TearSlot == 4 && !options.Enabled && options.Split &&
                options.TrackShroud && options.ShroudSlot == 2 && options.TrackGlory &&
                options.GlorySlot == 1 && options.GloryReference == "saved",
                "Tear must preserve the master switch, layout and other resources.");
        }
        using (var dialog = new InfusionPanel.ResourceOptionsDialog(options))
        {
            var track = Find<CheckBox>(dialog, tracker);
            var slot = Find<ComboBox>(dialog, position);
            Check(track.Checked && slot.Enabled && slot.SelectedIndex == 4, "Tear slot was not restored.");
            track.Checked = false;
            dialog.Apply(options);
            Check(!options.TrackTear && !slot.Enabled && options.TearSlot == 4, "Disabling Tear lost its slot.");
        }
        TestPreview();
    }

    private static void TestPreview()
    {
        var shop = ShopSettings.CreateDefault();
        shop.Infusions = new InfusionSettings { Split = true, TrackTear = true, TrackIce = false,
            TrackLightning = false, TrackFire = false, TrackFrenzy = false, TrackSand = false };
        using (var panel = new InfusionPanel(shop, delegate { return true; }))
        {
            panel.Size = new Size(765, 440);
            var cycle = Find<Button>(panel, "Cycle stacks");
            var preview = Find<Panel>(panel, "Buff preview");
            Check(cycle.Enabled && !shop.Infusions.CanTrack, "Tear preview should cycle without live tracking.");
            int one = PurplePixels(preview);
            cycle.PerformClick();
            int two = PurplePixels(preview);
            cycle.PerformClick();
            Check(one > 0 && two > one && PurplePixels(preview) == 0,
                "The split preview should show one Tear charge, then two, then hide the badge.");
        }
    }

    private static int PurplePixels(Control preview)
    {
        using (var image = new Bitmap(preview.Width, preview.Height))
        {
            preview.DrawToBitmap(image, preview.ClientRectangle);
            int pixels = 0;
            // Sample the badge area above and left of centre, away from the preview caption.
            for (int y = image.Height / 4; y < image.Height / 2; y++)
            for (int x = image.Width / 4; x < image.Width / 2; x++)
            {
                Color c = image.GetPixel(x, y);
                if (c.R > c.G + 15 && c.B > c.G + 30) pixels++;
            }
            return pixels;
        }
    }
}
