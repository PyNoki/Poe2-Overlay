using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// A paste is explicit and local. Opening the planner is a separate user action.
internal sealed class CraftPanel : UserControl
{
    private static readonly Color Surface = Color.FromArgb(21, 25, 34);
    private static readonly Color Muted = Color.FromArgb(169, 182, 202);
    private static readonly Color Mint = Color.FromArgb(134, 220, 192);
    private readonly Label heading, summary, status;
    private readonly Button clear, priceCheck, launch;
    private readonly TextBox preview;
    private Poe2ClipboardItem item;
    private CraftHandoff handoff;
    internal event Action<Poe2ClipboardItem> PriceRequested;
    internal string PlannerText { get; private set; }
    internal bool Busy { get; set; }
    internal bool CanOpen { get { return launch.Enabled; } }

    internal CraftPanel(PriceCheckPanel price, ScoutMarket scout, PriceFavoritesMarket exchange)
    {
        Dock = DockStyle.Fill;
        BackColor = Surface;
        ForeColor = Color.FromArgb(234, 240, 250);
        Font = new Font("Segoe UI", 10F);
        var layout = new TableLayoutPanel { ColumnCount = 1, RowCount = 6, Dock = DockStyle.Fill,
            Padding = new Padding(15, 11, 15, 12) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i=0; i<6; i++)
            layout.RowStyles.Add(i == 4 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);
        var instruction = LabelFor(Muted);
        instruction.Text = "Copy with Ctrl+C in PoE2. Ctrl+V here sets the target. After launch, Ctrl+V sends rolls to your latest dashboard. Use Paste target to change the goal.";
        layout.Controls.Add(instruction, 0, 0);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        launch = CraftDashboard.LaunchButton(price, scout, exchange, this);
        var paste = MakeButton("Paste target", false);
        paste.Click += delegate { ReadClipboardItem(true); };
        clear = MakeButton("Clear", false);
        clear.Click += delegate { ResetItem(null); };
        priceCheck = MakeButton("Price check", false);
        priceCheck.Click += delegate { if (item != null && PriceRequested != null) PriceRequested(item); };
        actions.Controls.AddRange(new Control[] { launch, paste, priceCheck, clear });
        layout.Controls.Add(actions, 0, 1);
        heading = LabelFor(ForeColor);
        heading.Font = new Font(Font.FontFamily, 14F, FontStyle.Bold);
        summary = LabelFor(Mint);
        layout.Controls.Add(heading, 0, 2);
        layout.Controls.Add(summary, 0, 3);
        preview = new TextBox {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            BackColor = Color.FromArgb(13, 16, 23), ForeColor = ForeColor, BorderStyle = BorderStyle.FixedSingle,
            AccessibleName = "Pasted item details", Margin = new Padding(0, 4, 0, 7)
        };
        layout.Controls.Add(preview, 0, 4);
        status = LabelFor(Muted);
        layout.Controls.Add(status, 0, 5);
        Resize += delegate {
            foreach (Label label in new[] { instruction, heading, summary, status })
                label.MaximumSize = new Size(Math.Max(100, ClientSize.Width - 38), 0);
        };
        Disposed += delegate { DisconnectHandoff(); };
        ResetItem(null);
    }

    private static Label LabelFor(Color color)
    {
        return new Label { ForeColor = color, AutoSize = true, UseMnemonic = false, Margin = new Padding(0,2,0,4) };
    }

    internal static Button MakeButton(string caption, bool primary)
    {
        var button = new Button { Text = caption, AutoSize = true, MinimumSize = new Size(0,31),
            FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, Margin = new Padding(0,3,7,4),
            BackColor = primary ? Mint : Color.FromArgb(38,49,67),
            ForeColor = primary ? Color.FromArgb(13,36,35) : Color.White };
        button.FlatAppearance.BorderColor = primary ? Mint : Color.FromArgb(81,98,124);
        return button;
    }

    internal void ConnectHandoff(CraftHandoff channel)
    {
        // The new launch has already replaced the last session's local file.
        // Even if the file couldn't be written, keep Ctrl+V from replacing
        // the target. The player can still paste directly in the dashboard.
        handoff = channel;
        clear.Enabled = true;
        status.Text = channel.Session != null
            ? "After a roll press Ctrl+V here. The latest dashboard records exact matches and asks you to check uncertain ones. Use Ctrl+Alt+C in game for more detail."
            : "Overlay handoff unavailable. Paste rolls directly on Progression in your browser.";
    }

