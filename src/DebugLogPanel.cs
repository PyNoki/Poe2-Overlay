using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

internal sealed class DebugLogPanel : UserControl
{
    private readonly ShopSettings settings;
    private readonly Timer refresh = new Timer { Interval = 400 };
    private readonly TextBox output = new TextBox
    {
        Name = "LogEntries", AccessibleName = "Session log", Dock = DockStyle.Fill,
        ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical,
        BorderStyle = BorderStyle.None, Font = new Font("Consolas", 10),
        BackColor = Color.FromArgb(25, 37, 51), ForeColor = Color.FromArgb(228, 239, 248)
    };
    private readonly Label hint = new Label { AutoSize = true };
    private readonly Label status = new Label { AutoSize = true, Margin = new Padding(9, 10, 0, 0) };
    private readonly Label count = new Label { AutoSize = true, Anchor = AnchorStyles.Right };
    private readonly Button copy = ActionButton("CopyLog", "Copy log");
    private readonly Button save = ActionButton("SaveLog", "Save as…");
    private readonly Button clear = ActionButton("ClearLog", "Clear log");
    private int revision = -1;

    internal DebugLogPanel(ShopSettings settings)
    {
        this.settings = settings;
        Dock = DockStyle.Fill;
        BackColor = Color.FromArgb(247, 248, 251);
        ForeColor = Color.FromArgb(35, 49, 65);
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5, Padding = new Padding(16, 14, 16, 12)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int row = 0; row < 5; row++)
            layout.RowStyles.Add(row == 2 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label
        {
            Text = "Session log", AutoSize = true, Font = new Font("Segoe UI", 13, FontStyle.Bold)
        }, 0, 0);
        count.ForeColor = status.ForeColor = Color.FromArgb(0, 105, 116);
        layout.Controls.Add(count, 1, 0);
        hint.Margin = new Padding(3, 5, 3, 12);
        layout.Controls.Add(hint, 0, 1);
        layout.SetColumnSpan(hint, 2);

        var well = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10), BackColor = output.BackColor };
        well.Controls.Add(output);
        layout.Controls.Add(well, 0, 2);
        layout.SetColumnSpan(well, 2);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 7, 0, 4) };
        copy.BackColor = Color.FromArgb(15, 91, 147);
        copy.ForeColor = Color.White;
        copy.FlatStyle = FlatStyle.Flat;
        copy.FlatAppearance.BorderSize = 0;
        copy.Click += delegate
        {
            status.Text = OverlayApp.TrySetClipboardText(DebugLog.Export()) ? "Copied to clipboard." : "Clipboard busy. Try again.";
        };
        save.Click += delegate { SaveLog(); };
        clear.Click += delegate
        {
            DebugLog.Clear();
            output.DeselectAll();
            RefreshLog();
            status.Text = "Log cleared.";
        };
        actions.Controls.AddRange(new Control[] { copy, save, clear, status });
        layout.Controls.Add(actions, 0, 3);
        layout.SetColumnSpan(actions, 2);
        var privacy = new Label
        {
            Text = "The last " + DebugLog.Capacity + " events stay in memory until you exit. Nothing is uploaded.",
            AutoSize = true, ForeColor = Color.FromArgb(76, 93, 112)
        };
        layout.Controls.Add(privacy, 0, 4);
        layout.SetColumnSpan(privacy, 2);
        Controls.Add(layout);
        refresh.Tick += delegate { if (Visible && revision != DebugLog.Revision) RefreshLog(); };
        VisibleChanged += delegate
        {
            refresh.Enabled = Visible;
            if (Visible) RefreshLog();
        };
        RefreshLog();
    }

    private static Button ActionButton(string name, string text)
    {
        return new Button { Name = name, Text = text, AutoSize = true, Padding = new Padding(10, 2, 10, 2) };
    }

    internal void RefreshLog()
    {
        hint.Text = "Focus PoE2 and press " + OverlayShortcuts.ScanLabel(settings) +
            " for stash prices. " + settings.VendorKey + " opens vendor filters." + Environment.NewLine +
            "Reproduce the issue, then use Copy log to share the events.";
        if (output.Focused && output.SelectionLength > 0) return;
        int size;
        string entries = DebugLog.Snapshot(out size, out revision);
        count.Text = size + (size == 1 ? " event" : " events") + "   ·   v" + AppInfo.Version;
        clear.Enabled = copy.Enabled = save.Enabled = size > 0;
        output.Text = size == 0 ? "Waiting for activity in PoE2…" : entries;
        output.SelectionStart = output.TextLength;
        output.ScrollToCaret();
        status.Text = "";
    }

    private void SaveLog()
    {
        using (var dialog = new SaveFileDialog
        {
            Title = "Save debug log", Filter = "Text file (*.txt)|*.txt",
            FileName = "Poe2Overlay-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt",
            RestoreDirectory = true
        })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(dialog.FileName, DebugLog.Export());
                status.Text = "Log saved.";
            }
            catch (IOException) { status.Text = "Save failed. Try another folder."; }
            catch (UnauthorizedAccessException) { status.Text = "Choose a writable folder."; }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) refresh.Dispose();
        base.Dispose(disposing);
    }
}
