using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;

internal sealed partial class DeskWindow
{
    private readonly Panel rail = new Panel { BackColor = DeskTheme.Rail };
    private readonly DeskBanner banner = new DeskBanner();
    private readonly DeskCard surface = new DeskCard();
    private readonly ToolTip tips = new ToolTip();
    private readonly Label[] groups = new Label[2];
    private readonly DeskNav[] navigation = new DeskNav[9];
    private Control[] pages;
    private DeskNav loot, paste, version;
    private PictureBox mark;
    private Label title;
    private bool ready;
    internal DeskTab SelectedPage { get; private set; }

    private DeskNav Nav(string name, string glyph, Action click)
    {
        var button = new DeskNav { Text = name, Glyph = glyph, AccessibleName = name };
        button.Click += delegate { click(); };
        rail.Controls.Add(button);
        tips.SetToolTip(button, name);
        return button;
    }

    private void BuildShell()
    {
        BackColor = DeskTheme.Canvas;
        ForeColor = DeskTheme.Ink;
        DoubleBuffered = true;
        MinimumSize = new Size(754, 554);
        var work = Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize = new Size(Math.Min(1160, work.Width - 46), Math.Min(742, work.Height - 70));
        Controls.Add(rail);
        Controls.Add(banner);
        Controls.Add(surface);
        rail.Paint += delegate(object sender, PaintEventArgs e) {
            using (var line = new Pen(DeskTheme.Stroke))
            {
                e.Graphics.DrawLine(line, rail.Width - 1, 0, rail.Width - 1, rail.Height);
                e.Graphics.DrawLine(line, 16, version.Top - 5, rail.Width - 17, version.Top - 5);
            }
        };

        using (var icon = new Icon(Icon, 40, 40))
            mark = new PictureBox { Image = icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom };
        title = new Label { Text = AppInfo.Name, ForeColor = DeskTheme.Ink, TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI Semibold", 15.5f), AutoSize = false };
        rail.Controls.AddRange(new Control[] { mark, title });
        for (int i = 0; i < groups.Length; i++)
        {
            groups[i] = new Label { AutoSize = false, Text = i == 0 ? "TRADE" : "IN GAME",
                ForeColor = DeskTheme.Muted, Font = new Font("Segoe UI Semibold", 8.3f), TextAlign = ContentAlignment.MiddleLeft };
            rail.Controls.Add(groups[i]);
        }

        pages = new Control[] { Presets, Price, Favorites, Seller, Infusions, Expedition, Hotkeys, Settings, new DebugLogPanel(preferences) };
        string[] icons = { "\uE71C", "\uE721", "\uE734", "\uE8BD", "\uE945", "\uE7C1", "\uE765", "\uE713", "\uE9D5" };
        for (int i = 0; i < pages.Length; i++)
        {
            DeskTab page = (DeskTab)i;
            var control = pages[i];
            if (control is ScrollableControl) DeskTheme.Dark(control);
            control.Visible = false;
            control.AccessibleName = DeskBanner.Titles[i];
            control.Dock = DockStyle.Fill;
            navigation[i] = Nav(control.AccessibleName, icons[i], () => SelectTab(page));
            navigation[i].Name = "NavigateTo" + page;
            if (page == DeskTab.Vendor)
            {
                control.Dock = DockStyle.None;
                Controls.Add(control);
            }
            else surface.Controls.Add(control);
        }
        loot = Nav("Loot filter", "\uE8B7", delegate { if (LootEditorRequested != null) LootEditorRequested(); });
        loot.Name = "OpenLootFilter";
        loot.External = true;
        paste = Nav("Paste item", "\uE77F", PasteItem);
        paste.Name = "PasteItem";
        paste.KeyHint = "Ctrl+V";
        tips.SetToolTip(paste, "Paste a copied item into Price check (Ctrl+V)");
        version = Nav("v" + ReleaseChecker.CurrentVersion, "\uE946", () => SelectTab(DeskTab.Settings));
        version.Small = true;
        Settings.UpdateAvailable += delegate(Version newer, bool automatic) {
            version.Text = newer == null ? "v" + ReleaseChecker.CurrentVersion : "Update to v" + newer;
            version.AccessibleName = version.Text;
            tips.SetToolTip(version, version.Text);
            version.Glyph = newer == null ? "\uE946" : "\uE896";
            version.UpdateReady = newer != null;
            navigation[(int)DeskTab.Settings].UpdateReady = newer != null;
            version.Invalidate();
            navigation[(int)DeskTab.Settings].Invalidate();
        };
        Disposed += delegate { tips.Dispose(); mark.Image.Dispose(); };
        ready = true;
        SelectTab(DeskTab.Vendor);
        Resize += delegate { ArrangeShell(); };
        ArrangeShell();
    }

    private void ArrangeShell()
    {
        if (!ready || WindowState == FormWindowState.Minimized) return;
        int w = ClientSize.Width, h = ClientSize.Height;
        bool slim = w < 990, shortWindow = h < 650;
        int sidebar = slim ? 68 : 220;
        int gap = slim || shortWindow ? 13 : 28;
        int header = shortWindow ? 94 : Math.Min(182, h / 4);
        rail.SetBounds(0, 0, sidebar, h);
        title.Visible = !slim;
        mark.SetBounds(slim ? 16 : 21, shortWindow ? 10 : 22, 36, 36);
        title.SetBounds(65, mark.Top - 2, 151, 40);
        int top = shortWindow ? 52 : 82;
        int group = shortWindow || slim ? 4 : 29;
        int row = Math.Min(47, (h - top - 2 * group - 65) / 11);
        for (int i = 0; i < groups.Length; i++)
        {
            groups[i].Visible = group > 4;
            groups[i].SetBounds(27, i == 0 ? top : top + group + 4 * row + 6, sidebar - 30, group);
        }
        int at = top + group;
        var buttons = new[] { navigation[0], navigation[1], navigation[2], navigation[3],
            navigation[4], navigation[5], loot, paste, navigation[6], navigation[7], navigation[8] };
        for (int i = 0; i < buttons.Length; i++)
        {
            if (i == 4) at += group + 8;
            if (i == 7) at = h - 4 * row - 50;
            buttons[i].Compact = slim;
            buttons[i].SetBounds(slim ? 8 : 13, at, sidebar - (slim ? 17 : 27), row - 2);
            at += row;
        }
        version.Compact = slim;
        version.SetBounds(slim ? 8 : 13, h - 43, sidebar - (slim ? 17 : 27), 36);
        rail.Invalidate(true);
        banner.SetBounds(sidebar, 0, w - sidebar, header);
        banner.Gutter = gap;
        surface.Bounds = Presets.Bounds = new Rectangle(sidebar + gap, header, w - sidebar - 2 * gap, h - header - gap);
    }

    public void SelectTab(DeskTab tab)
    {
        int next = (int)tab;
        if (SelectedPage == DeskTab.Price && tab != DeskTab.Price) Price.CancelLookup();
        if (SelectedPage == DeskTab.Favorites && tab != DeskTab.Favorites) Favorites.CancelLookup();
        SelectedPage = tab;
        surface.SuspendLayout();
        for (int i = 0; i < pages.Length; i++)
        {
            if (i != next) pages[i].Visible = false;
            navigation[i].Selected = i == next;
            navigation[i].Invalidate();
        }
        surface.Visible = tab != DeskTab.Vendor;
        pages[next].Visible = true;
        surface.ResumeLayout(true);
        if (tab == DeskTab.Diagnostics) ((DebugLogPanel)pages[next]).RefreshLog();
        banner.Page = tab;
        banner.AccessibleName = DeskBanner.Titles[next];
        banner.Invalidate();
    }
}

internal sealed class DeskNav : Button
{
    internal bool Compact, Selected, External, Small, UpdateReady;
    internal string Glyph, KeyHint;
    private bool hot;
    private static readonly Font Title = new Font("Segoe UI", 10.5f);
    private static readonly Font Chosen = new Font("Segoe UI Semibold", 10.5f);
    private static readonly Font Caption = new Font("Segoe UI", 9f);

