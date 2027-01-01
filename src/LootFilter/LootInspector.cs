using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

internal sealed class LootInspector : UserControl
{
    internal static readonly Size MinimumLogicalSize = new Size(366, 340);
    internal event Action<Action<LootRule>> ApplyEdit;
    internal event Action<int> TierChanged;
    internal event Action<LootRule> PreviewRequested;
    internal event Action BrowseRequested, SavePresetRequested;
    internal event Action<string> EditPresetRequested;
    internal Func<string, string> PresetName;
    internal LootRule OtherRarityRule;

    private readonly string root;
    private readonly Panel page = new Panel { Dock = DockStyle.Top };
    private readonly DropPreview preview = new DropPreview();
    private readonly Label appearance = LootTheme.Label("Presets", 10, true);
    private readonly Button editPreset = LootTheme.Button("");
    private readonly Button browse = LootTheme.Button("Browse all…"), savePreset = LootTheme.Button("+ Save preset");
    private readonly Button[] presets = new Button[4], swatches = new Button[3];
    private readonly Button[] currencies = { LootTheme.Sample("Divine"), LootTheme.Sample("Exalted"), LootTheme.Sample("Chaos") };
    private readonly Label sizeLabel = LootTheme.Label("Size");
    private readonly NumericUpDown fontSize = Number("Label size", 1, 45);
    private readonly Label beamLabel = LootTheme.Label("Beam");
    private readonly Label iconLabel = LootTheme.Label("Map icon");
    private readonly Label colorLabel = LootTheme.Label("Icon color");
    private readonly ComboBox beam = LootTheme.Picker(), icon = LootTheme.Picker(), iconColor = LootTheme.Picker();
    private readonly Label audio = LootTheme.Label("Alert", 10, true);
    private readonly CheckBox mute = new DeskCheck { Text = "Mute drop sound", AutoSize = true };
    private readonly ComboBox sound = LootTheme.Picker();
    private readonly Button replay = LootTheme.Button("Play");
    private readonly Button import = LootTheme.Button("Import MP3…");
    private readonly Label volumeLabel = LootTheme.Label("Volume");
    private readonly NumericUpDown volume = Number("Alert volume", 0, 300);
    private readonly Label conditions = LootTheme.Label("Conditions", 10, true);
    private readonly Label stackLabel = LootTheme.Label("Stack");
    private readonly Label variantLabel = LootTheme.Label("Variants", 9, true);
    private readonly CheckBox[] variants = new CheckBox[3];
    private readonly CheckBox[] rarities = new CheckBox[3];
    private readonly ComboBox[] rarityTiers = new ComboBox[3];
    private readonly Label[] levelLabels = new Label[3];
    private readonly NumericUpDown[] rarityLevels = new NumericUpDown[3];
    private readonly Button[] resetLevels = new Button[3];
    private readonly ComboBox tier = LootTheme.Picker();
    private readonly Label exceptionLabel = LootTheme.Label("OR show", 9, true);
    private readonly ComboBox exceptionTier = LootTheme.Picker();
    private readonly ComboBox exceptionLevel = LootTheme.Picker();
    private readonly CheckBox protectUniques = new DeskCheck { Text = "Protect uniques",
        AccessibleName = "Protect uniques", Checked = true, AutoSize = true, Cursor = Cursors.Hand };
    private readonly ComboBox threshold = LootTheme.Picker();
    private readonly Label minimumLabel = LootTheme.Label("");
    private readonly NumericUpDown minimum = Number("Minimum stack", 1, 5000);
    private readonly ToolTip tips = new ToolTip();
    private bool syncing, styleOnly, includeEffects = true;
    private float scale = 1;
    private FilterEntry item;
    private LootRule current;
    private int count;

    internal bool Picking
    {
        get { return beam.DroppedDown || icon.DroppedDown || iconColor.DroppedDown ||
            sound.DroppedDown || Array.Exists(rarityTiers, box => box.DroppedDown) ||
            threshold.DroppedDown || tier.DroppedDown || exceptionTier.DroppedDown || exceptionLevel.DroppedDown; }
    }

