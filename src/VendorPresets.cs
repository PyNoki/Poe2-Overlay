using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Serialization;

public sealed class VendorPreset
{
    public string Name { get; set; }
    public string Pattern { get; set; }
}

public sealed class ShopSettings
{
    public const int SearchLimit = 250;
    public const string StarterPattern = @"""30% i.+mov|25% i.+mov|20% i.+mov|15% i.+mov|10% i.+mov|ell.*ge$|\d [cfl].+da|^\+.*all sp.*ls$|st spe""";
    private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(ShopSettings));

    public List<VendorPreset> Presets { get; set; }
    public bool ShowGameButton { get; set; }
    public bool CloseToTray { get; set; }
    public bool CheckForUpdates { get; set; }
    public string League { get; set; }
    public List<PriceFavorite> PriceFavorites { get; set; }
    public bool PriceFavoritesInitialized { get; set; }
    public TradeChatSettings ChatSeller { get; set; }
    public InfusionSettings Infusions { get; set; }
    public bool ExpeditionF6 { get; set; } // Keep the original XML name for the unmodified scan key.
    public string ScanKey { get; set; }
    public string VerifyKey { get; set; }
    public string VendorKey { get; set; }
    public string SellerKey { get; set; }
    public string SellerPauseKey { get; set; }
    public bool TradeLinkEnabled { get; set; }
    public bool ShowTradePanel { get; set; }
    public bool TradeBarCollapsed { get; set; }
    internal bool TradePanelActive { get { return TradeLinkEnabled && ShowTradePanel; } }
    public string TradeArmKey { get; set; }
    public bool ExpeditionTradeGems { get; set; }
    public decimal RitualHighlightEx { get; set; }
    public List<ExpeditionPrice> ExpeditionPrices { get; set; }

    public ShopSettings()
    {
        CloseToTray = true;
        CheckForUpdates = true;
        Presets = new List<VendorPreset>();
        PriceFavorites = new List<PriceFavorite>();
        ChatSeller = new TradeChatSettings();
        Infusions = new InfusionSettings();
        ExpeditionF6 = true;
        ScanKey = OverlayShortcuts.DefaultScan;
        VerifyKey = OverlayShortcuts.DefaultVerify;
        VendorKey = OverlayShortcuts.DefaultVendor;
        SellerKey = OverlayShortcuts.DefaultSeller;
        SellerPauseKey = OverlayShortcuts.DefaultSellerPause;
        ShowTradePanel = true;
        TradeArmKey = OverlayShortcuts.DefaultTradeKey;
        ExpeditionTradeGems = true;
        RitualHighlightEx = 5m;
        ExpeditionPrices = new List<ExpeditionPrice>();
    }

    public static ShopSettings LoadProfile(string path, string programDirectory)
    {
        // Preserve the previous portable app's file and never override an installed profile.
        string legacy = Path.Combine(programDirectory, "PoE2ShopDesk.settings.xml");
        if (!File.Exists(path) && File.Exists(legacy))
        {
            var imported = Load(legacy);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.Copy(legacy, path, false);
            return imported;
        }
        return Load(path);
    }

    public static ShopSettings Load(string path)
    {
        if (!File.Exists(path))
            return CreateDefault();
        using (FileStream file = File.OpenRead(path))
        {
            var settings = (ShopSettings)Serializer.Deserialize(file);
            OverlayShortcuts.Normalize(settings);
            settings.InitializePriceFavorites();
            return settings;
        }
    }

    public static ShopSettings CreateDefault()
    {
        var settings = new ShopSettings();
        settings.Presets.Add(new VendorPreset { Name = "Campaign movement and spells", Pattern = StarterPattern });
        settings.InitializePriceFavorites();
        return settings;
    }

    private void InitializePriceFavorites()
    {
        if (PriceFavoritesInitialized)
            return;
        if (PriceFavorites.Count == 0)
            PriceFavorites.AddRange(PriceFavorite.StarterItems());
        PriceFavoritesInitialized = true;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        string temporary = path + ".tmp";
        using (FileStream file = File.Create(temporary))
            Serializer.Serialize(file, this);
        if (File.Exists(path))
            File.Replace(temporary, path, null);
        else
            File.Move(temporary, path);
    }
}

