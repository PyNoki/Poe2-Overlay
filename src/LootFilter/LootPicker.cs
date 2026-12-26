using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Present a single frame at exactly the same coordinates as the game. This
// window owns all mouse input until dismissed, even between two adjacent drops.
internal sealed class LootPicker : Form
{
    private readonly Bitmap frame;
    private readonly Rectangle captureBounds;
    private readonly FilterEntry[] catalog;
    private readonly CancellationTokenSource request = new CancellationTokenSource();
    private readonly Panel bar = new Panel { BackColor = LootTheme.Bg };
    private readonly Label title = LootTheme.Label("Pick loot", 12, true);
    private readonly Label note = LootTheme.Label("Snapshot  ·  Game still running", 8.5f);
    private readonly Label hint = LootTheme.Label("Reading visible labels…", 9.5f);
    private readonly Button rescan = LootTheme.Button("Rescan"), editor = LootTheme.Button("Editor"),
        cancel = LootTheme.Button("Esc   ×");
    private LootScreenHit hover;
    private Point? start, queued;
    private Point queuedDown;
    private Rectangle region;
    private bool busy, readingBox;
    private float scale;
    internal LootScreenHit[] Hits { get; private set; }
    internal FilterEntry Picked { get; private set; }

    // The caller owns the original bitmap for the duration of the dialog.
    internal LootPicker(Bitmap frame, Point location, FilterEntry[] catalog)
    {
        this.frame = frame;
        this.catalog = catalog;
        Hits = new LootScreenHit[0];
        Text = "Pick loot  ·  " + AppInfo.Name;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = LootTheme.Bg;
        captureBounds = new Rectangle(location, frame.Size);
        Bounds = captureBounds;
        Cursor = Cursors.Cross;
        bar.Cursor = Cursors.Default;
        bar.Controls.AddRange(new Control[] { title, note, hint, rescan, editor, cancel });
        Controls.Add(bar);
        title.ForeColor = LootTheme.Mint;
        note.ForeColor = LootTheme.Muted;
        hint.AutoSize = false;
        hint.AutoEllipsis = true;
        hint.TextAlign = ContentAlignment.MiddleLeft;
        rescan.DialogResult = DialogResult.Retry;
        editor.DialogResult = DialogResult.OK;
        editor.Click += delegate { if (Hits.Length > 0) Picked = Hits[0].Entry; };
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        bar.Paint += delegate(object sender, PaintEventArgs e)
        {
            ControlPaint.DrawBorder(e.Graphics, bar.ClientRectangle, LootTheme.Edge, ButtonBorderStyle.Solid);
            using (var pen = new Pen(LootTheme.Mint, Px(2)))
                e.Graphics.DrawLine(pen, 1, 1, 1, bar.Height - 2);
        };
        Deactivate += delegate { if (Visible && DialogResult == DialogResult.None) DialogResult = DialogResult.Abort; };
        SetBar();
    }

    private int Px(float units) { return (int)Math.Round(units * scale); }

    private void SetBar()
    {
        scale = Math.Min(Math.Max(1f, DeviceDpi / 96f), frame.Width / 640f);
        int width = Math.Min(frame.Width - Px(24), Px(818)), height = Px(68);
        var area = new Rectangle((frame.Width - width) / 2, Px(15), width, height);
        var lower = new Rectangle(area.X, frame.Height - height - area.Y, width, height);
        if (Hits.Count(h => area.IntersectsWith(h.Bounds)) > Hits.Count(h => lower.IntersectsWith(h.Bounds)))
            area = lower;
        bar.Bounds = area;
        title.Location = new Point(Px(16), Px(10));
        note.Location = new Point(Px(16), Px(37));
        cancel.SetBounds(width - Px(78), Px(17), Px(65), Px(34));
        editor.SetBounds(cancel.Left - Px(72), cancel.Top, Px(65), cancel.Height);
        rescan.SetBounds(editor.Left - Px(83), cancel.Top, Px(76), cancel.Height);
        hint.SetBounds(Px(202), 0, rescan.Left - Px(216), height);
    }

    internal DialogResult Pick()
    {
        Shown += delegate
        {
            // Moving to a monitor with another DPI can resize a form on first show.
            Bounds = captureBounds;
            SetBar();
            Read(Rectangle.Empty);
        };
        return ShowDialog();
    }

