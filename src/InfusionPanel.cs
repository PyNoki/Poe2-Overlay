using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

internal sealed class InfusionPanel : UserControl
{
    private static readonly Color Surface = Color.FromArgb(21, 25, 34);
    private static readonly Color Muted = Color.FromArgb(166, 181, 199);
    private readonly ShopSettings shop;
    private readonly Func<bool> save;
    private readonly CheckBox enabled = new CheckBox { Text = "Show infusion rings in PoE2" };
    private readonly CheckBox split = new CheckBox { Text = "Split rings across both sides" };
    private readonly CheckBox hideEmpty = new CheckBox { Text = "Hide individual empty rings" };
    private readonly NumericUpDown ice = Picker("Ice stack limit", 1, 9, 1);
    private readonly NumericUpDown lightning = Picker("Lightning stack limit", 1, 9, 1);
    private readonly NumericUpDown fire = Picker("Fire stack limit", 1, 9, 1);
    private readonly NumericUpDown size = Picker("Ring size in percent", 65, 150, 5);
    private readonly NumericUpDown across = Picker("Distance adjustment", -45, 240, 5);
    private readonly NumericUpDown down = Picker("Vertical adjustment", -240, 240, 10);
    private readonly TrackBar transparency = new TrackBar
    {
        AccessibleName = "Ring transparency in percent", Minimum = 0, Maximum = 100,
        TickStyle = TickStyle.None, SmallChange = 1, LargeChange = 10,
        AutoSize = false, Height = 26, Anchor = AnchorStyles.Left | AnchorStyles.Right,
        BackColor = Surface
    };
    private readonly Label percentage = new Label
    {
        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight, ForeColor = InfusionRings.Ice
    };
    private readonly Preview preview = new Preview();
    private readonly Label footer = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private bool restoring;