    internal DeskNav()
    {
        DoubleBuffered = true;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        ResizeRedraw = true;
    }

    protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; base.OnMouseLeave(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(DeskTheme.Rail);
        Color fill = Selected ? DeskTheme.Selection : hot ? DeskTheme.Raised : DeskTheme.Rail;
        Color ink = UpdateReady ? DeskTheme.Mint : Selected ? Color.FromArgb(231, 211, 255) :
            Small ? DeskTheme.Muted : Color.FromArgb(226, 219, 240);
        DeskTheme.Box(g, ClientRectangle, 8, fill, Focused && ShowFocusCues ? DeskTheme.Accent : fill);
        var center = DeskTheme.Line | TextFormatFlags.HorizontalCenter;
        TextRenderer.DrawText(g, Glyph, DeskTheme.Symbols, new Rectangle(Compact ? Width/2 - 11 : 11, 0, 22, Height),
            Selected ? DeskTheme.Accent : ink, center);
        if (Compact) return;
        int tail = KeyHint != null ? 54 : External ? 32 : 8;
        TextRenderer.DrawText(g, Text, Small ? Caption : Selected ? Chosen : Title,
            new Rectangle(43, 0, Width - tail - 43, Height), ink, DeskTheme.Line);
        if (External || KeyHint != null)
            TextRenderer.DrawText(g, KeyHint ?? "\uE8A7", External ? DeskTheme.Symbols : Caption,
                new Rectangle(Width - tail, 0, tail-10, Height), DeskTheme.Muted, center);
    }
}

internal sealed class DeskBanner : Control
{
    internal DeskTab Page;
    internal int Gutter;
    internal static readonly string[] Titles = { "Vendor filters", "Price check", "Price favorites", "Chat Seller",
        "Infusions", "Rewards", "Hotkeys", "Settings", "Debug Log" };
    private static readonly string[] Hints = {
        "Keep your shop searches ready to paste in game.",
        "Look up a copied item and compare trade listings.",
        "Track prices for your saved bases and currencies.",
        "Prepare a listing and manage your trade channels.",
        "Arrange buff rings and resource counters around your character.",
        "Review your latest loot, stash or reward scan.",
        "Choose shortcuts for the overlay and your trade browser.",
        "Manage updates, shortcuts and window preferences.",
        "Review activity from this session and export a report."
    };
    private static readonly Font Heading = new Font("Segoe UI Semibold", 29f);
    private static readonly Font Compact = new Font("Segoe UI Semibold", 21f);
    private static readonly Font Category = new Font("Segoe UI Semibold", 8.4f);
    private static readonly Font Detail = new Font("Segoe UI", 11.25f);
    private readonly Bitmap castle = ReadArt("Moonrise.png"), relics = ReadArt("Relics.png");