    internal LootInspector(string filterRoot)
    {
        root = filterRoot;
        AutoScaleMode = AutoScaleMode.None;
        AutoScroll = true;
        DeskTheme.Dark(this);
        Font = new Font("Segoe UI", 9f);
        BackColor = LootTheme.Panel;
        ForeColor = LootTheme.Text;
        page.Controls.AddRange(new Control[] { preview, appearance, editPreset, browse, savePreset, sizeLabel, fontSize, beamLabel,
            beam, iconLabel, icon, colorLabel, iconColor, audio, mute, sound, replay, import, volumeLabel, volume, conditions,
            tier, stackLabel, threshold, minimumLabel, minimum, exceptionLabel, exceptionTier, exceptionLevel, protectUniques, variantLabel });
        int order = currencies.Length + presets.Length + swatches.Length;
        foreach (Control control in page.Controls)
        {
            control.TabIndex = order++;
            var label = control as Label;
            if (label == null) continue;
            label.AutoSize = false;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.ForeColor = label.Font.SizeInPoints >= 10 ? LootTheme.Text : LootTheme.Muted;
        }
        browse.ForeColor = LootTheme.Accent;
        savePreset.ForeColor = LootTheme.Accent;
        editPreset.AutoEllipsis = true;
        editPreset.ForeColor = LootTheme.Mint;
        editPreset.Click += delegate {
            if (EditPresetRequested != null) EditPresetRequested(current.PresetId);
        };
        browse.Click += delegate { if (BrowseRequested != null) BrowseRequested(); };
        savePreset.Click += delegate { if (SavePresetRequested != null) SavePresetRequested(); };
        tips.SetToolTip(browse, "Choose a style or open My presets to edit a saved preset. Applying a style switches to Show.");
        tips.SetToolTip(savePreset, "Save the previewed style for use in any profile. Keeps item conditions separate.");
        for (int i = 0; i < currencies.Length; i++)
        {
            var button = currencies[i];
            button.TabIndex = i;
            button.Click += delegate
            {
                if (button.Tag != null) ApplyPreset((LootPreset)button.Tag);
            };
            page.Controls.Add(button);
        }
        volume.Increment = 10;
        for (int i = 0; i < presets.Length; i++) Preset(i, LootPreset.Colors[i]);
        Swatch(0, "Text", r => r.TextColor, (r, color) => r.TextColor = color);
        Swatch(1, "Border", r => r.BorderColor, (r, color) => r.BorderColor = color);
        Swatch(2, "Fill", r => r.BackgroundColor, (r, color) => r.BackgroundColor = color);
        fontSize.ValueChanged += delegate
        {
            int size = (int)fontSize.Value;
            Edit(r => r.FontSize = size);
        };
        Options(beam, "Beam color", LootRules.Colors, (r, value) => r.Beam = value);
        Options(icon, "Map icon", LootRules.Shapes, (r, value) => r.Icon = value);
        Options(iconColor, "Map icon color", LootRules.Colors, (r, value) => r.IconColor = value);
        sound.AccessibleName = "Alert sound";
        sound.Items.Add("No alert");
        for (int i = 1; i <= 16; i++) sound.Items.Add("Alert " + i);
        sound.Items.Add("Import MP3 or WAV…");
        sound.SelectedIndexChanged += ChangeSound;
        replay.Name = "ReplayAlert";
        replay.ForeColor = LootTheme.Accent;
        replay.Click += delegate { PreviewSound(); };
        import.ForeColor = LootTheme.Accent;
        import.AccessibleName = "Import MP3 or WAV";
        import.Click += delegate { sound.SelectedIndex = 17; };
        tips.SetToolTip(import, "Copy a local MP3 or WAV into the PoE2 filter folder and preview it.");
        tips.SetToolTip(replay, "Replay this alert at the selected volume. Numbered previews come from FilterBlade.");
        mute.CheckedChanged += delegate
        {
            bool muted = mute.Checked;
            Edit(r => r.Mute = muted);
        };
        volume.ValueChanged += delegate
        {
            if (syncing) return;
            int level = (int)volume.Value;
            Edit(r => r.Volume = level);
            PreviewSound();
        };
        tips.SetToolTip(mute, "Mute the normal item drop sound. The selected alert can still play.");
        tips.SetToolTip(volume, "Alert volume from 0 to 300.");
        for (int i = 0; i < variants.Length; i++)
        {
            string name = ((LootVariant)(1 << i)).ToString();
            var check = variants[i] = new DeskCheck {
                Text = name, AccessibleName = name + " variant", TabIndex = order++,
                Cursor = Cursors.Hand, AutoSize = false, Height = 20,
                ForeColor = i == 0 ? LootTheme.Text : i == 1 ? LootTheme.Mint : LootTheme.Gold
            };
            check.CheckedChanged += ChangeVariants;
            page.Controls.Add(check);
        }
        for (int i = 0; i < rarities.Length; i++) AddRarity(i, order++);
        tier.AccessibleName = "Gear tier rule";
        tier.Items.AddRange(new[] { "All tiers", "Hide below T2", "Hide below T3", "Hide below T4", "Hide below T5" });
        tips.SetToolTip(tier, "Set one cutoff for the checked rarities. A drop below either the tier or item level stays hidden. Untiered drops are below T2.");
        tier.SelectedIndexChanged += delegate
        {
            if (syncing || tier.SelectedIndex < 0 || tier.SelectedIndex > 4 || item == null || !item.Gear || TierChanged == null) return;
            TierChanged(tier.SelectedIndex == 0 ? 0 : tier.SelectedIndex + 1);
        };
        exceptionTier.AccessibleName = "Always show tier";
        exceptionTier.Items.AddRange(new[] { "Off", "T2+", "T3+", "T4+", "T5+" });
        exceptionTier.SelectedIndexChanged += delegate
        {
            if (syncing || exceptionTier.SelectedIndex < 0 || item == null || !item.Gear) return;
            int cutoff = exceptionTier.SelectedIndex == 0 ? 0 : exceptionTier.SelectedIndex + 1;
            Edit(r => r.AlwaysShowTier = cutoff, false);
        };
        exceptionLevel.AccessibleName = "Tier exception item level";
        exceptionLevel.Items.AddRange(new[] { "Any ilvl", "Quiet below", "Min ilvl" });
        exceptionLevel.AccessibleDescription = "Any ilvl shows qualifying tiers at every level.\n" +
            "Quiet below shows a plain label without alerts or effects below the minimum.\n" +
            "Min ilvl requires the tier exception to meet the minimum item level for its rarity.";
        tips.SetToolTip(exceptionLevel, exceptionLevel.AccessibleDescription);
        exceptionLevel.SelectedIndexChanged += delegate {
            if (syncing || exceptionLevel.SelectedIndex < 0 || item == null || !item.Gear) return;
            int choice = exceptionLevel.SelectedIndex;
            Edit(r => {
                r.QuietBelowLevel = choice == 1;
                r.TierRequiresLevel = choice == 2;
            }, false);
        };
        foreach (Control control in new Control[] { exceptionLabel, exceptionTier })
            tips.SetToolTip(control, "Show this tier and higher for non-uniques, even for unchecked variants and rarities. " +
                "Use the adjacent menu to choose how minimum item levels apply.");
        tips.SetToolTip(protectUniques, "Leave uniques to the base filter, or uncheck to include them in Hide. A separate rule on the Uniques tab always takes priority.");
        protectUniques.CheckStateChanged += delegate {
            if (syncing || item == null || !item.Gear) return;
            bool protect = protectUniques.Checked;
            Edit(r => r.ProtectUniques = protect, false);
        };
        threshold.AccessibleName = "Stack comparison";
        threshold.Items.AddRange(new[] { "At least", "Below" });
        threshold.SelectedIndexChanged += delegate
        {
            bool below = threshold.SelectedIndex == 1;
            Edit(r =>
            {
                r.BelowStack = below;
                if (r.BelowStack) r.MinStack = Math.Max(2, r.MinStack);
            }, false);
        };
        minimum.ValueChanged += delegate
        {
            bool gear = item != null && item.Gear;
            int value = (int)minimum.Value;
            Edit(r =>
            {
                if (gear) r.MinLevel = value;
                else r.MinStack = r.BelowStack ? Math.Max(2, value) : value;
            }, false);
        };
        page.Paint += delegate(object sender, PaintEventArgs e)
        {
            if (item == null) return;
            bool hasConditions = item.Gear || item.Stackable;
            using (var line = new Pen(LootTheme.Edge))
            {
                int offset = StyleOffset;
                if (hasConditions) e.Graphics.DrawLine(line, Px(14), Px(140 + offset), page.Width - Px(14), Px(140 + offset));
                int y = Px(357 + offset);
                e.Graphics.DrawLine(line, Px(14), y, page.Width - Px(14), y);
            }
        };
        page.Resize += delegate { Arrange(); };
        Controls.Add(page);
        Inspect(null, null, 0);
    }

    private static NumericUpDown Number(string name, int min, int max)
    {
        return new DeskNumber { AccessibleName = name, Minimum = min, Maximum = max, Value = min,
            TextAlign = HorizontalAlignment.Center };
    }