    private void DisconnectHandoff()
    {
        if (handoff != null) handoff.Close();
        handoff = null;
    }

    internal void ReadClipboardItem(bool target = false)
    {
        try { PasteText(Clipboard.GetText(TextDataFormat.UnicodeText), target); }
        catch (ExternalException) { status.Text = "The clipboard is busy. Try pasting again."; }
    }

    internal void PasteText(string text, bool target = false)
    {
        Poe2ClipboardItem parsed;
        if (!Poe2ClipboardItem.TryParse(text, out parsed))
        {
            const string error = "No PoE2 item found. Copy a single English item in the game and paste again.";
            if (handoff != null) status.Text = error;
            else ResetItem(error);
            return;
        }
        if (handoff != null && !target)
        {
            int level;
            if (!new[] { "Magic","Rare" }.Contains(parsed.Rarity, StringComparer.OrdinalIgnoreCase) ||
                !Int32.TryParse(parsed.ItemLevel, out level) || level < 1 || level > 100 ||
                parsed.HasUnidentifiedFlag || parsed.HasCorruptionFlag ||
                parsed.Flags.Contains("Mirrored") || parsed.Flags.Contains("Unmodifiable"))
            {
                status.Text = "Copy one identified, modifiable Magic or Rare item after rolling. Use Paste target to begin another craft.";
                return;
            }
            status.Text = handoff.Post(ItemText(parsed))
                ? "Roll sent to the latest dashboard. View Progression within 10 minutes. If the page was closed, reopen the planner, continue the craft and paste again."
                : "Could not send the roll. Paste the item directly on Progression in your browser.";
            return;
        }
        ShowItem(parsed);
    }

    private static string ItemText(Poe2ClipboardItem parsed)
    {
        return String.Join(Environment.NewLine, parsed.RawText.Replace("\r\n","\n").Replace('\r','\n').Split('\n')
            .TakeWhile(line => !line.TrimStart().StartsWith("Note:", StringComparison.OrdinalIgnoreCase))).Trim();
    }

    internal void ShowItem(Poe2ClipboardItem parsed)
    {
        DisconnectHandoff();
        item = parsed;
        string text = ItemText(parsed);
        heading.Text = item.Name == item.BaseType ? item.Name : item.Name + " / " + item.BaseType;
        summary.Text = String.Join("  ·  ", new[] { item.Rarity, item.ItemClass,
            item.ItemLevel.Length > 0 ? "Item level " + item.ItemLevel : "", String.Join(", ", item.Flags) }
            .Where(s => s.Length>0));
        preview.Text = text;
        clear.Enabled = priceCheck.Enabled = true;
        int level;
        bool gear = new[] { "Normal","Magic","Rare" }.Contains(item.Rarity, StringComparer.OrdinalIgnoreCase)
            && Int32.TryParse(item.ItemLevel, out level) && level >= 1 && level <= 100;
        // A mirrored or corrupted item can still describe the desired affixes.
        // The planner always starts a copy on a separate, modifiable base.
        PlannerText = gear && !item.HasUnidentifiedFlag ? text : null;
        status.Text = item.HasUnidentifiedFlag ? "Identify this item before copying its target modifiers."
            : !gear ? "Planning requires Normal, Magic or Rare gear with an item level. Try Price check."
            : "Set the target tiers, then start from a blank white base or a blue starter. The local planner file includes this copy.";
        UpdateLaunch();
    }

    private void ResetItem(string error)
    {
        DisconnectHandoff();
        item = null;
        PlannerText = null;
        preview.Clear();
        clear.Enabled = priceCheck.Enabled = false;
        heading.Text = "Master Crafter";
        summary.Text = "Paste a finished item to plan a copy, or choose Custom craft to enter your own modifiers.";
        status.Text = error ?? "The planner opens in your browser. Currency quotes use your Price check league.";
        UpdateLaunch();
    }

    internal void UpdateLaunch()
    {
        if (Busy) return;
        launch.Enabled = item == null || PlannerText != null;
        launch.Text = handoff != null ? "Open fresh plan" : PlannerText == null ? "Custom craft" : "Plan a copy";
    }
}