    internal DeskBanner()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = DeskTheme.Canvas;
        AccessibleRole = AccessibleRole.StaticText;
    }

    private static Bitmap ReadArt(string name)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var bitmap = new Bitmap(stream)) return new Bitmap(bitmap);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { castle.Dispose(); relics.Dispose(); }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 10 || Height < 10) return;
        var g = e.Graphics;
        bool compact = Height < 130;
        bool crystal = Page == DeskTab.Infusions || Page == DeskTab.Expedition;
        bool coin = Page == DeskTab.Price || Page == DeskTab.Favorites || Page == DeskTab.Seller;
        var art = crystal || coin ? relics : castle;
        int band = art == castle ? art.Height : art.Height / 3;
        int span = Math.Min(Width, (int)(Height * (art == castle ? 5.5 : 3.1)));
        int height = Math.Min(band - 6, art.Width * Height / span);
        int off = (coin ? band : 0) + (band - height) / 2;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(art, new Rectangle(Width - span, 0, span, Height), 0, off, art.Width, height, GraphicsUnit.Pixel);
        var fade = Color.FromArgb(0, DeskTheme.Canvas);
        int begin = Math.Max(Width - span, Width * 32 / 100);
        var left = new Rectangle(begin, 0, Math.Max(1, Width * 39 / 100), Height);
        using (var solid = new SolidBrush(DeskTheme.Canvas)) g.FillRectangle(solid, 0, 0, begin, Height);
        using (var gradient = new LinearGradientBrush(left, DeskTheme.Canvas, fade, 0f))
        {
            gradient.WrapMode = WrapMode.TileFlipXY;
            g.FillRectangle(gradient, left);
        }
        var footer = new Rectangle(0, Height/2, Width, Height - Height/2);
        using (var gradient = new LinearGradientBrush(footer, fade, DeskTheme.Canvas, 90f))
        {
            gradient.WrapMode = WrapMode.TileFlipXY;
            g.FillRectangle(gradient, footer);
        }
        var ink = DeskTheme.Ink;
        if (!compact)
            TextRenderer.DrawText(g, "◆   P A T H   O F   E X I L E   2", Category, new Rectangle(Gutter, Height/2 - 56, Width, 20),
                DeskTheme.Accent, DeskTheme.Line);
        TextRenderer.DrawText(g, Titles[(int)Page], compact ? Compact : Heading,
            new Rectangle(Gutter, Height / 2 - (compact ? 39 : 34), Width - Gutter, compact ? 42 : 56), ink, DeskTheme.Line);
        TextRenderer.DrawText(g, Hints[(int)Page], Detail, new Rectangle(Gutter, Height/2 + (compact ? 5 : 26), Width-2*Gutter, 25),
            Color.FromArgb(224, 216, 235), DeskTheme.Line);
    }
}