internal sealed class VendorPresetsPanel : UserControl
{
    private readonly ShopSettings settings;
    private readonly Func<bool> saveSettings;
    private readonly ListBox presets = new ListBox();
    private readonly TextBox name = new TextBox();
    private readonly TextBox pattern = new TextBox();
    private readonly Label length = new Label();
    private readonly Label status = new Label();
    private readonly DeskButton copy = new DeskButton { Text = "Copy filter", Primary = true, Glyph = "\uE8C8" };
    private readonly DeskButton save = new DeskButton { Text = "Save preset", Glyph = "\uE74E" };
    private readonly DeskButton remove = new DeskButton { Text = "Delete", Glyph = "\uE74D", Quiet = true, Danger = true };
    private readonly DeskButton create = new DeskButton { Text = "New", Glyph = "\uE710", Quiet = true, AccessibleName = "New preset" };
    private readonly DeskCard list = new DeskCard(), editor = new DeskCard();
    private readonly DeskCard nameBox = new DeskCard(true), patternBox = new DeskCard(true);
    private readonly Label savedTitle = Heading("Saved filters"), editTitle = Heading("Edit preset");
    private readonly Label nameLabel = Caption("Preset name"), patternLabel = Caption("Search pattern");
    private readonly Label pickerKey = Caption(""), allKey = Caption("Ctrl+Alt+V");
    private readonly Label pickerLabel = Caption("At vendor"), allLabel = Caption("Anywhere");
    private readonly DeskCheck show = new DeskCheck { Text = "Show presets in game", AccessibleName = "Show presets in game" };
    private readonly Font itemFont = new Font("Segoe UI Semibold", 10.3f);
    private readonly Font smallFont = new Font("Segoe UI", 9);
    private VendorPreset editing;
    private bool initialized;

    public event Action<string> CopyRequested;

    public VendorPresetsPanel(ShopSettings settings, Func<bool> saveSettings)
    {
        this.settings = settings;
        this.saveSettings = saveSettings;
        BackColor = DeskTheme.Canvas;
        ForeColor = DeskTheme.Ink;
        Dock = DockStyle.Fill;
        DoubleBuffered = true;
        Controls.AddRange(new Control[] { list, editor });
        list.Controls.AddRange(new Control[] { savedTitle, create, presets, show, pickerKey, allKey, pickerLabel, allLabel });
        editor.Controls.AddRange(new Control[] { editTitle, remove, nameLabel, nameBox, patternLabel, length, patternBox, save, copy, status });
        nameBox.Controls.Add(name);
        patternBox.Controls.Add(pattern);
        presets.DisplayMember = "Name";
        presets.AccessibleName = "Saved filters";
        presets.BackColor = DeskTheme.Surface;
        presets.ForeColor = DeskTheme.Ink;
        presets.BorderStyle = BorderStyle.None;
        presets.IntegralHeight = false;
        presets.DrawMode = DrawMode.OwnerDrawFixed;
        presets.ItemHeight = 65;
        presets.DrawItem += DrawPreset;
        presets.SelectedIndexChanged += delegate { Edit(presets.SelectedItem as VendorPreset); };
        DeskTheme.Dark(presets);
        name.MaxLength = 80;
        name.Name = "PresetName";
        name.AccessibleName = "Preset name";
        pattern.Name = "SearchPattern";
        copy.Name = "CopyFilter";
        save.Name = "SavePreset";
        create.Name = "NewPreset";
        show.Name = "ShowPresets";
        pattern.Multiline = true;
        pattern.AcceptsReturn = false;
        pattern.Font = new Font("Consolas", 11.5F);
        pattern.ScrollBars = ScrollBars.Vertical;
        pattern.AccessibleName = "Search pattern";
        pattern.TextChanged += delegate { UpdateLength(); };
        foreach (var input in new[] { name, pattern })
        {
            input.Dock = DockStyle.Fill;
            input.BackColor = DeskTheme.Canvas;
            input.ForeColor = DeskTheme.Ink;
            input.BorderStyle = BorderStyle.None;
            DeskTheme.Dark(input);
        }
        length.TextAlign = ContentAlignment.MiddleRight;
        length.Font = smallFont;
        status.TextAlign = ContentAlignment.MiddleLeft;
        status.ForeColor = DeskTheme.Muted;
        status.AutoEllipsis = true;
        status.UseMnemonic = false;
        pickerKey.TextAlign = allKey.TextAlign = ContentAlignment.MiddleRight;
        pickerKey.ForeColor = allKey.ForeColor = DeskTheme.Accent;
        pickerKey.Font = allKey.Font = itemFont;
        pickerLabel.ForeColor = allLabel.ForeColor = DeskTheme.Muted;
        show.Checked = settings.ShowGameButton;
        show.CheckedChanged += delegate
        {
            if (settings.ShowGameButton == show.Checked) return;
            bool before = settings.ShowGameButton;
            settings.ShowGameButton = show.Checked;
            if (!saveSettings())
            {
                settings.ShowGameButton = before;
                show.Checked = before;
            }
        };
        list.Paint += delegate(object sender, PaintEventArgs e) {
            using (var line = new Pen(DeskTheme.Stroke))
                e.Graphics.DrawLine(line, 18, pickerKey.Top - 10, list.Width - 18, pickerKey.Top - 10);
        };
        create.Click += delegate { presets.ClearSelected(); Edit(null); name.Focus(); };
        remove.Click += delegate { DeletePreset(); };
        save.Click += delegate { SavePreset(); };
        copy.Click += delegate
        {
            if (ValidatePattern() && CopyRequested != null) CopyRequested(pattern.Text);
        };
        initialized = true;
        SelectPreset(settings.Presets.FirstOrDefault());
        Arrange();
    }