    public InfusionPanel(ShopSettings settings, Func<bool> saveSettings)
    {
        shop = settings;
        save = saveSettings;
        if (shop.Infusions == null)
            shop.Infusions = new InfusionSettings();
        shop.Infusions.Normalize();
        Dock = DockStyle.Fill;
        BackColor = Surface;
        ForeColor = Color.FromArgb(240, 244, 252);
        AutoScroll = true;

        var main = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3,
            Padding = new Padding(16, 8, 16, 6), MinimumSize = new Size(615, 355)
        };
        main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        main.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 278));
        main.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        main.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        enabled.Font = new Font("Segoe UI", 12, FontStyle.Bold);
        enabled.AutoSize = true;
        enabled.Anchor = AnchorStyles.Left;
        main.Controls.Add(enabled, 0, 0);
        var reset = ActionButton("Reset layout", delegate
        {
            var defaults = new InfusionSettings
            {
                Enabled = enabled.Checked, IceMax = (int)ice.Value, LightningMax = (int)lightning.Value,
                FireMax = (int)fire.Value
            };
            SetFields(defaults);
            Changed(this, EventArgs.Empty);
        });
        preview.Dock = DockStyle.Fill;
        var cycle = ActionButton("Cycle stacks", delegate { preview.Cycle(); });
        var buttons = new FlowLayoutPanel { Anchor = AnchorStyles.Right, AutoSize = true, WrapContents = false };
        buttons.Controls.Add(cycle);
        buttons.Controls.Add(reset);
        main.Controls.Add(buttons, 1, 0);
        var display = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 3, Margin = Padding.Empty
        };
        display.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        display.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        display.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
        display.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        display.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        display.Controls.Add(preview, 0, 0);
        display.SetColumnSpan(preview, 3);
        display.Controls.Add(new Label { Text = "Transparency", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        display.Controls.Add(transparency, 1, 1);
        display.Controls.Add(percentage, 2, 1);
        main.Controls.Add(display, 0, 1);

        var fields = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, RowCount = 8, ColumnCount = 2, Padding = new Padding(14, 0, 0, 0)
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        for (int i = 0; i < fields.RowCount; i++)
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / fields.RowCount));
        Field(fields, 0, "Ice stack limit", ice, InfusionRings.Ice);
        Field(fields, 1, "Lightning stack limit", lightning, InfusionRings.Lightning);
        Field(fields, 2, "Fire stack limit", fire, InfusionRings.Fire);
        Field(fields, 3, "Size (%)", size, ForeColor);
        Field(fields, 4, "Horizontal offset", across, ForeColor);
        Field(fields, 5, "Vertical offset", down, ForeColor);
        split.AutoSize = hideEmpty.AutoSize = true;
        split.Anchor = hideEmpty.Anchor = AnchorStyles.Left;
        fields.Controls.Add(split, 0, 6);
        fields.SetColumnSpan(split, 2);
        fields.Controls.Add(hideEmpty, 0, 7);
        fields.SetColumnSpan(hideEmpty, 2);
        main.Controls.Add(fields, 1, 1);
        main.Controls.Add(footer, 0, 2);
        main.SetColumnSpan(footer, 2);
        Controls.Add(main);

        SetFields(shop.Infusions);
        enabled.CheckedChanged += Changed;
        split.CheckedChanged += Changed;
        hideEmpty.CheckedChanged += Changed;
        transparency.ValueChanged += Changed;
        transparency.MouseCaptureChanged += delegate
        {
            if (!transparency.Capture && transparency.Value != shop.Infusions.Transparency)
                Changed(transparency, EventArgs.Empty);
        };
        foreach (var field in new[] { ice, lightning, fire, size, across, down })
            field.ValueChanged += Changed;
    }

    private static NumericUpDown Picker(string name, int minimum, int maximum, int step)
    {
        return new NumericUpDown
        {
            AccessibleName = name, Minimum = minimum, Maximum = maximum, Increment = step,
            Anchor = AnchorStyles.Left | AnchorStyles.Right, TextAlign = HorizontalAlignment.Center,
            BackColor = Color.FromArgb(12, 16, 24), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle
        };
    }

    private static void Field(TableLayoutPanel table, int row, string text, Control field, Color color)
    {
        table.Controls.Add(new Label
        {
            Text = text, ForeColor = color, AutoSize = true, Anchor = AnchorStyles.Left
        }, 0, row);
        table.Controls.Add(field, 1, row);
    }

    private static Button ActionButton(string text, Action click)
    {
        var button = new Button
        {
            Text = text, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, AutoSize = true,
            Padding = new Padding(7, 0, 7, 0), BackColor = Color.FromArgb(33, 44, 63)
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(73, 94, 123);
        button.Click += delegate { click(); };
        return button;
    }

    private void SetFields(InfusionSettings value)
    {
        restoring = true;
        enabled.Checked = value.Enabled;
        split.Checked = value.Split;
        hideEmpty.Checked = value.HideEmpty;
        size.Value = value.Scale;
        transparency.Value = value.Transparency;
        across.Value = value.Horizontal;
        down.Value = value.Vertical;
        ice.Value = value.IceMax;
        lightning.Value = value.LightningMax;
        fire.Value = value.FireMax;
        restoring = false;
        ShowSample(value);
    }

    private void Changed(object sender, EventArgs args)
    {
        if (restoring)
            return;
        InfusionSettings previous = shop.Infusions;
        var value = new InfusionSettings
        {
            Enabled = enabled.Checked, Split = split.Checked, HideEmpty = hideEmpty.Checked,
            IceMax = (int)ice.Value, LightningMax = (int)lightning.Value, FireMax = (int)fire.Value,
            Scale = (int)size.Value,
            Horizontal = (int)across.Value, Vertical = (int)down.Value, Transparency = transparency.Value
        };
        // Preview continuously while dragging, but write settings just once on release.
        if (sender == transparency && transparency.Capture)
        {
            ShowSample(value);
            return;
        }
        shop.Infusions = value;
        if (save())
            ShowSample(value);
        else
        {
            shop.Infusions = previous;
            SetFields(previous);
            footer.Text = "Could not save your infusion settings. The previous values have been restored.";
        }
    }

    private void ShowSample(InfusionSettings value)
    {
        percentage.Text = value.Transparency + "%";
        preview.Options = value;
        preview.Invalidate();
        footer.ForeColor = Muted;
        footer.Text = value.Enabled
            ? "Reads the top buff row while PoE2 is in front. All rings disappear when you run out of stacks."
            : "In-game tracking is off. You can still try the rings in the preview.";
        if (value.OpacityAlpha == 0)
            footer.Text = "Rings are hidden at 100% transparency. Lower the slider to see them again.";
    }

    private sealed class Preview : Panel
    {
        public InfusionSettings Options;
        private int step;

        public Preview()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.FromArgb(8, 12, 21);
        }

        public void Cycle()
        {
            step = (step + 1) % 6;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Options == null || Width <= 0 || Height <= 0)
                return;

            Graphics g = e.Graphics;
            int cx = (int)(Width * (Options.Split ? .5 : .32));
            int cy = Height / 2;
            using (var field = new LinearGradientBrush(ClientRectangle, Color.FromArgb(26, 43, 63),
                Color.FromArgb(7, 10, 19), 58f))
                g.FillRectangle(field, ClientRectangle);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var grid = new Pen(Color.FromArgb(18, 144, 191, 238)))
            using (var border = new Pen(Color.FromArgb(46, 63, 84)))
            using (var mark = new Pen(Color.FromArgb(145, 173, 205), 1.5f))
            {
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
                for (int i = cx % 32; i < Width; i += 32)
                    g.DrawLine(grid, i, 0, i, Height);
                for (int i = cy % 32; i < Height; i += 32)
                    g.DrawLine(grid, 0, i, Width, i);
                g.DrawPolygon(mark, new[] { new Point(cx - 8, cy), new Point(cx, cy - 10),
                    new Point(cx + 8, cy), new Point(cx, cy + 10) });
                g.DrawLine(mark, cx - 16, cy, cx - 11, cy);
                g.DrawLine(mark, cx + 11, cy, cx + 16, cy);
                g.DrawLine(mark, cx, cy - 18, cx, cy - 13);
                g.DrawLine(mark, cx, cy + 13, cx, cy + 18);
            }
            TextRenderer.DrawText(g, "Preview", Font, new Point(11, 9), Muted);

            int ice = Options.IceMax, lightning = Options.LightningMax, fire = Options.FireMax;
            InfusionStacks[] samples = {
                new InfusionStacks(Math.Max(1, ice - 1), Math.Max(1, lightning - 1), fire),
                new InfusionStacks(ice, lightning, fire), new InfusionStacks(1, lightning, 1),
                new InfusionStacks(ice, 0, 0), new InfusionStacks(0, 1, 0), new InfusionStacks(0, 0, fire)
            };
            float scale = Options.Scale / 100f;
            float fitX = (Width - cx - 8) / (220 * scale + Options.Horizontal);
            float fitY = (cy - 10) / (150 * scale + Math.Abs(Options.Vertical));
            float unit = Math.Min(1, Math.Min((cy - 10) / 225f, Math.Min(fitX, fitY)));
            if (unit <= 0 || Options.OpacityAlpha == 0)
                return;
            if (Options.OpacityAlpha == 255)
            {
                InfusionRings.Draw(g, new PointF(cx, cy), unit, Options, samples[step]);
                return;
            }

            // Fade the complete artwork in one pass, just like the layered game window.
            using (var layer = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb))
            using (var blend = new ImageAttributes())
            {
                using (var graphics = Graphics.FromImage(layer))
                    InfusionRings.Draw(graphics, new PointF(cx, cy), unit, Options, samples[step]);
                blend.SetColorMatrix(new ColorMatrix { Matrix33 = Options.OpacityAlpha / 255f });
                g.DrawImage(layer, ClientRectangle, 0, 0, Width, Height, GraphicsUnit.Pixel, blend);
            }
        }
    }
}