    private async void Read(Rectangle selection)
    {
        var token = request.Token;
        busy = true;
        readingBox = !selection.IsEmpty;
        region = selection;
        hint.ForeColor = LootTheme.Text;
        hint.Text = readingBox ? "Reading the selected label…" : "Reading visible labels…";
        Invalidate();
        try
        {
            // GDI+ cannot paint an image while OCR has it locked. The worker
            // owns this copy until recognition completes, including after Esc.
            var copy = readingBox ? frame.Clone(selection, frame.PixelFormat) : (Bitmap)frame.Clone();
            var results = await Task.Run(async delegate
            {
                using (copy)
                {
                    if (selection.IsEmpty) return await LootScreenReader.ReadAsync(copy, catalog, token);
                    var entry = await LootScreenReader.ReadRegionAsync(copy,
                        new Rectangle(Point.Empty, copy.Size), catalog, token);
                    return entry == null ? new LootScreenHit[0] : new[] { new LootScreenHit(selection, entry) };
                }
            });
            if (token.IsCancellationRequested || IsDisposed || !Visible || DialogResult != DialogResult.None) return;
            busy = readingBox = false;
            region = Rectangle.Empty;
            if (!selection.IsEmpty)
            {
                // A crop must not replace a conflicting name from the full read.
                if (results.Length == 1 && !Hits.Any(h => h.Bounds.IntersectsWith(selection) &&
                    h.Entry.Key != results[0].Entry.Key))
                    Choose(results[0]);
                else Warn("No single match. Drag a tight box around the full name.");
                return;
            }
            SetHits(results);
            if (queued.HasValue) ClickLabel(queuedDown, queued.Value);
        }
        catch (Exception error)
        {
            if (token.IsCancellationRequested || IsDisposed) return;
            busy = readingBox = false;
            region = Rectangle.Empty;
            Warn(error is InvalidOperationException && error.Message.StartsWith("Windows text recognition")
                ? error.Message : "Could not read labels. Try Rescan or open the editor.");
        }
    }

    internal void SetHits(LootScreenHit[] results)
    {
        Hits = results;
        SetBar();
        if (Hits.Length == 0) Warn("No matches. Drag a box around one name or rescan.");
        else
        {
            title.Text = "Pick loot   ·   " + Hits.Length;
            editor.Text = "View list";
            hint.Text = hint.Width < Px(280) ? "Click a highlighted label or drag around a missed name." :
                "Click a highlighted label to edit it.\nDrag around a missed name to read it.";
            hint.ForeColor = LootTheme.Text;
        }
        SetHover(PointToClient(Cursor.Position));
        Invalidate();
    }

    private void Warn(string message)
    {
        hint.ForeColor = LootTheme.Gold;
        hint.Text = message;
        Invalidate();
    }

    internal static LootScreenHit HitAt(LootScreenHit[] hits, Point point)
    {
        LootScreenHit found = null;
        foreach (var hit in hits)
        {
            if (!hit.Bounds.Contains(point)) continue;
            if (found != null && found.Entry.Key != hit.Entry.Key) return null;
            found = hit;
        }
        return found;
    }

    private void SetHover(Point point)
    {
        var next = bar.Bounds.Contains(point) ? null : HitAt(Hits, point);
        if (next == hover) return;
        hover = next;
        Cursor = next == null ? Cursors.Cross : Cursors.Hand;
        Invalidate();
    }

    internal static LootScreenHit ClickTarget(LootScreenHit[] hits, Point down, Point up)
    {
        var match = HitAt(hits, down);
        return match != null && match == HitAt(hits, up) ? match : null;
    }

    private void ClickLabel(Point down, Point up)
    {
        if (busy)
        {
            queuedDown = down;
            queued = up;
            hint.Text = "Checking the clicked label…";
            return;
        }
        var match = ClickTarget(Hits, down, up);
        if (match == null) Warn("No clear match here. Drag a box around one full name.");
        else Choose(match);
    }

    private void Choose(LootScreenHit match)
    {
        if (DialogResult != DialogResult.None || request.IsCancellationRequested) return;
        Picked = match.Entry;
        DialogResult = DialogResult.OK;
    }

