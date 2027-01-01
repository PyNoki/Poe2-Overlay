using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

internal sealed class InfusionPanel : UserControl
{
    private static readonly Color Surface = DeskTheme.Surface;
    private static readonly Color Muted = DeskTheme.Muted;
    private readonly ShopSettings shop;
    private readonly Func<bool> save;
    private readonly CheckBox enabled = new DeskCheck { Text = "Show buff rings in PoE2" };
    private readonly CheckBox trackIce = Tracker("Ice", InfusionRings.Ice);
    private readonly CheckBox trackLightning = Tracker("Lightning", InfusionRings.Lightning);
    private readonly CheckBox trackFire = Tracker("Fire", InfusionRings.Fire);
    private readonly CheckBox trackFrenzy = Tracker("Frenzy Charges", InfusionRings.Frenzy);
    private readonly CheckBox trackSand = Tracker("Sand timer", InfusionRings.Sand);
    private readonly CheckBox split = new DeskCheck { Text = "Split rings across both sides" };
    private readonly CheckBox hideEmpty = new DeskCheck { Text = "Hide individual empty rings" };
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
        ForeColor = DeskTheme.Ink;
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
        resources.AccessibleDescription = "Configure tracking and badge colors for Shroud, Eclipse, Tear Through Reality, Glory, Rain and Rage";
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
        return new DeskCheck {
            Text = name, AccessibleName = "Track " + name, ForeColor = color,
            AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 1, 3, 1)
        };
    }

    private static NumericUpDown Picker(string name, int minimum, int maximum, int step)
    {
        return new DeskNumber
        {
            AccessibleName = name, Minimum = minimum, Maximum = maximum, Increment = step,
            Margin = new Padding(3, 1, 3, 1),
            Anchor = AnchorStyles.Left | AnchorStyles.Right, TextAlign = HorizontalAlignment.Center,
            BackColor = DeskTheme.Canvas, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle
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

    private static DeskButton ActionButton(string text, Action click)
    {
        var button = new DeskButton
        {
            Primary = text == "Resources…", Text = text, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, AutoSize = true,
            Padding = new Padding(7, 0, 7, 0), BackColor = DeskTheme.Raised
        };
        button.FlatAppearance.BorderColor = DeskTheme.Stroke;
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
        else if (value.TrackRage || value.TrackShroud || value.TrackEclipse || value.TrackTear || value.ReadGlory)
            footer.Text = "While PoE2 is focused, the buff rows and selected resources are scanned.";
        else
            footer.Text = "While PoE2 is focused, the buff rows are scanned for selected buffs.";
    }

    internal sealed class ResourceOptionsDialog : Form
    {
        private readonly CheckBox rage = new DeskCheck { AutoSize = true, Text = "Track Rage" };
        private readonly NumericUpDown maximum = Picker("Maximum Rage", 1, 200, 1);
        private readonly CheckBox shroud = new DeskCheck { AutoSize = true, Text = "Track Shroud readiness" };
        private readonly ComboBox shroudSlot = SkillSlot("Shroud skill position");
        private readonly CheckBox eclipse = new DeskCheck { AutoSize = true, Text = "Track Eclipse readiness" };
        private readonly ComboBox eclipseSlot = SkillSlot("Eclipse skill position");
        private readonly CheckBox rainOfBlades = new DeskCheck { AutoSize = true, Text = "Track Rain" };
        private readonly CheckBox tear = new DeskCheck { AutoSize = true, Text = "Track Tear Through Reality charges" };
        private readonly ComboBox tearSlot = SkillSlot("Tear skill position");
        private readonly CheckBox glory = new DeskCheck { AutoSize = true, Text = "Track Glory readiness" };
        private readonly ComboBox glorySlot = SkillSlot("Glory skill position");
        private readonly BadgeButton shroudColor, eclipseColor, tearColor, gloryColor, rainColor, rageColor;
        private readonly ToolTip tips = new ToolTip();
        private int[] palette = Array.ConvertAll(new[] { InfusionRings.Shroud, InfusionRings.Eclipse, InfusionRings.Tear,
            InfusionRings.Glory, InfusionRings.Rain, InfusionRings.Rage, DeskTheme.Accent, DeskTheme.Rose,
            InfusionRings.Ice, InfusionRings.Lightning, InfusionRings.Fire, InfusionRings.Frenzy }, ColorTranslator.ToWin32);
        public bool LearnRequested { get; private set; }

        private static ComboBox SkillSlot(string name)
        {
            var slot = new DeskCombo
            {
                AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList,
                Anchor = AnchorStyles.Left | AnchorStyles.Right, FlatStyle = FlatStyle.Flat,
                BackColor = DeskTheme.Canvas, ForeColor = Color.White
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
            ForeColor = DeskTheme.Ink;
            Font = new Font("Segoe UI", 10F);
            DeskTheme.Dark(this);
            Disposed += delegate { tips.Dispose(); };
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            var layout = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 4,
                Padding = new Padding(18, 15, 18, 8)
            };
            int labelWidth = Math.Max(264, TextRenderer.MeasureText(tear.Text, Font).Width + 44);
            int slotWidth = 225;
            foreach (string name in tearSlot.Items)
                slotWidth = Math.Max(slotWidth, TextRenderer.MeasureText(name, Font).Width + SystemInformation.VerticalScrollBarWidth + 26);
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, labelWidth));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, slotWidth));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Math.Max(128, Font.Height * 7)));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Math.Max(38, Font.Height * 2)));

            Section(layout, 0, "Skill bar");
            Section(layout, 0, "Badge color", 2);
            Hint(layout, 1, "Keep each skill visible in its selected slot. Click a badge to change its color.");
            Skill(layout, 2, shroud, shroudSlot, current.TrackShroud, current.ShroudSlot);
            shroudColor = Badge(layout, 2, "Shroud", current.ShroudColor, InfusionRings.Shroud);
            Skill(layout, 3, eclipse, eclipseSlot, current.TrackEclipse, current.EclipseSlot);
            eclipseColor = Badge(layout, 3, "Eclipse", current.EclipseColor, InfusionRings.Eclipse);
            Hint(layout, 4, "SHROUD and ECLIPSE appear beside your character only when ready.");
            Skill(layout, 5, tear, tearSlot, current.TrackTear, current.TearSlot);
            tearColor = Badge(layout, 5, "Tear", current.TearColor, InfusionRings.Tear);
            Hint(layout, 6, "TEAR shows 1 or 2 charges. Split mode moves it to the left.");
            Skill(layout, 7, glory, glorySlot, current.TrackGlory, current.GlorySlot);
            gloryColor = Badge(layout, 7, "Glory", current.GloryColor, InfusionRings.Glory);
            var status = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(27, 0, 3, 0) };
            var learn = ActionButton("Learn ready icon", delegate
            {
                LearnRequested = true;
                DialogResult = DialogResult.OK;
            });
            learn.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            layout.Controls.Add(status, 0, 8);
            layout.Controls.Add(learn, 1, 8);
            Hint(layout, 9, "At full Glory, click Learn ready icon. Return to PoE2 in 5 seconds with the cursor off the icon.");

            EventHandler refresh = delegate
            {
                learn.Enabled = glory.Checked;
                bool saved = glorySlot.SelectedIndex == current.GlorySlot && !String.IsNullOrWhiteSpace(current.GloryReference);
                status.Text = saved ? "Ready icon saved" : "Learn a full icon first";
                status.ForeColor = saved ? InfusionRings.Frenzy : Muted;
            };
            glorySlot.SelectedIndexChanged += refresh;
            glory.CheckedChanged += refresh;
            refresh(this, EventArgs.Empty);

            Section(layout, 10, "Buffs and resources");
            rainOfBlades.Checked = current.TrackRainOfBlades;
            rainOfBlades.Anchor = AnchorStyles.Left;
            layout.Controls.Add(rainOfBlades, 0, 11);
            layout.SetColumnSpan(rainOfBlades, 2);
            rainColor = Badge(layout, 11, "Rain", current.RainColor, InfusionRings.Rain);
            Hint(layout, 12, "RAIN shows the buff timer when readable.");

            rage.Checked = maximum.Enabled = current.TrackRage;
            maximum.Value = current.RageMax;
            rage.CheckedChanged += delegate { maximum.Enabled = rage.Checked; };
            rage.Anchor = AnchorStyles.Left;
            layout.Controls.Add(rage, 0, 13);
            var limits = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = Padding.Empty,
                Anchor = AnchorStyles.Left | AnchorStyles.Right };
            limits.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            limits.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Field(limits, 0, "Maximum Rage", maximum, ForeColor);
            layout.Controls.Add(limits, 1, 13);
            rageColor = Badge(layout, 13, "Rage", current.RageColor, InfusionRings.Rage);
            Hint(layout, 14, "Keep your Rage bar visible and set the maximum for your character.");

            // Keep the buttons outside the scrolling content on short displays.
            var viewport = new Panel { AutoScroll = true, Dock = DockStyle.Fill };
            DeskTheme.Dark(viewport);
            viewport.Controls.Add(layout);
            var ok = ActionButton("OK", delegate { DialogResult = DialogResult.OK; });
            var cancel = ActionButton("Cancel", delegate { DialogResult = DialogResult.Cancel; });
            ok.Primary = true;
            ok.MinimumSize = cancel.MinimumSize = new Size(90, 32);
            AcceptButton = ok;
            CancelButton = cancel;
            var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Bottom, WrapContents = false,
                FlowDirection = FlowDirection.RightToLeft, BackColor = DeskTheme.Rail, Padding = new Padding(0, 9, 18, 9) };
            actions.Controls.Add(cancel);
            actions.Controls.Add(ok);
            Controls.Add(viewport);
            Controls.Add(actions);
            ClientSize = new Size(layout.PreferredSize.Width, layout.PreferredSize.Height + actions.PreferredSize.Height);
            Load += delegate
            {
                Size available = Screen.FromControl(this).WorkingArea.Size;
                if (Height > available.Height) Width += SystemInformation.VerticalScrollBarWidth;
                MaximumSize = available;
            };
        }

        private static void Skill(TableLayoutPanel layout, int row, CheckBox check, ComboBox slot, bool track, int index)
        {
            check.Anchor = AnchorStyles.Left;
            check.Checked = slot.Enabled = track;
            slot.SelectedIndex = index;
            check.CheckedChanged += delegate { slot.Enabled = check.Checked; };
            layout.Controls.Add(check, 0, row);
            layout.Controls.Add(slot, 1, row);
        }

        private BadgeButton Badge(TableLayoutPanel layout, int row, string name, string hex, Color original)
        {
            var button = new BadgeButton(name, original);
            var reset = new DeskButton
            {
                Name = "Reset" + name + "Color", AccessibleName = "Reset " + name + " color",
                Glyph = "\uE777", Quiet = true, Size = new Size(31, 31), Anchor = AnchorStyles.None
            };
            tips.SetToolTip(reset, "Restore the default " + name + " color");
            button.ColorChanged += delegate
            {
                reset.Enabled = button.SavedColor != null;
                tips.SetToolTip(button, "Change " + name + " color  " + button.Hex);
            };
            button.SetColor(InfusionRings.BadgeColor(hex, original));
            reset.Click += delegate { button.SetColor(original); };
            button.Click += delegate
            {
                using (var picker = new ColorDialog { FullOpen = true, Color = button.Shade, CustomColors = palette })
                {
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    palette = picker.CustomColors;
                    button.SetColor(picker.Color);
                }
            };
            layout.Controls.Add(button, 2, row);
            layout.Controls.Add(reset, 3, row);
            return button;
        }

        // Draw the actual overlay badge so the tinted fill and white lettering
        // can be checked before saving, even when tracking is off.
        internal sealed class BadgeButton : Button
        {
            private readonly Color original;
            internal Color Shade { get; private set; }
            internal event EventHandler ColorChanged;
            internal string Hex { get { return "#" + (Shade.ToArgb() & 0xFFFFFF).ToString("X6"); } }
            internal string SavedColor { get { return Shade.ToArgb() == original.ToArgb() ? null : Hex; } }

            internal BadgeButton(string label, Color original)
            {
                this.original = original;
                Name = label + "Color";
                Text = label.ToUpperInvariant();
                AccessibleName = label + " badge color";
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                FlatStyle = FlatStyle.Flat;
                Anchor = AnchorStyles.Left | AnchorStyles.Right;
                Height = Math.Max(38, Font.Height * 2);
                Margin = new Padding(10, 1, 2, 1);
            }

            internal void SetColor(Color color)
            {
                Shade = color;
                AccessibleDescription = "Choose a color. Current value " + Hex;
                if (ColorChanged != null) ColorChanged(this, EventArgs.Empty);
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Surface);
                if ((Focused && ShowFocusCues) || ClientRectangle.Contains(PointToClient(Cursor.Position)))
                    DeskTheme.Box(g, ClientRectangle, 7, DeskTheme.Hover, DeskTheme.Accent);
                var state = g.Save();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(Width / 2f, Height / 2f);
                float scale = Math.Min((Width - 6) / 106f, (Height - 4) / 36f);
                g.ScaleTransform(scale, scale);
                InfusionRings.DrawMeter(g, 0, 0, Text, Shade, 1);
                g.Restore(state);
            }
        }

        private static void Section(TableLayoutPanel layout, int row, string title, int column = 0)
        {
            var heading = new Label { Text = title, AutoSize = true, ForeColor = DeskTheme.Accent,
                Font = new Font("Segoe UI Semibold", 12F), Margin = new Padding(column == 0 ? 3 : 20, row == 0 ? 0 : 8, 3, 5) };
            layout.Controls.Add(heading, column, row);
            layout.SetColumnSpan(heading, 2);
        }

        private static void Hint(TableLayoutPanel layout, int row, string text)
        {
            int width = 0;
            foreach (ColumnStyle column in layout.ColumnStyles) width += (int)column.Width;
            var hint = new Label
            {
                Text = text, AutoSize = true, MaximumSize = new Size(width - 8, 0), ForeColor = Muted,
                Margin = new Padding(3, 2, 3, 11)
            };
            layout.Controls.Add(hint, 0, row);
            layout.SetColumnSpan(hint, layout.ColumnCount);
        }

        public void Apply(InfusionSettings value)
        {
            value.ShroudColor = shroudColor.SavedColor;
            value.EclipseColor = eclipseColor.SavedColor;
            value.TearColor = tearColor.SavedColor;
            value.GloryColor = gloryColor.SavedColor;
            value.RainColor = rainColor.SavedColor;
            value.RageColor = rageColor.SavedColor;
            value.TrackRage = rage.Checked;
            value.RageMax = (int)maximum.Value;
            value.TrackShroud = shroud.Checked;
            value.ShroudSlot = shroudSlot.SelectedIndex;
            value.TrackEclipse = eclipse.Checked;
            value.EclipseSlot = eclipseSlot.SelectedIndex;
            value.TrackRainOfBlades = rainOfBlades.Checked;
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
                Options.TrackShroud != value.TrackShroud || Options.TrackTear != value.TrackTear ||
                Options.TrackEclipse != value.TrackEclipse || Options.TrackRainOfBlades != value.TrackRainOfBlades)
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
            int eclipse = value.TrackEclipse ? 1 : 0;
            samples.Clear();
            AddSample(new InfusionStacks((ice + 1) / 2, (lightning + 1) / 2, (fire + 1) / 2,
                (frenzy + 1) / 2, (rage + 1) / 2, glory, value.TrackSand ? 16 : 0, shroud, tear,
                eclipse, value.TrackRainOfBlades ? 14 : 0));
            AddSample(new InfusionStacks(ice, lightning, fire, frenzy, rage, glory, value.TrackSand ? 5 : 0,
                shroud, 2 * tear, eclipse, value.TrackRainOfBlades ? 3 : 0));
            AddSample(new InfusionStacks(Math.Min(1, ice), Math.Min(1, lightning), Math.Min(1, fire), Math.Min(1, frenzy)));
            AddSample(new InfusionStacks(ice, 0, 0));
            AddSample(new InfusionStacks(0, lightning, 0));
            AddSample(new InfusionStacks(0, 0, fire));
            AddSample(new InfusionStacks(0, 0, 0, frenzy));
            if (value.TrackSand) AddSample(new InfusionStacks(0, 0, 0, sandSeconds: 3));
            AddSample(new InfusionStacks(0, 0, 0, 0, rage, glory));
            if (value.TrackShroud) AddSample(new InfusionStacks(0, 0, 0, shroud: 1));
            if (value.TrackEclipse) AddSample(new InfusionStacks(0, 0, 0, eclipse: 1));
            if (value.TrackRainOfBlades) AddSample(new InfusionStacks(0, 0, 0, rainOfBladesSeconds: -1));
            if (value.TrackTear || value.TrackEclipse || value.TrackRainOfBlades)
                samples.Add(InfusionStacks.Empty);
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
            using (var field = new LinearGradientBrush(ClientRectangle, Color.FromArgb(45, 32, 69),
                DeskTheme.Canvas, 58f))
                g.FillRectangle(field, ClientRectangle);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var grid = new Pen(Color.FromArgb(18, 199, 180, 241)))
            using (var border = new Pen(DeskTheme.Stroke))
            using (var mark = new Pen(DeskTheme.Muted, 1.5f))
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
            if (samples.Count == 0 || samples[step] == InfusionStacks.Empty) return;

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
