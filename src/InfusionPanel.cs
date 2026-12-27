using System;
using System.Collections.Generic;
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
    private readonly CheckBox enabled = new CheckBox { Text = "Show buff rings in PoE2" };
    private readonly CheckBox trackIce = Tracker("Ice", InfusionRings.Ice);
    private readonly CheckBox trackLightning = Tracker("Lightning", InfusionRings.Lightning);
    private readonly CheckBox trackFire = Tracker("Fire", InfusionRings.Fire);
    private readonly CheckBox trackFrenzy = Tracker("Frenzy Charges", InfusionRings.Frenzy);
    private readonly CheckBox trackSand = Tracker("Sand timer", InfusionRings.Sand);
    private readonly CheckBox split = new CheckBox { Text = "Split rings across both sides" };
    private readonly CheckBox hideEmpty = new CheckBox { Text = "Hide individual empty rings" };
    private readonly NumericUpDown ice = Picker("Ice stack limit", 1, 9, 1);
    private readonly NumericUpDown lightning = Picker("Lightning stack limit", 1, 9, 1);
    private readonly NumericUpDown fire = Picker("Fire stack limit", 1, 9, 1);
    private readonly NumericUpDown frenzy = Picker("Frenzy charge limit", 1, 9, 1);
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
    private readonly Button cycle;
    private readonly Label footer = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private bool restoring;

    public event Action LearnGloryRequested;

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
            Padding = new Padding(16, 6, 16, 4), MinimumSize = new Size(615, 355)
        };
        main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        main.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 278));
        main.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        main.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        enabled.Font = new Font("Segoe UI", 12, FontStyle.Bold);
        enabled.AutoSize = true;
        enabled.Anchor = AnchorStyles.Left;
        main.Controls.Add(enabled, 0, 0);
        var reset = ActionButton("Reset layout", delegate
        {
            var defaults = new InfusionSettings();
            var value = shop.Infusions.Copy();
            value.Scale = defaults.Scale;
            value.Horizontal = defaults.Horizontal;
            value.Vertical = defaults.Vertical;
            value.Transparency = defaults.Transparency;
            value.Split = defaults.Split;
            value.HideEmpty = defaults.HideEmpty;
            SetFields(value);
            SaveOptions(value);
        });
        preview.Dock = DockStyle.Fill;
        cycle = ActionButton("Cycle stacks", delegate { preview.Cycle(); });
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
            Dock = DockStyle.Fill, RowCount = 10, ColumnCount = 2, Padding = new Padding(14, 0, 0, 0)
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        // Allow the numeric pickers a little more height than the checkbox rows.
        for (int i = 0; i < fields.RowCount; i++)
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, i == 4 || i >= 8 ? 21 : 27));
        fields.Controls.Add(trackIce, 0, 0);
        fields.Controls.Add(ice, 1, 0);
        fields.Controls.Add(trackLightning, 0, 1);
        fields.Controls.Add(lightning, 1, 1);
        fields.Controls.Add(trackFire, 0, 2);
        fields.Controls.Add(fire, 1, 2);
        fields.Controls.Add(trackFrenzy, 0, 3);
        fields.Controls.Add(frenzy, 1, 3);
        fields.Controls.Add(trackSand, 0, 4);
        fields.SetColumnSpan(trackSand, 2);
        Field(fields, 5, "Size (%)", size, ForeColor);
        Field(fields, 6, "Horizontal offset", across, ForeColor);
        Field(fields, 7, "Vertical offset", down, ForeColor);
        // Keep the full checkbox text readable even in the shortest layout.
        split.Margin = hideEmpty.Margin = new Padding(3, 1, 3, 1);
        split.AutoSize = hideEmpty.AutoSize = true;
        split.Anchor = hideEmpty.Anchor = AnchorStyles.Left;
        fields.Controls.Add(split, 0, 8);
        fields.SetColumnSpan(split, 2);
        fields.Controls.Add(hideEmpty, 0, 9);
        fields.SetColumnSpan(hideEmpty, 2);
        main.Controls.Add(fields, 1, 1);
        var resources = ActionButton("Resources…", EditResources);
        resources.AccessibleDescription = "Configure Rage, Shroud, Tear Through Reality and Glory tracking";
        resources.Anchor = AnchorStyles.Right;
        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(footer, 0, 0);
        bottom.Controls.Add(resources, 1, 0);
        main.Controls.Add(bottom, 0, 2);
        main.SetColumnSpan(bottom, 2);
        Controls.Add(main);

        SetFields(shop.Infusions);
        foreach (var check in new[] { enabled, trackIce, trackLightning, trackFire, trackFrenzy, trackSand, split, hideEmpty })
            check.CheckedChanged += Changed;
        transparency.ValueChanged += Changed;
        transparency.MouseCaptureChanged += delegate
        {
            if (!transparency.Capture && transparency.Value != shop.Infusions.Transparency)
                Changed(transparency, EventArgs.Empty);
        };
        foreach (var field in new[] { ice, lightning, fire, frenzy, size, across, down })
            field.ValueChanged += Changed;
    }

    private static CheckBox Tracker(string name, Color color)
    {
        return new CheckBox {
            Text = name, AccessibleName = "Track " + name, ForeColor = color,
            AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 1, 3, 1)
        };
    }

    private static NumericUpDown Picker(string name, int minimum, int maximum, int step)
    {
        return new NumericUpDown
        {
            AccessibleName = name, Minimum = minimum, Maximum = maximum, Increment = step,
            Margin = new Padding(3, 1, 3, 1),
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
        trackIce.Checked = value.TrackIce;
        trackLightning.Checked = value.TrackLightning;
        trackFire.Checked = value.TrackFire;
        ice.Value = value.IceMax;
        lightning.Value = value.LightningMax;
        fire.Value = value.FireMax;
        trackFrenzy.Checked = value.TrackFrenzy;
        trackSand.Checked = value.TrackSand;
        frenzy.Value = value.FrenzyMax;
        restoring = false;
        ShowSample(value);
    }

    private void Changed(object sender, EventArgs args)
    {
        if (restoring)
            return;
        var value = shop.Infusions.Copy();
        value.Enabled = enabled.Checked;
        value.Split = split.Checked;
        value.HideEmpty = hideEmpty.Checked;
        value.TrackIce = trackIce.Checked;
        value.TrackLightning = trackLightning.Checked;
        value.TrackFire = trackFire.Checked;
        value.IceMax = (int)ice.Value;
        value.LightningMax = (int)lightning.Value;
        value.FireMax = (int)fire.Value;
        value.TrackFrenzy = trackFrenzy.Checked;
        value.TrackSand = trackSand.Checked;
        value.FrenzyMax = (int)frenzy.Value;
        value.Scale = (int)size.Value;
        value.Horizontal = (int)across.Value;
        value.Vertical = (int)down.Value;
        value.Transparency = transparency.Value;
        // Preview continuously while dragging, but write settings just once on release.
        if (sender == transparency && transparency.Capture)
        {
            ShowSample(value);
            return;
        }
        SaveOptions(value);
    }

    private void EditResources()
    {
        bool learn;
        using (var dialog = new ResourceOptionsDialog(shop.Infusions))
        {
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                return;
            var value = shop.Infusions.Copy();
            dialog.Apply(value);
            if (!SaveOptions(value))
                return;
            learn = dialog.LearnRequested;
        }
        if (learn && LearnGloryRequested != null)
            LearnGloryRequested();
    }

    internal bool SetGloryReference(string reference)
    {
        var value = shop.Infusions.Copy();
        value.GloryReference = reference;
        return SaveOptions(value);
    }

    private bool SaveOptions(InfusionSettings value)
    {
        InfusionSettings previous = shop.Infusions;
        shop.Infusions = value;
        if (!save())
        {
            shop.Infusions = previous;
            SetFields(previous);
            footer.Text = "Could not save your infusion settings. The previous values have been restored.";
            return false;
        }
        ShowSample(value);
        return true;
    }

    private void ShowSample(InfusionSettings value)
    {
        percentage.Text = value.Transparency + "%";
        ice.Enabled = value.TrackIce;
        lightning.Enabled = value.TrackLightning;
        fire.Enabled = value.TrackFire;
        frenzy.Enabled = value.TrackFrenzy;
        preview.SetOptions(value);
        cycle.Enabled = preview.CanCycle && value.OpacityAlpha > 0;
        footer.ForeColor = Muted;
        if (value.OpacityAlpha == 0)
            footer.Text = "Live HUD scanning is off at 100% transparency. Lower it to preview.";
        else if (!value.Enabled)
            footer.Text = "Live HUD scanning is off. You can still preview your selection.";
        else if (value.TrackGlory && !value.ReadGlory)
            footer.Text = (value.CanTrack ? "Other trackers are on." : "Live HUD scanning is off.") +
                " Learn the Glory icon in Resources.";
        else if (!value.CanTrack)
            footer.Text = "Live HUD scanning is off. Select a buff or open Resources.";
        else if (!value.ReadBuffRow)
            footer.Text = "While PoE2 is focused, only the selected resource areas are scanned.";
        else if (value.TrackRage || value.TrackShroud || value.TrackTear || value.ReadGlory)
            footer.Text = "While PoE2 is focused, the buff rows and selected resources are scanned.";
        else
            footer.Text = "While PoE2 is focused, the buff rows are scanned for selected buffs.";
    }

    internal sealed class ResourceOptionsDialog : Form
    {
        private readonly CheckBox rage = new CheckBox { AutoSize = true, Text = "Track Rage" };
        private readonly NumericUpDown maximum = Picker("Maximum Rage", 1, 200, 1);
        private readonly CheckBox shroud = new CheckBox { AutoSize = true, Text = "Track Shroud readiness" };
        private readonly ComboBox shroudSlot = SkillSlot("Shroud skill position");
        private readonly CheckBox tear = new CheckBox { AutoSize = true, Text = "Track Tear Through Reality charges" };
        private readonly ComboBox tearSlot = SkillSlot("Tear skill position");
        private readonly CheckBox glory = new CheckBox { AutoSize = true, Text = "Track Glory readiness" };
        private readonly ComboBox glorySlot = SkillSlot("Glory skill position");
        public bool LearnRequested { get; private set; }

        private static ComboBox SkillSlot(string name)
        {
            var slot = new ComboBox
            {
                AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList,
                Anchor = AnchorStyles.Left | AnchorStyles.Right, FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(12, 16, 24), ForeColor = Color.White
            };
            slot.Items.AddRange(new object[]
            {
                "Bottom row · 1st from left", "Bottom row · 2nd from left", "Bottom row · 3rd from left",
                "Bottom row · 4th from left", "Bottom row · 5th from left",
                "Upper row · left", "Upper row · middle", "Upper row · right"
            });
            return slot;
        }

        public ResourceOptionsDialog(InfusionSettings current)
        {
            Text = "Resources";
            BackColor = Surface;
            ForeColor = Color.FromArgb(240, 244, 252);
            Font = new Font("Segoe UI", 10F);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            AutoScroll = true;
            Load += delegate { MaximumSize = Screen.FromControl(this).WorkingArea.Size; };
            var layout = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2,
                Padding = new Padding(16)
            };
            int labelWidth = Math.Max(213, TextRenderer.MeasureText("Shroud skill position", Font).Width + 12);
            int slotWidth = 225;
            foreach (string name in tearSlot.Items)
                slotWidth = Math.Max(slotWidth, TextRenderer.MeasureText(name, Font).Width + SystemInformation.VerticalScrollBarWidth + 20);
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, labelWidth));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, slotWidth));

            rage.Checked = maximum.Enabled = current.TrackRage;
            maximum.Value = current.RageMax;
            rage.CheckedChanged += delegate { maximum.Enabled = rage.Checked; };
            layout.Controls.Add(rage, 0, 0);
            Field(layout, 1, "Maximum Rage", maximum, ForeColor);
            Hint(layout, 2, "Keep your Rage bar visible. Set the maximum to match your character.");

            shroud.Checked = shroudSlot.Enabled = current.TrackShroud;
            shroudSlot.SelectedIndex = current.ShroudSlot;
            shroud.CheckedChanged += delegate { shroudSlot.Enabled = shroud.Checked; };
            layout.Controls.Add(shroud, 0, 3);
            layout.SetColumnSpan(shroud, 2);
            Field(layout, 4, "Shroud skill position", shroudSlot, ForeColor);
            Hint(layout, 5, "SHROUD lights up beside your character when ready and disappears on cooldown. " +
                "Keep the skill visible. No calibration needed.");

            tear.Checked = tearSlot.Enabled = current.TrackTear;
            tearSlot.SelectedIndex = current.TearSlot;
            tear.CheckedChanged += delegate { tearSlot.Enabled = tear.Checked; };
            layout.Controls.Add(tear, 0, 6);
            layout.SetColumnSpan(tear, 2);
            Field(layout, 7, "Tear skill position", tearSlot, ForeColor);
            Hint(layout, 8, "TEAR shows 1 or 2 charges and disappears at zero. In split mode it appears on the left. Keep the skill visible.");

            glory.Checked = current.TrackGlory;
            layout.Controls.Add(glory, 0, 9);
            layout.SetColumnSpan(glory, 2);
            glorySlot.SelectedIndex = current.GlorySlot;
            Field(layout, 10, "Glory skill position", glorySlot, ForeColor);
            var status = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
            var learn = ActionButton("Learn ready icon", delegate
            {
                LearnRequested = true;
                DialogResult = DialogResult.OK;
            });
            layout.Controls.Add(status, 0, 11);
            layout.Controls.Add(learn, 1, 11);
            Hint(layout, 12, "When Glory is full, click Learn ready icon to save. Switch to PoE2 within 5 seconds " +
                "and keep the icon visible with your cursor off it.");

            EventHandler refresh = delegate
            {
                glorySlot.Enabled = learn.Enabled = glory.Checked;
                bool saved = glorySlot.SelectedIndex == current.GlorySlot && !String.IsNullOrWhiteSpace(current.GloryReference);
                status.Text = saved ? "Ready icon saved" : "Learn a full icon first";
                status.ForeColor = saved ? InfusionRings.Frenzy : Muted;
            };
            glorySlot.SelectedIndexChanged += refresh;
            glory.CheckedChanged += refresh;
            refresh(this, EventArgs.Empty);

            var ok = ActionButton("OK", delegate { DialogResult = DialogResult.OK; });
            var cancel = ActionButton("Cancel", delegate { DialogResult = DialogResult.Cancel; });
            AcceptButton = ok;
            CancelButton = cancel;
            var actions = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, WrapContents = false };
            actions.Controls.Add(ok);
            actions.Controls.Add(cancel);
            layout.Controls.Add(actions, 0, 13);
            layout.SetColumnSpan(actions, 2);
            Controls.Add(layout);
        }

        private static void Hint(TableLayoutPanel layout, int row, string text)
        {
            int width = (int)(layout.ColumnStyles[0].Width + layout.ColumnStyles[1].Width) - 8;
            var hint = new Label
            {
                Text = text, AutoSize = true, MaximumSize = new Size(width, 0), ForeColor = Muted,
                Margin = new Padding(3, 6, 3, 16)
            };
            layout.Controls.Add(hint, 0, row);
            layout.SetColumnSpan(hint, 2);
        }

        public void Apply(InfusionSettings value)
        {
            value.TrackRage = rage.Checked;
            value.RageMax = (int)maximum.Value;
            value.TrackShroud = shroud.Checked;
            value.ShroudSlot = shroudSlot.SelectedIndex;
            value.TrackTear = tear.Checked;
            value.TearSlot = tearSlot.SelectedIndex;
            value.TrackGlory = glory.Checked;
            if (value.GlorySlot != glorySlot.SelectedIndex)
                value.GloryReference = "";
            value.GlorySlot = glorySlot.SelectedIndex;
        }
    }

    private sealed class Preview : Panel
    {
        private InfusionSettings Options;
        private readonly List<InfusionStacks> samples = new List<InfusionStacks>();
        private int step;
        public bool CanCycle { get { return samples.Count > 1; } }

        public Preview()
        {
            DoubleBuffered = true;
            AccessibleName = "Buff preview";
            ResizeRedraw = true;
            BackColor = Color.FromArgb(8, 12, 21);
        }

        public void SetOptions(InfusionSettings value)
        {
            if (Options == null || Options.TrackIce != value.TrackIce || Options.TrackLightning != value.TrackLightning ||
                Options.TrackFire != value.TrackFire || Options.TrackFrenzy != value.TrackFrenzy || Options.TrackSand != value.TrackSand ||
                Options.TrackRage != value.TrackRage || Options.TrackGlory != value.TrackGlory ||
                Options.TrackShroud != value.TrackShroud || Options.TrackTear != value.TrackTear)
                step = 0;
            Options = value;
            int ice = value.TrackIce ? value.IceMax : 0;
            int lightning = value.TrackLightning ? value.LightningMax : 0;
            int fire = value.TrackFire ? value.FireMax : 0;
            int frenzy = value.TrackFrenzy ? value.FrenzyMax : 0;
            int rage = value.TrackRage ? value.RageMax : 0;
            int glory = value.TrackGlory ? 1 : 0;
            int shroud = value.TrackShroud ? 1 : 0;
            int tear = value.TrackTear ? 1 : 0;
            samples.Clear();
            AddSample(new InfusionStacks((ice + 1) / 2, (lightning + 1) / 2, (fire + 1) / 2,
                (frenzy + 1) / 2, (rage + 1) / 2, glory, value.TrackSand ? 16 : 0, shroud, tear));
            AddSample(new InfusionStacks(ice, lightning, fire, frenzy, rage, glory, value.TrackSand ? 5 : 0, shroud, 2 * tear));
            AddSample(new InfusionStacks(Math.Min(1, ice), Math.Min(1, lightning), Math.Min(1, fire), Math.Min(1, frenzy)));
            AddSample(new InfusionStacks(ice, 0, 0));
            AddSample(new InfusionStacks(0, lightning, 0));
            AddSample(new InfusionStacks(0, 0, fire));
            AddSample(new InfusionStacks(0, 0, 0, frenzy));
            if (value.TrackSand) AddSample(new InfusionStacks(0, 0, 0, sandSeconds: 3));
            AddSample(new InfusionStacks(0, 0, 0, 0, rage, glory));
            if (value.TrackShroud) AddSample(new InfusionStacks(0, 0, 0, shroud: 1));
            // With Tear alone there is no other sample to show the empty state.
            if (value.TrackTear && samples.Count == 2) samples.Add(InfusionStacks.Empty);
            if (step >= samples.Count) step = 0;
            Invalidate();
        }

        private void AddSample(InfusionStacks sample)
        {
            if (sample.HasActiveBuff(Options) && !samples.Contains(sample)) samples.Add(sample);
        }

        public void Cycle()
        {
            if (!CanCycle) return;
            step = (step + 1) % samples.Count;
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
            if (samples.Count == 0) return;

            // Measure the same bounds the game overlay uses, including all active bands and offsets.
            Rectangle bounds = InfusionRings.Bounds(new Size(3240, 1360), Options);
            float fitX = (Width - cx - 8f) / bounds.Right;
            if (bounds.Left < 0)
                fitX = Math.Min(fitX, (cx - 8f) / -bounds.Left);
            float fitY = (cy - 10f) / Math.Max(-bounds.Top, bounds.Bottom);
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