    internal static Rectangle DragBox(Point a, Point b, Size size)
    {
        var box = Rectangle.Intersect(new Rectangle(Point.Empty, size), Rectangle.FromLTRB(
            Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
        return box.Width >= 12 && box.Height >= 8 ? box : Rectangle.Empty;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || readingBox) return;
        queued = null;
        start = e.Location;
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (readingBox) return;
        if (start.HasValue && !busy)
        {
            region = DragBox(start.Value, e.Location, frame.Size);
            Invalidate();
        }
        SetHover(e.Location);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture && start.HasValue)
        {
            start = null;
            region = Rectangle.Empty;
            Invalidate();
        }
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!start.HasValue) SetHover(new Point(-1, -1));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Right) { DialogResult = DialogResult.Cancel; return; }
        if (e.Button != MouseButtons.Left || !start.HasValue) return;
        var down = start.Value;
        start = null;
        Capture = false;
        region = Rectangle.Empty;
        Invalidate();
        if (!ClientRectangle.Contains(e.Location) || bar.Bounds.Contains(e.Location)) return;
        var box = DragBox(down, e.Location, frame.Size);
        if (!box.IsEmpty)
        {
            if (busy) { Warn("Wait for the scan to finish before drawing a box."); return; }
            if (box.Height > 240 || box.Width > 2200) { Warn("Draw a smaller box around a single name."); return; }
            Read(box);
        }
        else ClickLabel(down, e.Location);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.DrawImageUnscaled(frame, 0, 0);
        using (var shade = new SolidBrush(Color.FromArgb(78, 12, 9, 21)))
            g.FillRectangle(shade, ClientRectangle);
        foreach (var item in Hits)
        {
            var b = item.Bounds;
            g.DrawImage(frame, b, b, GraphicsUnit.Pixel);
            DrawBrackets(g, b, item == hover ? LootTheme.Gold : LootTheme.Mint);
        }
        if (!region.IsEmpty)
        {
            using (var pen = new Pen(LootTheme.Gold, Px(2)) { DashStyle = DashStyle.Dash })
            using (var tint = new SolidBrush(Color.FromArgb(45, LootTheme.Gold)))
            {
                g.FillRectangle(tint, region);
                g.DrawRectangle(pen, region);
            }
        }
        else if (hover != null) DrawName(g);
        base.OnPaint(e);
    }

    private void DrawBrackets(Graphics g, Rectangle bounds, Color color)
    {
        var b = Rectangle.Inflate(bounds, 3, 2);
        int d = Math.Min(Px(10), b.Height / 3);
        using (var edge = new Pen(Color.FromArgb(139, color)))
        using (var corner = new Pen(color, Math.Max(2, Px(2))))
        {
            g.DrawRectangle(edge, b);
            for (int i = 0; i < 4; i++)
            {
                int dx = i % 2 == 0 ? 1 : -1, dy = i < 2 ? 1 : -1;
                int x = dx == 1 ? b.Left : b.Right, y = dy == 1 ? b.Top : b.Bottom;
                g.DrawLines(corner, new[] { new Point(x + dx * d, y), new Point(x, y), new Point(x, y + dy * d) });
            }
        }
    }

    private void DrawName(Graphics g)
    {
        string text = "Edit    " + hover.Entry.Name;
        int width = Math.Min(ClientSize.Width - 12, TextRenderer.MeasureText(text, hint.Font).Width + Px(22));
        int height = hint.Font.Height + Px(14);
        var box = NameBox(hover.Bounds, new Size(width, height), ClientRectangle, bar.Bounds, Hits, Px(10));
        if (box.IsEmpty) return;
        using (var brush = new SolidBrush(LootTheme.Gold)) g.FillRectangle(brush, box);
        TextRenderer.DrawText(g, text, hint.Font, box, LootTheme.Bg, TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }

    internal static Rectangle NameBox(Rectangle label, Size text, Rectangle screen, Rectangle toolbar,
        LootScreenHit[] hits, int gap)
    {
        int x = Math.Max(4, Math.Min(screen.Right - text.Width - 4, label.Left + (label.Width - text.Width) / 2));
        int y = Math.Max(4, Math.Min(screen.Bottom - text.Height - 4, label.Top + (label.Height - text.Height) / 2));
        var positions = new[] {
            new Point(label.Right + gap, y), new Point(label.Left - gap - text.Width, y),
            new Point(x, label.Top - gap - text.Height), new Point(x, label.Bottom + gap)
        };
        foreach (var position in positions)
        {
            var box = new Rectangle(position, text);
            if (screen.Contains(box) && !toolbar.IntersectsWith(box) &&
                !hits.Any(h => Rectangle.Inflate(h.Bounds, 4, 3).IntersectsWith(box))) return box;
        }
        return Rectangle.Empty;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            request.Cancel();
            request.Dispose();
        }
        base.Dispose(disposing);
    }
}