    private void AddRarity(int index, int order)
    {
        string name = LootRule.GearRarities[index];
        var check = rarities[index] = new DeskCheck {
            Text = name, AccessibleName = "Include " + name, TabIndex = order * 4,
            Cursor = Cursors.Hand, AutoSize = false, Height = 19,
            ForeColor = index == 0 ? LootTheme.Text : index == 1 ? Color.FromArgb(158, 179, 255) : LootTheme.Gold
        };
        var box = rarityTiers[index] = LootTheme.Picker();
        box.AccessibleName = name + " tier rule";
        box.TabIndex = order * 4 + 1;
        box.Items.AddRange(new[] { "Use base", "Hide", "All tiers", "T2+", "T3+", "T4+", "T5+" });
        check.CheckedChanged += delegate
        {
            if (!syncing) ChangeRarity(index, check.Checked ? LootRule.AllTiers : LootRule.Excluded);
        };
        box.SelectedIndexChanged += delegate
        {
            if (!syncing && box.SelectedIndex >= 0) ChangeRarity(index, box.SelectedIndex - 1);
        };
        tips.SetToolTip(box, "Choose the lowest tier for " + name + " items. T2+ or higher excludes untiered drops. Use base leaves this rarity unchanged.");
        var label = levelLabels[index] = LootTheme.Label("ilvl");
        label.AutoSize = false;
        label.TextAlign = ContentAlignment.MiddleLeft;
        var level = rarityLevels[index] = Number(name + " minimum item level", 1, 100);
        level.TabIndex = order * 4 + 2;
        level.ValueChanged += delegate {
            if (syncing || item == null || !item.Gear) return;
            int value = (int)level.Value;
            Edit(r => r.SetRarityLevel(index, value), false);
        };
        var reset = resetLevels[index] = LootTheme.Button("↺");
        reset.Font = new Font("Segoe UI Symbol", 11f);
        reset.TabIndex = order * 4 + 3;
        reset.AccessibleName = "Reset " + name + " minimum item level";
        reset.ForeColor = LootTheme.Mint;
        reset.Click += delegate { Edit(r => r.SetRarityLevel(index, 0), false); };
        tips.SetToolTip(reset, "Use the default item level for " + name + " again.");
        page.Controls.AddRange(new Control[] { check, box, label, level, reset });
    }

    private void ChangeVariants(object sender, EventArgs args)
    {
        if (syncing || item == null || !item.Gear) return;
        var mask = LootVariant.Unknown;
        for (int i = 0; i < variants.Length; i++)
            if (variants[i].Checked) mask |= (LootVariant)(1 << i);
        if (mask == LootVariant.Unknown)
        {
            var last = (CheckBox)sender;
            syncing = true;
            try { last.Checked = true; }
            finally { syncing = false; }
            tips.Show("Keep at least one variant checked. To hide all three, check all three and choose Hide.", last, 2500);
            return;
        }
        Edit(r => r.Variants = mask, false);
    }

    internal void MarkMixedProtection()
    {
        syncing = true;
        try
        {
            protectUniques.CheckState = CheckState.Indeterminate;
            protectUniques.ForeColor = LootTheme.Muted;
        }
        finally { syncing = false; }
    }

    private void ShowVariants(bool gear)
    {
        variantLabel.Visible = gear;
        for (int i = 0; i < variants.Length; i++)
        {
            variants[i].Visible = gear;
            if (gear) variants[i].Checked = (current.Variants & (LootVariant)(1 << i)) != 0;
        }
        if (!gear) return;
        int extra = LootGear.ExceptionalSockets(item);
        string sockets = count > 1 ? " or an extra socket on supported bases" :
            extra == 0 ? " (quality only for this base)" : " or " + extra + "+ sockets";
        string scope = current.Hidden ? "Hide targets checked variants. Others follow the base filter." :
            "Show hides unchecked variants for the selected rarities.";
        if (current.AlwaysShowTier > 0)
            scope += current.TierRequiresLevel ? " OR show takes priority when the item meets its minimum level." :
                " OR show takes priority.";
        tips.SetToolTip(variantLabel, "All checked variants share the same style. " + scope);
        tips.SetToolTip(variants[0], "0% quality, unless Exceptional. Plain can be Normal, Magic or Rare.\n" + scope);
        tips.SetToolTip(variants[1], "1–20% quality, unless Exceptional.\n" + scope);
        tips.SetToolTip(variants[2], "21%+ quality" + sockets + ".\n" + scope);
    }

    private void ChangeRarity(int index, int value)
    {
        if (item == null || !item.Gear) return;
        if (value <= 0 && !current.CanExclude(index))
        {
            Inspect(item, current, count);
            tips.Show("Keep at least one rarity checked. Use base resets the whole rule.", rarities[index], 2500);
            return;
        }
        Edit(r => r.SetRarityTier(index, value), false);
    }

    private void Options(ComboBox box, string name, string[] values, Action<LootRule, string> set)
    {
        box.AccessibleName = name;
        if (box == beam || box == icon) box.Items.Add("None");
        box.Items.AddRange(values);
        box.SelectedIndexChanged += delegate
        {
            string choice = (string)box.SelectedItem;
            if (choice != null) Edit(r => set(r, choice));
        };
    }

    internal void SetCurrencyPresets(Dictionary<string, LootRule> samples)
    {
        // If the base has no exact example, use a complete local style.
        CurrencyPreset(currencies[0], samples, new LootRule { FontSize = 45, TextColor = "#FF0000",
            BorderColor = "#FF0000", BackgroundColor = "#FFFFFF", Icon = "Star", IconColor = "Red",
            Beam = "Red", Sound = 6, Volume = 300 });
        CurrencyPreset(currencies[1], samples, new LootRule { FontSize = 44, TextColor = "#FFDF85",
            BorderColor = "#FFBE4C", BackgroundColor = "#492809", Icon = "Diamond", IconColor = "Yellow",
            Beam = "Yellow", Sound = 2, Volume = 220 });
        CurrencyPreset(currencies[2], samples, new LootRule { FontSize = 40, TextColor = "#F5D9FF",
            BorderColor = "#E5A2FF", BackgroundColor = "#421C51", Icon = "Circle", IconColor = "Purple",
            Beam = "Purple", Sound = 1, Volume = 150 });
    }

    private void CurrencyPreset(Button button, Dictionary<string, LootRule> samples, LootRule fallback)
    {
        LootRule style;
        string orb = button.Text + " Orb";
        bool sampled = samples.TryGetValue(orb, out style);
        if (!sampled) style = fallback;
        LootTheme.StyleButton(button, style);
        button.Tag = LootPreset.Capture(button.Text, style, true);
        tips.SetToolTip(button, "Copy the " + orb + " label, beam, map icon and sound" +
            (sampled ? " from the base filter." : " from the built-in preset.") + " Keeps your conditions.");
    }

    internal LootStyle CurrentStyle
    {
        get { return current.Copy(); }
    }

