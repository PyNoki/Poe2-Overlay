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
    public bool ShowPurpleMatches { get; set; }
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
    private readonly Button copy = new Button();
    private VendorPreset editing;

    public event Action<string> CopyRequested;

    public VendorPresetsPanel(ShopSettings settings, Func<bool> saveSettings)
    {
        this.settings = settings;
        this.saveSettings = saveSettings;
        Dock = DockStyle.Fill;
        var layout = new TableLayoutPanel
        {
            ColumnCount = 2,
            RowCount = 7,
            Padding = new Padding(16),
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(247, 248, 251)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 232));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));

        AddLabel(layout, "Saved filters", 0, 0);
        AddLabel(layout, "Preset name", 1, 0);
        presets.Dock = DockStyle.Fill;
        presets.Margin = new Padding(3, 3, 14, 3);
        presets.DisplayMember = "Name";
        presets.SelectedIndexChanged += delegate { Edit(presets.SelectedItem as VendorPreset); };
        layout.Controls.Add(presets, 0, 1);
        layout.SetRowSpan(presets, 3);
        name.Dock = DockStyle.Fill;
        name.MaxLength = 80;
        layout.Controls.Add(name, 1, 1);
        pattern.Dock = DockStyle.Fill;
        pattern.Multiline = true;
        pattern.ScrollBars = ScrollBars.Vertical;
        pattern.Font = new Font("Consolas", 11F);
        pattern.AccessibleName = "Search pattern";
        pattern.TextChanged += delegate { UpdateLength(); };
        layout.Controls.Add(pattern, 1, 2);
        length.Dock = DockStyle.Fill;
        length.TextAlign = ContentAlignment.MiddleLeft;
        layout.Controls.Add(length, 1, 3);

        var listActions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        AddButton(listActions, "New preset", delegate
        {
            presets.ClearSelected();
            Edit(null);
            name.Focus();
        });
        AddButton(listActions, "Delete", delegate { DeletePreset(); });
        layout.Controls.Add(listActions, 0, 4);
        var editorActions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        AddButton(editorActions, "Save preset", delegate { SavePreset(); });
        copy.Text = "Copy filter";
        copy.AutoSize = true;
        copy.Padding = new Padding(8, 0, 8, 0);
        copy.Height = 31;
        copy.Click += delegate
        {
            if (ValidatePattern() && CopyRequested != null)
                CopyRequested(pattern.Text);
        };
        editorActions.Controls.Add(copy);
        layout.Controls.Add(editorActions, 1, 4);
        var options = new FlowLayoutPanel { Dock = DockStyle.Fill };
        AddOption(options, "Bright purple match outlines", settings.ShowPurpleMatches,
            value => settings.ShowPurpleMatches = value);
        layout.Controls.Add(options, 0, 5);
        layout.SetColumnSpan(options, 2);
        status.Dock = DockStyle.Fill;
        status.TextAlign = ContentAlignment.MiddleLeft;
        layout.Controls.Add(status, 0, 6);
        layout.SetColumnSpan(status, 2);
        Controls.Add(layout);
        SelectPreset(settings.Presets.FirstOrDefault());
    }

    private static void AddLabel(TableLayoutPanel parent, string text, int column, int row)
    {
        parent.Controls.Add(new Label
        {
            Text = text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, column, row);
    }

    private static void AddButton(Control parent, string label, EventHandler action)
    {
        var button = new Button { Text = label, AutoSize = true, Padding = new Padding(8, 0, 8, 0), Height = 31 };
        button.Click += action;
        parent.Controls.Add(button);
    }

    private void AddOption(Control parent, string label, bool initial, Action<bool> set)
    {
        bool saved = initial;
        var option = new CheckBox { Text = label, AutoSize = true, Checked = initial };
        option.CheckedChanged += delegate
        {
            if (option.Checked == saved)
                return;
            set(option.Checked);
            if (saveSettings())
                saved = option.Checked;
            else
            {
                set(saved);
                option.Checked = saved;
            }
        };
        parent.Controls.Add(option);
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
        name.Text = preset == null ? "" : preset.Name;
        pattern.Text = preset == null ? "" : preset.Pattern;
        RefreshHotkey();
    }

    internal void RefreshHotkey()
    {
        ShowStatus("In PoE2, press " + settings.VendorKey + " in a vendor window or Ctrl+Alt+V to open presets directly.");
    }

    private void UpdateLength()
    {
        length.Text = pattern.TextLength + " / " + ShopSettings.SearchLimit + " characters";
        length.ForeColor = pattern.TextLength > ShopSettings.SearchLimit ? Color.Firebrick : SystemColors.GrayText;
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
