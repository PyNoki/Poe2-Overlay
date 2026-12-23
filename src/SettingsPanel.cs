using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class SettingsPanel : UserControl
{
    private readonly ShopSettings settings;
    private readonly Func<bool> save;
    private readonly Func<CancellationToken, Task<Version>> check;
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 6 * 60 * 60 * 1000 };
    private readonly Label status = new Label { AutoSize = true, Name = "UpdateStatus" };
    private readonly Button checkNow = new Button { AutoSize = true, Name = "CheckNow", Text = "Check for updates" };
    private CancellationTokenSource pending;
    private Version available;
    private bool automaticCheck;
    public event Action<Version, bool> UpdateAvailable;

    public SettingsPanel(ShopSettings settings, Func<bool> save, Func<CancellationToken, Task<Version>> check)
    {
        this.settings = settings;
        this.save = save;
        this.check = check;
        Dock = DockStyle.Fill;
        AutoScroll = true;
        BackColor = Color.FromArgb(247, 248, 251);
        ForeColor = Color.FromArgb(35, 49, 65);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1,
            Padding = new Padding(18, 14, 18, 16)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(layout);
        layout.Controls.Add(Heading("Updates"));
        layout.Controls.Add(new Label { Text = AppInfo.Name + "  ·  Installed version " + ReleaseChecker.CurrentVersion, AutoSize = true });
        layout.Controls.Add(Preference("AutomaticUpdates", "Check GitHub at startup and every 6 hours",
            () => settings.CheckForUpdates, value => settings.CheckForUpdates = value, StartUpdates));
        status.Margin = new Padding(3, 8, 3, 5);
        status.Text = "No update check yet.";
        layout.Controls.Add(status);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
        checkNow.Padding = new Padding(8, 2, 8, 2);
        checkNow.Click += async delegate { await CheckAsync(false); };
        actions.Controls.Add(checkNow);
        actions.Controls.Add(Link("View releases on GitHub", ReleaseChecker.ReleasesUrl));
        layout.Controls.Add(actions);
        var hint = new Label
        {
            AutoSize = true, Margin = new Padding(3, 6, 3, 12), ForeColor = Color.FromArgb(76, 93, 112),
            Text = "Updates are optional. To upgrade, download Poe2Overlay-Setup.exe, choose Exit in the system tray, then run the installer."
        };
        layout.Controls.Add(hint);
        layout.Controls.Add(Heading("Window and preferences"));
        layout.Controls.Add(Preference("CloseToTray", "Keep running in the system tray when I close the window",
            () => settings.CloseToTray, value => settings.CloseToTray = value, null));
        layout.Controls.Add(Link("Open settings folder", AppInfo.DataDirectory));
        Resize += delegate
        {
            hint.MaximumSize = status.MaximumSize = new Size(Math.Max(150, ClientSize.Width - 60), 0);
        };
        timer.Tick += async delegate { await CheckAsync(true); };
    }

    private static Label Heading(string text)
    {
        return new Label
        {
            AutoSize = true, Text = text, Font = new Font("Segoe UI", 13F, FontStyle.Bold),
            Margin = new Padding(2, 6, 3, 8)
        };
    }

    private CheckBox Preference(string name, string text, Func<bool> get, Action<bool> set, Action changed)
    {
        var option = new CheckBox
        {
            Name = name, Text = text, Checked = get(), AutoSize = true, Margin = new Padding(3, 8, 3, 3)
        };
        option.CheckedChanged += delegate
        {
            bool before = get();
            if (option.Checked == before) return;
            set(option.Checked);
            if (!save())
            {
                set(before);
                option.Checked = before;
                return;
            }
            if (changed != null) changed();
        };
        return option;
    }

    private LinkLabel Link(string text, string destination)
    {
        var link = new LinkLabel
        {
            Text = text, AutoSize = true, LinkColor = Color.FromArgb(15, 91, 147), Margin = new Padding(5, 10, 5, 5)
        };
        link.LinkClicked += delegate
        {
            try
            {
                if (destination == AppInfo.DataDirectory) Directory.CreateDirectory(destination);
                Process.Start(new ProcessStartInfo(destination) { UseShellExecute = true });
                return;
            }
            catch (IOException) { }
            catch (Win32Exception) { }
            catch (UnauthorizedAccessException) { }
            MessageBox.Show(this, "Could not open " + destination, AppInfo.Name);
        };
        return link;
    }

    internal async void StartUpdates()
    {
        timer.Enabled = settings.CheckForUpdates;
        if (timer.Enabled) await CheckAsync(true);
        else if (pending != null && automaticCheck) pending.Cancel();
    }

    internal async Task CheckAsync(bool automatic)
    {
        if (pending != null || (automatic && !settings.CheckForUpdates)) return;
        automaticCheck = automatic;
        pending = new CancellationTokenSource();
        checkNow.Enabled = false;
        status.Text = "Checking GitHub…";
        string result = "Update check cancelled.";
        try
        {
            var newer = await check(pending.Token);
            if (pending.IsCancellationRequested || IsDisposed) return;
            result = "You're up to date. Checked " + DateTime.Now.ToString("g") + ".";
            if (newer != null && (available == null || newer > available))
            {
                available = newer;
                if (UpdateAvailable != null) UpdateAvailable(newer, automatic);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { result = "Could not check GitHub. Try again later."; }
        finally
        {
            pending.Dispose();
            pending = null;
            if (!IsDisposed)
            {
                status.Text = available == null ? result : "Version " + available + " is available on GitHub.";
                status.ForeColor = available == null ? ForeColor : Color.FromArgb(10, 112, 84);
                checkNow.Enabled = true;
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            if (pending != null) pending.Cancel();
        }
        base.Dispose(disposing);
    }
}