    // A separate inspector edits only its private copy. Reuse the same sound
    // player and cancel outstanding auditions when the dialog closes.
    internal LootInspector CreatePresetEditor(LootPreset preset)
    {
        var editor = new LootInspector(root) {
            styleOnly = true, item = new FilterEntry { Name = item == null ? preset.Name : item.DropName }
        };
        editor.PreviewRequested += rule => { if (PreviewRequested != null) PreviewRequested(rule); };
        editor.Disposed += delegate { if (PreviewRequested != null) PreviewRequested(null); };
        editor.LoadStyle(preset.Style, preset.Effects);
        return editor;
    }

    internal void LoadStyle(LootStyle source, bool effects)
    {
        includeEffects = effects;
        var copy = new LootRule();
        source.CopyTo(copy, true);
        Inspect(item, copy, 1);
        if (!effects && PreviewRequested != null) PreviewRequested(null);
    }

    internal void ApplyPreset(LootPreset preset)
    {
        Edit(preset.ApplyTo);
        if (preset.Effects) PreviewSound();
    }

    private void Preset(int index, LootPreset preset)
    {
        var button = presets[index] = LootTheme.Sample(preset.Name);
        button.TabIndex = index + currencies.Length;
        LootTheme.StyleButton(button, preset.Style);
        tips.SetToolTip(button, "Change the label colors and size only.");
        button.Click += delegate { ApplyPreset(preset); };
        page.Controls.Add(button);
    }

    private void Swatch(int index, string name, Func<LootStyle, string> get, Action<LootRule, string> set)
    {
        // The Windows picker has 16 custom slots. Seed them with the additional
        // palettes and keep the user's replacements while the editor is open.
        var colors = new int[Math.Min(16, LootPreset.Colors.Length - presets.Length)];
        for (int i = 0; i < colors.Length; i++)
            colors[i] = ColorTranslator.ToWin32(ColorTranslator.FromHtml(get(LootPreset.Colors[i + presets.Length].Style)));
        var button = swatches[index] = LootTheme.Sample(name);
        button.TabIndex = index + currencies.Length + presets.Length;
        button.AccessibleName = name + " color";
        button.TextImageRelation = TextImageRelation.ImageBeforeText;
        button.Click += delegate
        {
            using (var picker = new ColorDialog { FullOpen = true, Color = (Color)button.Tag, CustomColors = colors })
                if (picker.ShowDialog(this) == DialogResult.OK)
                {
                    colors = picker.CustomColors;
                    string hex = "#" + (picker.Color.ToArgb() & 0xFFFFFF).ToString("X6");
                    Edit(r => set(r, hex));
                }
        };
        page.Controls.Add(button);
    }

    private void ShowColor(Button button, string hex)
    {
        Color color = ColorTranslator.FromHtml(hex);
        int side = Px(13);
        if (color.Equals(button.Tag) && button.Image.Width == side) return;
        button.Tag = color;
        tips.SetToolTip(button, button.AccessibleName + "  " + hex);
        var chip = new Bitmap(side, side);
        using (var g = Graphics.FromImage(chip))
        {
            g.Clear(color);
            g.DrawRectangle(Pens.LightGray, 0, 0, side - 1, side - 1);
        }
        var previous = button.Image;
        button.Image = chip;
        if (previous != null) previous.Dispose();
    }