    private static Label Heading(string text)
    {
        return new Label { Text = text, Font = new Font("Segoe UI Semibold", 14), TextAlign = ContentAlignment.MiddleLeft };
    }

    private static Label Caption(string text)
    {
        return new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft, ForeColor = DeskTheme.Ink };
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (initialized) Arrange();
    }

    private void Arrange()
    {
        int w = ClientSize.Width, h = ClientSize.Height;
        if (w < 400 || h < 280) return;
        bool tight = w < 760 || h < 442;
        int margin = tight ? 15 : 23;
        int gap = tight ? 12 : 18;
        int left = Math.Max(230, Math.Min(330, w/3));
        int right = w - left - gap;
        int inside = right - margin * 2;
        list.SetBounds(0, 0, left, h);
        editor.SetBounds(left + gap, 0, right, h);
        int top = tight ? 9 : 16;
        savedTitle.SetBounds(margin, top, left - margin - 83, 36);
        create.SetBounds(left - 82, top, 71, 36);
        presets.SetBounds(11, top + 49, left - 22, h - top - 181);
        pickerLabel.SetBounds(margin, h - 109, 100, 25);
        pickerKey.SetBounds(margin + 88, h - 109, left - 2 * margin - 88, 25);
        allLabel.SetBounds(margin, h - 80, 100, 25);
        allKey.SetBounds(margin + 88, h - 80, left - 2 * margin - 88, 25);
        show.SetBounds(margin, h - 48, left - 2 * margin, 30);
        editTitle.SetBounds(margin, top, right - 142, 36);
        remove.SetBounds(right - margin - 84, top, 94, 36);
        int y = tight ? 49 : 69;
        nameLabel.SetBounds(margin, y, inside, 24);
        nameBox.SetBounds(margin, y + 29, inside, tight ? 38 : 43);
        nameBox.Padding = new Padding(13, (nameBox.Height - name.PreferredHeight)/2, 13, 4);
        y = nameBox.Bottom + (tight ? 10 : 20);
        patternLabel.SetBounds(margin, y, inside - 117, 25);
        length.SetBounds(right - margin - 117, y, 117, 25);
        int actions = h - margin - 39;
        patternBox.SetBounds(margin, y + 30, inside, actions - y - 93);
        patternBox.Padding = new Padding(13, 12, 8, 8);
        status.SetBounds(margin, patternBox.Bottom + 5, inside, 48);
        copy.SetBounds(right - margin - 132, actions, 132, 39);
        save.SetBounds(copy.Left - 148, actions, 137, 39);
        list.Invalidate();
    }

    private void DrawPreset(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= presets.Items.Count) return;
        var preset = (VendorPreset)presets.Items[e.Index];
        bool selected = (e.State & DrawItemState.Selected) != 0;
        var r = e.Bounds;
        using (var brush = new SolidBrush(DeskTheme.Surface)) e.Graphics.FillRectangle(brush, r);
        r.Height -= 4;
        if (selected)
            DeskTheme.Box(e.Graphics, r, 8, DeskTheme.Selection, presets.Focused ? DeskTheme.Accent : DeskTheme.Selection);
        var ink = selected ? DeskTheme.Accent : DeskTheme.Muted;
        TextRenderer.DrawText(e.Graphics, "\uE8A4", DeskTheme.Symbols, new Rectangle(11, r.Top + 2, 23, r.Height - 4),
            ink, DeskTheme.Line | TextFormatFlags.HorizontalCenter);
        TextRenderer.DrawText(e.Graphics, preset.Name, itemFont, new Rectangle(42, r.Top + 8, r.Width - 53, 23),
            DeskTheme.Ink, DeskTheme.Line);
        TextRenderer.DrawText(e.Graphics, (preset.Pattern ?? "").Length + " characters", smallFont,
            new Rectangle(42, r.Top + 31, r.Width - 53, 21), DeskTheme.Muted, DeskTheme.Line);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { itemFont.Dispose(); smallFont.Dispose(); }
        base.Dispose(disposing);
    }

    private void SelectPreset(VendorPreset selected)
    {
        presets.Items.Clear();
        foreach (VendorPreset preset in settings.Presets)
            presets.Items.Add(preset);
        presets.SelectedItem = selected;
        Edit(selected);
    }

    private void Edit(VendorPreset preset)
    {
        editing = preset;
        editTitle.Text = preset == null ? "New preset" : "Edit preset";
        remove.Visible = preset != null;
        name.Text = preset == null ? "" : preset.Name;
        pattern.Text = preset == null ? "" : preset.Pattern;
        UpdateLength();
        ShowStatus("In the shop, press Ctrl+F and paste the filter with Ctrl+V.");
        RefreshHotkey();
    }

    internal void RefreshHotkey()
    {
        pickerKey.Text = settings.VendorKey;
    }

    private void UpdateLength()
    {
        length.Text = pattern.TextLength + " / " + ShopSettings.SearchLimit;
        length.ForeColor = pattern.TextLength > ShopSettings.SearchLimit ? DeskTheme.Rose : DeskTheme.Muted;
        copy.Enabled = pattern.TextLength != 0;
    }

    public void ShowStatus(string message)
    {
        status.Text = message;
    }

    private bool ValidatePattern()
    {
        if (String.IsNullOrWhiteSpace(pattern.Text) || pattern.TextLength > ShopSettings.SearchLimit ||
            pattern.Text.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
        {
            ShowStatus("Enter a single-line filter with 1 to 250 characters.");
            return false;
        }
        return true;
    }

    private void SavePreset()
    {
        if (!ValidatePattern())
            return;
        string presetName = name.Text.Trim();
        if (presetName.Length == 0 || settings.Presets.Any(preset => preset != editing &&
            String.Equals(preset.Name, presetName, StringComparison.OrdinalIgnoreCase)))
        {
            ShowStatus("Give the preset a new name.");
            return;
        }

        var entry = new VendorPreset { Name = presetName, Pattern = pattern.Text };
        int index = editing == null ? settings.Presets.Count : settings.Presets.IndexOf(editing);
        if (editing == null)
            settings.Presets.Add(entry);
        else
            settings.Presets[index] = entry;
        if (saveSettings())
        {
            SelectPreset(entry);
            ShowStatus("Saved. The preset is available in the in-game dropdown.");
        }
        else if (editing == null)
            settings.Presets.RemoveAt(index);
        else
            settings.Presets[index] = editing;
    }

    private void DeletePreset()
    {
        if (editing == null)
            return;
        if (MessageBox.Show(this, "Delete " + editing.Name + "?", "Delete preset",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        int index = settings.Presets.IndexOf(editing);
        settings.Presets.RemoveAt(index);
        if (saveSettings())
            SelectPreset(settings.Presets.FirstOrDefault());
        else
            settings.Presets.Insert(index, editing);
    }
}