    // Inspect also runs synchronously if the editor refreshes a selection during ApplyEdit.
    internal void Inspect(FilterEntry entry, LootRule rule, int selectionCount, bool baseSample = false)
    {
        syncing = true;
        try
        {
            if (entry != item && PreviewRequested != null) PreviewRequested(null);
            item = entry;
            count = selectionCount;
            current = rule == null ? new LootRule() : rule.Copy();
            bool gear = item != null && item.Gear, stack = item != null && item.Stackable;
            var sample = current;
            if (!includeEffects)
            {
                sample = new LootRule();
                current.CopyTo(sample, false);
            }
            preview.UpdateSample(item, sample, rule == null, count, baseSample, styleOnly ?
                (includeEffects ? "Preset preview" : "Label only  ·  Items keep their effects and sounds") : null, OtherRarityRule);
            tips.SetToolTip(preview, preview.AccessibleName);
            foreach (Control control in page.Controls)
                if (control != preview) control.Visible = item != null;
            appearance.Text = rule == null || baseSample || rule.Hidden ? "Presets → Show" : "Presets";
            string linked = count == 1 && !String.IsNullOrEmpty(current.PresetId) && PresetName != null ?
                PresetName(current.PresetId) : null;
            editPreset.Visible = linked != null;
            appearance.Visible = item != null && !styleOnly && linked == null;
            if (linked != null)
            {
                editPreset.Text = "Edit · " + linked;
                editPreset.AccessibleName = "Edit " + linked;
                tips.SetToolTip(editPreset, "Edit “" + linked + "” for all linked items. Changing this item's style directly unlinks it.");
            }
            if (styleOnly)
            {
                browse.Visible = savePreset.Visible = false;
                foreach (var b in presets) b.Visible = false;
                foreach (var b in currencies) b.Visible = false;
                beam.Enabled = icon.Enabled = mute.Enabled = sound.Enabled = import.Enabled = includeEffects;
            }
            ShowColor(swatches[0], current.TextColor);
            ShowColor(swatches[1], current.BorderColor);
            ShowColor(swatches[2], current.BackgroundColor);
            fontSize.Value = current.FontSize;
            beam.SelectedItem = current.Beam;
            icon.SelectedItem = current.Icon;
            iconColor.SelectedItem = current.IconColor;
            iconColor.Enabled = item != null && includeEffects && current.Icon != "None";
            bool custom = !String.IsNullOrEmpty(current.CustomSound);
            if (sound.Items.Count > 18 && !Equals(sound.Items[18], current.CustomSound)) sound.Items.RemoveAt(18);
            if (custom && sound.Items.Count == 18) sound.Items.Add(current.CustomSound);
            sound.SelectedIndex = custom ? 18 : current.Sound;
            tips.SetToolTip(sound, custom ? current.CustomSound : "Choose a game alert or copy an MP3 or WAV into the PoE2 filter folder.");
            volume.Value = current.Volume;
            volume.Enabled = item != null && includeEffects && (custom || current.Sound > 0);
            replay.Enabled = volume.Enabled && current.Volume > 0;
            mute.Checked = current.Mute;
            ShowVariants(gear);
            tier.Visible = gear;
            exceptionTier.Visible = exceptionLabel.Visible = protectUniques.Visible = gear;
            bool hasException = gear && current.AlwaysShowTier != 0;
            exceptionLevel.Visible = hasException;
            exceptionLevel.SelectedIndex = current.TierRequiresLevel ? 2 : current.QuietBelowLevel ? 1 : 0;
            protectUniques.CheckState = current.ProtectUniques ? CheckState.Checked : CheckState.Unchecked;
            protectUniques.ForeColor = current.ProtectUniques ? LootTheme.Gold : LootTheme.Rose;
            exceptionTier.SelectedIndex = current.AlwaysShowTier == 0 ? 0 : current.AlwaysShowTier - 1;
            exceptionLabel.ForeColor = exceptionTier.ForeColor = current.AlwaysShowTier == 0 ? LootTheme.Muted : LootTheme.Mint;
            int common = current.CommonTier();
            if (common == 0 && tier.Items.Count == 5) tier.Items.Add("Per rarity");
            if (common != 0 && tier.Items.Count > 5) tier.Items.RemoveAt(5);
            tier.SelectedIndex = common == 0 ? 5 : common - 1;
            for (int i = 0; i < rarities.Length; i++)
            {
                rarities[i].Visible = rarityTiers[i].Visible = levelLabels[i].Visible =
                    rarityLevels[i].Visible = resetLevels[i].Visible = gear;
                if (!gear) continue;
                int value = current.TierFor(i);
                rarities[i].Checked = value > 0;
                string excluded = current.Hidden ? "Skip" : "Hide";
                if (!Equals(rarityTiers[i].Items[1], excluded)) rarityTiers[i].Items[1] = excluded;
                rarityTiers[i].SelectedIndex = value + 1;
                rarityTiers[i].ForeColor = value == LootRule.UseBase ? LootTheme.Muted :
                    value == LootRule.Excluded ? LootTheme.Rose : value > 1 ? LootTheme.Mint : LootTheme.Text;
                bool overridden = current.RarityLevels != null && current.RarityLevels[i] > 0;
                rarityLevels[i].Value = current.LevelFor(i);
                bool exceptionUsesLevel = hasException && (current.TierRequiresLevel || current.QuietBelowLevel);
                rarityLevels[i].Enabled = value > 0 || count > 1 || exceptionUsesLevel;
                resetLevels[i].Enabled = overridden || count > 1;
                levelLabels[i].ForeColor = rarityLevels[i].ForeColor = overridden ? LootTheme.Mint : LootTheme.Muted;
                string tip = LootRule.GearRarities[i] + " " +
                    (current.Hidden && value == LootRule.AllTiers ? "hides at or above this level. " :
                    value > 0 ? "hides below this level. " : exceptionUsesLevel ?
                    "uses this level for the tier exception. " : "level is inactive. ") +
                    (overridden ? "Overrides the default. Click ↺ to reset." : "Follows the default until changed.");
                tips.SetToolTip(levelLabels[i], tip);
                tips.SetToolTip(rarityLevels[i], tip);
                tips.SetToolTip(rarities[i], current.Hidden ? "Apply the Hide rule to this rarity. Unchecked rarities use the base filter." :
                    "Show this rarity. Uncheck to hide it or choose a minimum tier in the menu below.");
            }
            stackLabel.Visible = threshold.Visible = stack;
            threshold.SelectedIndex = current.BelowStack ? 1 : 0;
            minimumLabel.Visible = minimum.Visible = gear || stack;
            minimum.AccessibleName = gear ? "Min. item level" : "Quantity";
            minimumLabel.Text = gear ? "Default ilvl" : "Quantity";
            string levelTip = !gear ? "" : current.Hidden && common == 1 ?
                "Hide applies at or above this item level. Lower levels use the base filter." :
                current.Hidden && common == 0 ? "With a tier cutoff, hide below either minimum. All tiers hides at or above this level." :
                "Hide checked rarities below this item level. Set 1 for all levels.";
            if (gear) levelTip += " Rarities with their own minimum keep it.";
            tips.SetToolTip(minimum, levelTip);
            tips.SetToolTip(minimumLabel, levelTip);
            minimum.Minimum = stack && current.BelowStack ? 2 : 1;
            minimum.Maximum = gear ? 100 : stack && item.Key == "Gold" ? 1000000 : 5000;
            minimum.Value = gear ? current.MinLevel : Math.Min(minimum.Maximum, current.MinStack);
            conditions.Visible = gear || stack;
            conditions.Text = gear ? "Gear rules" : "Stack condition";
            Arrange();
            page.Invalidate();
        }
        finally { syncing = false; }
    }

    private void Edit(Action<LootRule> apply, bool style = true)
    {
        if (syncing || item == null) return;
        // Apply just this property change, preserving other settings across a selection.
        Action<LootRule> change = rule =>
        {
            if (style) rule.Hidden = false;
            apply(rule);
        };
        var next = current.Copy();
        change(next);
        Inspect(item, next, count);
        if (ApplyEdit != null) ApplyEdit(change);
    }

    private void PreviewSound()
    {
        if (!syncing && item != null && PreviewRequested != null)
            PreviewRequested(replay.Enabled ? current.Copy() : null);
    }

    private void ChangeSound(object sender, EventArgs args)
    {
        if (syncing || item == null) return;
        int selected = sound.SelectedIndex;
        if (selected < 0 || selected > 17) return;
        string name = "";
        if (selected == 17)
        {
            syncing = true;
            try { sound.SelectedIndex = String.IsNullOrEmpty(current.CustomSound) ? current.Sound : 18; }
            finally { syncing = false; }
            using (var picker = new OpenFileDialog { RestoreDirectory = true, CheckFileExists = true,
                Title = "Import a copy into the PoE2 filter folder", Filter = "Alert sounds (*.mp3, *.wav)|*.mp3;*.wav" })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                try { name = LootAlertFiles.Import(root, picker.FileName); }
                catch (Exception ex)
                {
                    string message = ex is IOException ? ex.Message :
                        "Check that the alert is readable and the PoE2 filter folder is writable.";
                    MessageBox.Show(this, message, "Could not import alert", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
        }
        Edit(r => { r.Sound = selected == 17 ? 0 : selected; r.CustomSound = name; });
        PreviewSound();
    }

    private int Px(float units) { return (int)Math.Round(units * scale); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        using (var g = CreateGraphics()) SetScale(g.DpiX / 96f);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        SetScale(DeviceDpi / 96f);
    }

    internal void SetScale(float dpi)
    {
        scale = dpi;
        foreach (var box in new[] { beam, icon, iconColor, tier, threshold }) box.DropDownWidth = Px(160);
        foreach (var check in rarities) check.Height = Px(19);
        foreach (var check in variants) check.Height = Px(20);
        if (current != null)
        {
            ShowColor(swatches[0], current.TextColor);
            ShowColor(swatches[1], current.BorderColor);
            ShowColor(swatches[2], current.BackgroundColor);
        }
        Arrange();
    }

    private void Place(Control control, float x, float y, float w, float h = 29)
    {
        int height = control is ComboBox || control is NumericUpDown || control is CheckBox ? control.Height : Px(h);
        control.SetBounds(Px(x), Px(y) + (Px(h) - height) / 2, Px(x + w) - Px(x), height);
    }

    // The preset editor omits the shortcut rows between the preview and swatches.
    private int StyleOffset { get { return styleOnly ? -108 : item == null ? 0 : item.Gear ? 130 : item.Stackable ? 80 : 0; } }

    private void Arrange()
    {
        // Changing height can add a vertical scrollbar and immediately change the available width.
        int offset = StyleOffset;
        page.Height = Px(item == null ? 152 : 435 + offset);
        const int left = 14;
        float right = page.Width / scale - left, width = right - left;
        if (width < 280) return;
        page.SuspendLayout();
        bool gear = item != null && item.Gear;
        Place(preview, left, gear ? 6 : 14, width, gear ? 99 : 124);
        Place(variantLabel, left, 107, 65, 22);
        float variantSpace = width - 65;
        Place(variants[0], left + 65, 107, variantSpace * .26f, 22);
        Place(variants[1], left + 65 + variantSpace * .26f, 107, variantSpace * .34f, 22);
        Place(variants[2], left + 65 + variantSpace * .60f, 107, variantSpace * .40f, 22);
        Place(conditions, left, gear ? 130 : 145, gear ? 78 : width / 2);
        Place(tier, left + 78, 130, width - 212);
        float third = (width + 7) / 3;
        for (int i = 0; i < rarities.Length; i++)
        {
            float x = left + i * third;
            Place(rarities[i], x, 159, third - 7, 19);
            Place(rarityTiers[i], x, 178, third - 7);
            Place(levelLabels[i], x, 206, 24, 26);
            Place(rarityLevels[i], x + 24, 206, third - 59, 26);
            Place(resetLevels[i], x + third - 31, 207, 24, 24);
        }
        float room = width - protectUniques.PreferredSize.Width / scale;
        float caption = room < 244 ? 28 : 57;
        exceptionLabel.Text = room < 244 ? "OR" : "OR show";
        float levelWidth = Math.Min(112, room - caption - 76);
        float exceptionWidth = Math.Min(93, room - caption - levelWidth - 16);
        Place(exceptionLabel, left, 234, caption);
        Place(exceptionTier, left + caption, 234, exceptionWidth);
        Place(exceptionLevel, left + caption + 8 + exceptionWidth, 234, levelWidth);
        Place(protectUniques, right - protectUniques.PreferredSize.Width / scale, 234, protectUniques.PreferredSize.Width / scale);
        Place(stackLabel, left, 180, 48);
        Place(threshold, left + 48, 180, width - 222);
        float numberWidth = gear ? 56 : 92;
        Place(minimumLabel, right - (gear ? 124 : 162), gear ? 130 : 180, gear ? 68 : 70);
        Place(minimum, right - numberWidth, gear ? 130 : 180, numberWidth);

        float actionWidth = Math.Min(110, (width - 116) / 2);
        Place(appearance, left, 147 + offset, width - 2 * actionWidth - 7);
        Place(editPreset, left, 147 + offset, width - 2 * actionWidth - 7, 27);
        Place(browse, right - 2 * actionWidth - 7, 147 + offset, actionWidth, 27);
        Place(savePreset, right - actionWidth, 147 + offset, actionWidth, 27);
        float cell = (width + 7) / 3;
        for (int i = 0; i < currencies.Length; i++) Place(currencies[i], left + i * cell, 182 + offset, cell - 7);
        cell = (width + 7) / 4;
        for (int i = 0; i < presets.Length; i++) Place(presets[i], left + i * cell, 219 + offset, cell - 7);
        cell = (width - 91) / 3;
        for (int i = 0; i < swatches.Length; i++) Place(swatches[i], left + i * cell, 256 + offset, cell - 7);
        Place(sizeLabel, right - 88, 256 + offset, 32);
        Place(fontSize, right - 55, 256 + offset, 55);
        cell = (width - 139) / 2;
        Place(beamLabel, left, 294 + offset, cell - 9, 20);
        Place(iconLabel, left + cell, 294 + offset, 139, 20);
        Place(colorLabel, left + cell + 148, 294 + offset, cell - 9, 20);
        Place(beam, left, 315 + offset, cell - 9);
        Place(icon, left + cell, 315 + offset, 139);
        Place(iconColor, left + cell + 148, 315 + offset, cell - 9);
        Place(audio, left, 367 + offset, 45);
        Place(replay, left + 45, 367 + offset, 46, 25);
        float importWidth = Math.Min(106, width - 103 - mute.PreferredSize.Width / scale);
        import.Text = importWidth < 95 ? "Import…" : "Import MP3…";
        Place(import, left + 97, 367 + offset, importWidth, 25);
        Place(mute, right - mute.PreferredSize.Width / scale, 367 + offset, mute.PreferredSize.Width / scale);
        Place(sound, left, 400 + offset, width - 138);
        Place(volumeLabel, right - 125, 400 + offset, 58);
        Place(volume, right - 67, 400 + offset, 67);
        page.ResumeLayout();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tips.Dispose();
            foreach (var button in swatches)
                if (button.Image != null) button.Image.Dispose();
        }
        base.Dispose(disposing);
    }

    // A fixed, locally drawn sample scene keeps style changes comparable without capturing the game.
    private sealed class DropPreview : Control
    {
        private readonly Bitmap ground = MakeGround();
        private LootRule style;
        private string name, status, selection;
        private Color indicator;
        private bool compact;

        internal DropPreview()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            AccessibleRole = AccessibleRole.Graphic;
        }

        internal void UpdateSample(FilterEntry item, LootRule rule, bool inherited, int count, bool baseSample,
            string presetStatus, LootRule otherRarity)
        {
            style = item == null ? null : rule;
            compact = item != null && item.Gear;
            int quantity = rule.BelowStack ? rule.MinStack - 1 : rule.MinStack;
            name = item == null ? "Select an item to preview" :
                (item.Stackable && quantity > 1 ? quantity.ToString("N0") + "× " : "") + item.DropName;
            status = presetStatus ?? (baseSample ? "Base style sample" : inherited ? "Inherited  ·  sample style" :
                rule.Hidden ? "Hidden  ·  style preview" : "Shown");
            if (item != null && item.UniqueOnly)
            {
                bool gearHide = otherRarity != null && otherRarity.Hidden && !otherRarity.ProtectUniques;
                string scope = item.Regular != null && item.Regular.Category == "Tablets" ?
                    "All uniques on this base" : "Unique only";
                status = scope + "  ·  " + (inherited && gearHide ? "Subject to gear Hide" : status);
            }
            if (item != null && item.Gear && !inherited && !baseSample)
            {
                int tier = rule.CommonTier();
                string level = "ilvl " + rule.MinLevel;
                string exception = "T" + rule.AlwaysShowTier + "+";
                bool requireLevel = rule.AlwaysShowTier > 0 && rule.TierRequiresLevel;
                bool sharedMinimum = requireLevel && !rule.Hidden && rule.MinLevel > 1 && rule.RarityLevels == null;
                if (requireLevel && rule.RarityLevels != null) exception += " at rarity min";
                else if (requireLevel && rule.Hidden && rule.MinLevel > 1) exception += " at " + level + "+";
                if (tier == 0)
                    status = rule.Hidden ? "Hide by rarity" : "Show by rarity";
                else if (tier > 1)
                    status = "Hide below T" + tier + "  ·  T" + tier + (rule.Hidden ? "+ use base" : "+ shown");
                else if (rule.RarityTiers != null)
                    status = rule.Hidden ? "Hide checked rarities" : "Show checked rarities";
                if (rule.MinLevel > 1)
                {
                    if (tier == 1)
                        status = rule.Hidden ? "Hide " + level + "+  ·  Lower use base" :
                            "Hide below " + level + "  ·  Show " + rule.MinLevel + "+";
                    else if (rule.Hidden) status = tier == 0 ? "Hide by rarity  ·  Default " + level :
                        "Hide below " + level + " or below T" + tier;
                    else status = "Hide below " + level + "  ·  " +
                        (tier == 0 ? "Tiers by rarity" : "Show T" + tier + "+");
                }
                if (rule.AlwaysShowTier > 0)
                {
                    var active = new List<string>();
                    for (int i = 0; i < LootRule.GearRarities.Length; i++)
                        if (rule.TierFor(i) > 0) active.Add(LootRule.GearRarities[i]);
                    string rarities = active.Count == 3 ? "All non-uniques" : String.Join(" / ", active);
                    string included = tier == 1 ? rarities : "Checked tiers";
                    if (rule.MinLevel > 1 && !sharedMinimum) included += " " + level + "+";
                    status = rule.Hidden ? "Show " + exception + "  ·  Hide rules otherwise" : included + "  OR  " + exception;
                }
                if (rule.RarityLevels != null)
                {
                    var limits = new List<string>();
                    for (int i = 0; i < LootRule.GearRarities.Length; i++)
                        if (rule.TierFor(i) > 0 || requireLevel)
                            limits.Add(LootRule.GearRarities[i].Substring(0, 1) + " " + rule.LevelFor(i) + "+");
                    status = (rule.Hidden ? "Hide" : "Show") + " ilvl  ·  " + String.Join(" / ", limits);
                    if (rule.AlwaysShowTier > 0)
                        status += (rule.Hidden ? "  ·  Show " : "  OR  ") + exception;
                }
                if (rule.Variants != LootVariant.All)
                {
                    status = (rule.Hidden ? "Hide " : "Show ") + rule.Variants.ToString().Replace(", ", " + ");
                    if (rule.RarityLevels != null || tier == 0) status += "  ·  By rarity";
                    else if (rule.Hidden && tier > 1)
                        status += "  ·  " + (rule.MinLevel > 1 ? "ilvl < " + rule.MinLevel + " or " : "") + "below T" + tier;
                    else
                    {
                        if (rule.MinLevel > 1 && !sharedMinimum) status += "  ·  " + level + "+";
                        if (tier > 1) status += "  ·  T" + tier + "+";
                    }
                    if (rule.AlwaysShowTier > 0)
                        status += (rule.Hidden ? "  ·  Show " : "  OR  ") + exception;
                    else if (item.Variant != LootVariant.Unknown && (item.Variant & rule.Variants) == 0)
                        status += rule.Hidden ? "  ·  Pick uses base" : "  ·  Pick excluded";
                }
                if (sharedMinimum) status = level + "+  ·  " + status;
                if (otherRarity == null && rule.Hidden && !rule.ProtectUniques && count == 1)
                    status = "Uniques included  ·  " + status;
            }
            if (item != null && item.SupportsUnique && otherRarity != null)
                status = (otherRarity.Hidden ? "Unique hidden" : "Unique shown") + " separately  ·  " + status;
            else if (item != null && item.Category == "Tablets" && count == 1)
                status = "Non-unique only  ·  " + status;
            selection = count > 1 ? count.ToString("N0") + " selected" : "";
            indicator = inherited || baseSample ? LootTheme.Accent : rule.Hidden ? LootTheme.Gold : LootTheme.Mint;
            AccessibleName = style == null ? name : name + ", " + status;
            Invalidate();
        }

        private static Bitmap MakeGround()
        {
            var image = new Bitmap(840, 272);
            var rng = new Random(1309);
            using (var g = Graphics.FromImage(image))
            using (var brush = new SolidBrush(Color.Black))
            using (var rim = new Pen(Color.FromArgb(42, 220, 208, 160), 1.3f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(22, 24, 24));
                // Broken paving, with lighter edges and small patches of moss and gravel.
                g.TranslateTransform(420, 136);
                g.RotateTransform(-14);
                for (int row = -5; row <= 5; row++)
                for (int col = -5; col <= 4; col++)
                {
                    int x = col * 119 + (row % 2) * 58, y = row * 59;
                    int t = rng.Next(41, 73);
                    var slab = new[] { new Point(x + 2, y + rng.Next(6, 18)), new Point(x + rng.Next(9, 23), y + 2),
                        new Point(x + 98, y + 1), new Point(x + 117, y + rng.Next(8, 20)), new Point(x + 115, y + 44),
                        new Point(x + rng.Next(88, 113), y + 57), new Point(x + 7, y + 55) };
                    brush.Color = Color.FromArgb(t - 4, t, t - 2);
                    g.FillPolygon(brush, slab);
                    g.DrawLines(rim, new[] { slab[0], slab[1], slab[2], slab[3] });
                }
                g.ResetTransform();
                for (int i = 0; i < 7500; i++)
                {
                    int x = rng.Next(840), y = rng.Next(272), size = rng.Next(1, 5);
                    int light = rng.Next(3) == 0 ? 180 : 3;
                    brush.Color = Color.FromArgb(rng.Next(15, 90), light, light, light * 4 / 5);
                    g.FillEllipse(brush, x, y, size * 1.5f, size);
                }
                for (int k = 0; k < 30; k++)
                {
                    int u = rng.Next(2) == 0 ? rng.Next(180) : 840 - rng.Next(180), v = rng.Next(272);
                    for (int n = 0; n < 35; n++)
                    {
                        int x = u + rng.Next(-37, 38), y = v + rng.Next(-24, 25);
                        int t = rng.Next(28, 98);
                        brush.Color = Color.FromArgb(178, t, t + 5, t / 2);
                        g.FillPolygon(brush, new[] { new Point(x, y), new Point(x + 4, y),
                            new Point(x + rng.Next(-10, 17), y - rng.Next(4, 18)) });
                    }
                }
                using (var shade = new LinearGradientBrush(new Rectangle(0, 0, 840, 272), Color.Black,
                    Color.Black, LinearGradientMode.Vertical))
                {
                    shade.InterpolationColors = new ColorBlend { Positions = new[] { 0f, .42f, .74f, 1f },
                        Colors = new[] { Color.FromArgb(166, 12, 10, 18), Color.FromArgb(25, 13, 11, 19),
                            Color.FromArgb(85, 12, 10, 18), Color.FromArgb(236, 10, 9, 14) } };
                    g.FillRectangle(shade, 0, 0, 840, 272);
                }
            }
            return image;
        }

        private static Color EffectColor(string value)
        {
            switch (value)
            {
                case "Grey": return Color.Silver;
                case "Purple": return Color.FromArgb(216, 114, 255);
                case "Blue": return Color.FromArgb(87, 146, 255);
                case "Green": return Color.FromArgb(112, 251, 112);
                case "Brown": return Color.Peru;
                default: return Color.FromName(value);
            }
        }

        private static void DrawBeam(Graphics g, float x, Color hue)
        {
            using (var glow = new LinearGradientBrush(new RectangleF(x - 33, -1, 66, 80), hue, hue, 0f))
            {
                glow.InterpolationColors = new ColorBlend { Positions = new[] { 0f, .4f, .49f, .51f, .6f, 1f },
                    Colors = new[] { Color.FromArgb(0, hue), Color.FromArgb(95, hue), Color.FromArgb(242, hue),
                        Color.FromArgb(242, hue), Color.FromArgb(95, hue), Color.FromArgb(0, hue) } };
                g.FillRectangle(glow, x - 33, -1, 66, 67);
            }
            using (var brush = new SolidBrush(Color.FromArgb(220, hue)))
            {
                var rng = new Random(935);
                for (int n = 0; n < 20; n++) g.FillEllipse(brush, x + rng.Next(-21, 22), rng.Next(0, 49), 1.4f, 2);
                brush.Color = Color.FromArgb(206, Color.White);
                g.FillRectangle(brush, x - .5f, 0, 1, 64);
            }
        }

        private static void DrawMarker(Graphics g, float x, string shape, Color color)
        {
            var saved = g.Save();
            g.TranslateTransform(x, 20);
            using (var brush = new SolidBrush(Color.FromArgb(220, 12, 10, 16)))
            using (var path = new GraphicsPath())
            {
                g.FillEllipse(brush, -14, -14, 28, 28);
                g.DrawEllipse(Pens.DimGray, -14, -14, 28, 28);
                brush.Color = color;
                if (shape == "Circle") path.AddEllipse(-8, -8, 16, 16);
                else if (shape == "Cross")
                {
                    path.AddRectangle(new Rectangle(-3, -9, 6, 18));
                    path.AddRectangle(new Rectangle(-9, -3, 18, 6));
                    path.FillMode = FillMode.Winding;
                }
                else if (shape == "Moon")
                {
                    path.AddArc(-9, -9, 18, 18, 65, 230);
                    path.AddBezier(4, -8, -6, -6, -6, 6, 4, 8);
                }
                else if (shape == "Raindrop")
                {
                    path.AddBezier(0, -10, -23, 14, 23, 14, 0, -10);
                }
                else if (shape == "Kite")
                    path.AddPolygon(new[] { new Point(0, -9), new Point(7, -3), new Point(0, 10), new Point(-7, -3) });
                else if (shape == "UpsideDownHouse")
                    path.AddPolygon(new[] { new Point(-7, -8), new Point(7, -8), new Point(7, 2), new Point(0, 9), new Point(-7, 2) });
                else
                {
                    int n = shape == "Star" ? 10 : shape == "Hexagon" ? 6 : shape == "Pentagon" ? 5 : shape == "Triangle" ? 3 : 4;
                    var points = new PointF[n];
                    for (int i = 0; i < n; i++)
                    {
                        double a = 2 * Math.PI * i / n - (shape == "Square" ? Math.PI / 4 : Math.PI / 2);
                        int radius = n == 10 && i % 2 == 1 ? 5 : 10;
                        points[i] = new PointF((float)Math.Cos(a) * radius, (float)Math.Sin(a) * radius);
                    }
                    path.AddPolygon(points);
                }
                g.FillPath(brush, path);
            }
            g.Restore(saved);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(LootTheme.Panel);
            using (var frame = DeskTheme.Round(ClientRectangle, Math.Max(3, Height / 15)))
            {
                g.SetClip(frame, CombineMode.Intersect);
                g.DrawImage(ground, ClientRectangle);
            }
            float heightUnits = compact ? 99 : 124;
            float dpi = Height / heightUnits, w = Width / dpi;
            g.ScaleTransform(dpi, dpi);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var caption = new Font("Segoe UI", 12, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(Color.WhiteSmoke))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                if (style == null)
                {
                    g.DrawString(name, caption, brush, new PointF(w / 2, 61), center);
                    return;
                }
                if (style.Beam != "None") DrawBeam(g, w / 2, EffectColor(style.Beam));
                if (style.Icon != "None") DrawMarker(g, w - 21, style.Icon, EffectColor(style.IconColor));
                using (var face = new Font("Cambria", Math.Max(1, style.FontSize * .57f), FontStyle.Regular, GraphicsUnit.Pixel))
                using (var edge = new Pen(ColorTranslator.FromHtml(style.BorderColor), 1.5f))
                {
                    var text = g.MeasureString(name, face);
                    float width = Math.Min(w - 24, text.Width + 16), height = text.Height + 5;
                    var box = new RectangleF((w - width) / 2, (compact ? 46 : 60) - height / 2, width, height);
                    brush.Color = Color.FromArgb(127, Color.Black);
                    g.FillRectangle(brush, box.X - 2, box.Y, width + 4, height + 3);
                    brush.Color = ColorTranslator.FromHtml(style.BackgroundColor);
                    g.FillRectangle(brush, box);
                    g.DrawRectangle(edge, box.X, box.Y, width, height);
                    box.Inflate(-5, 0);
                    brush.Color = ColorTranslator.FromHtml(style.TextColor);
                    g.DrawString(name, face, brush, box, center);
                }
                brush.Color = indicator;
                g.FillEllipse(brush, 13, heightUnits - 18, 7, 7);
                brush.Color = Color.WhiteSmoke;
                float space = selection.Length == 0 ? 0 : g.MeasureString(selection, caption).Width + 5;
                center.Alignment = StringAlignment.Near;
                g.DrawString(status, caption, brush, new RectangleF(24, heightUnits - 25, w - 34 - space, 20), center);
                center.Alignment = StringAlignment.Far;
                g.DrawString(selection, caption, brush, new PointF(w - 10, heightUnits - 15), center);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ground.Dispose();
            base.Dispose(disposing);
        }
    }
}
