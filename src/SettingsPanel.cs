using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class SettingsPanel : UserControl
{
    private readonly ShopSettings settings;
    private readonly Func<bool> save;
    private readonly Func<CancellationToken, Task<Version>> check;
    private readonly Func<Version, IProgress<int>, CancellationToken, Task<UpdatePackage>> download;
    private readonly Action<UpdatePackage> install;
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 6 * 60 * 60 * 1000 };
    private readonly Label status = new Label { AutoSize = true, Name = "UpdateStatus" };
    private readonly Button checkNow = new Button { AutoSize = true, Name = "CheckNow", Text = "Check for updates" };
    private readonly Button updateNow = new Button
    {
        AutoSize = true, Name = "UpdateNow", Text = "Update now", Enabled = false,
        FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(227, 232, 239)
    };
    private readonly Button cancel = new Button { AutoSize = true, Name = "CancelUpdate", Text = "Cancel", Visible = false };
    private readonly ProgressBar progress = new ProgressBar
    {
        Name = "UpdateProgress", AccessibleName = "Download progress", Dock = DockStyle.Top, Height = 8, Visible = false
    };
    private readonly ComboBox scanKey = KeyPicker("ScanKey", "Scan stash and rewards");
    private readonly ComboBox verifyKey = KeyPicker("VerifyKey", "Verify scanned slot");
    private readonly CheckBox plainScan = new CheckBox
    {
        Name = "PlainScanKey", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(14, 3, 3, 3)
    };
    private readonly Label shortcutHint = new Label
    {
        Name = "ShortcutHint", AutoSize = true, Margin = new Padding(3, 4, 3, 6)
    };
    private bool refreshingShortcuts;
    private CancellationTokenSource pending;
    private Version available;
    private bool automaticCheck;
    private bool installing;
    public event Action<Version, bool> UpdateAvailable;
    public event Action UpdateStarted;
    public event Action ShortcutsChanged;

    public SettingsPanel(ShopSettings settings, Func<bool> save, Func<CancellationToken, Task<Version>> check,
        Func<Version, IProgress<int>, CancellationToken, Task<UpdatePackage>> download = null, Action<UpdatePackage> install = null)
    {
        this.settings = settings;
        this.save = save;
        this.check = check;
        this.download = download;
        this.install = install;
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
        layout.Controls.Add(progress);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
        checkNow.Padding = updateNow.Padding = cancel.Padding = new Padding(8, 2, 8, 2);
        checkNow.Click += async delegate { await CheckAsync(false); };
        updateNow.Click += async delegate { await UpdateAsync(); };
        cancel.Click += delegate
        {
            cancel.Enabled = false;
            status.Text = "Cancelling download…";
            if (pending != null) pending.Cancel();
        };
        actions.Controls.Add(updateNow);
        actions.Controls.Add(checkNow);
        actions.Controls.Add(cancel);
        actions.Controls.Add(Link("View releases on GitHub", ReleaseChecker.ReleasesUrl));
        layout.Controls.Add(actions);
        var hint = new Label
        {
            AutoSize = true, Margin = new Padding(3, 6, 3, 6), ForeColor = Color.FromArgb(76, 93, 112),
            Text = "Update now downloads and verifies the installer. The overlay closes for setup, then reopens here with your settings."
        };
        layout.Controls.Add(hint);
        layout.Controls.Add(Heading("Game shortcuts"));
        layout.Controls.Add(ShortcutControls());
        layout.Controls.Add(shortcutHint);
        layout.Controls.Add(Heading("Window and preferences"));
        var window = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
        window.Controls.Add(Preference("CloseToTray", "Keep running in the system tray when I close the window",
            () => settings.CloseToTray, value => settings.CloseToTray = value, null));
        window.Controls.Add(Link("Open settings folder", AppInfo.DataDirectory));
        layout.Controls.Add(window);
        Resize += delegate
        {
            hint.MaximumSize = status.MaximumSize = shortcutHint.MaximumSize = new Size(Math.Max(150, ClientSize.Width - 60), 0);
        };
        timer.Tick += async delegate { await CheckAsync(true); };
    }

    private static ComboBox KeyPicker(string name, string description)
    {
        return new ComboBox
        {
            Name = name, AccessibleName = description, DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 90, Anchor = AnchorStyles.Left, MaxDropDownItems = 11
        };
    }

    private FlowLayoutPanel ShortcutControls()
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
        row.Controls.Add(new Label { Text = "Scan stash and rewards", AutoSize = true, Anchor = AnchorStyles.Left });
        row.Controls.Add(scanKey);
        row.Controls.Add(new Label
        {
            Text = "Verify slot", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(14, 3, 3, 3)
        });
        row.Controls.Add(verifyKey);
        row.Controls.Add(plainScan);
        foreach (Keys key in OverlayShortcuts.FunctionKeys)
            scanKey.Items.Add(key.ToString());
        ShowShortcuts();
        scanKey.SelectedIndexChanged += ChangeShortcut;
        verifyKey.SelectedIndexChanged += ChangeShortcut;
        plainScan.CheckedChanged += ChangeShortcut;
        return row;
    }

    private void ShowShortcuts(string warning = null)
    {
        refreshingShortcuts = true;
        try
        {
            scanKey.SelectedItem = settings.ScanKey;
            if (verifyKey.Items.Count == 0 || verifyKey.Items.Contains(settings.ScanKey))
            {
                verifyKey.Items.Clear();
                verifyKey.Items.Add(OverlayShortcuts.DefaultVerify);
                foreach (string key in scanKey.Items)
                    if (key != settings.ScanKey) verifyKey.Items.Add(key);
            }
            verifyKey.SelectedItem = settings.VerifyKey;
            plainScan.Text = "Use " + settings.ScanKey + " without Ctrl+Alt";
            plainScan.Checked = settings.ExpeditionF6;
            shortcutHint.ForeColor = warning == null ? Color.FromArgb(76, 93, 112) : Color.Firebrick;
            string verify = settings.VerifyKey == OverlayShortcuts.DefaultVerify ? "An optional verify key" : settings.VerifyKey;
            shortcutHint.Text = warning ?? ("Ctrl+Alt+" + settings.ScanKey + " scans with either setting. F5 is for vendor filters." +
                Environment.NewLine + verify + " sends Ctrl+C once, only over a scanned slot. Ctrl+C still works directly.");
        }
        finally { refreshingShortcuts = false; }
    }

    private void ChangeShortcut(object sender, EventArgs e)
    {
        if (refreshingShortcuts) return;
        string scan = (string)scanKey.SelectedItem;
        string verify = (string)verifyKey.SelectedItem;
        if (scan == null || verify == null)
        {
            ShowShortcuts();
            return;
        }
        if (scan == verify)
        {
            ShowShortcuts(scan + " already verifies a slot. Change Verify slot first to use " + scan + " for scanning.");
            return;
        }
        string previousScan = settings.ScanKey, previousVerify = settings.VerifyKey;
        bool previousPlain = settings.ExpeditionF6;
        if (scan == previousScan && verify == previousVerify && plainScan.Checked == previousPlain) return;
        settings.ScanKey = scan;
        settings.VerifyKey = verify;
        settings.ExpeditionF6 = plainScan.Checked;
        if (!save())
        {
            settings.ScanKey = previousScan;
            settings.VerifyKey = previousVerify;
            settings.ExpeditionF6 = previousPlain;
            ShowShortcuts("Could not save shortcuts. Your previous keys are still in use.");
            return;
        }
        ShowShortcuts();
        if (ShortcutsChanged != null) ShortcutsChanged();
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
        if (IsDisposed || installing || pending != null || (automatic && !settings.CheckForUpdates)) return;
        automaticCheck = automatic;
        pending = new CancellationTokenSource();
        RefreshActions();
        status.Text = "Checking GitHub…";
        status.ForeColor = ForeColor;
        string result = "Update check cancelled.";
        try
        {
            var newer = await check(pending.Token);
            if (pending.IsCancellationRequested || IsDisposed) return;
            if (newer != null && newer <= ReleaseChecker.CurrentVersion) newer = null;
            result = newer == null ? "You're up to date. Checked " + DateTime.Now.ToString("g") + "." :
                "Version " + newer + " is available.";
            if (newer != null) status.ForeColor = Color.FromArgb(10, 112, 84);
            if (available != newer)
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
                status.Text = result;
                RefreshActions();
            }
        }
    }

    private void RefreshActions()
    {
        checkNow.Enabled = !installing && pending == null;
        updateNow.Enabled = checkNow.Enabled && available != null && download != null && install != null;
        updateNow.BackColor = updateNow.Enabled ? Color.FromArgb(10, 112, 84) : Color.FromArgb(227, 232, 239);
    }

    internal async Task UpdateAsync()
    {
        if (IsDisposed || !updateNow.Enabled || pending != null || installing) return;
        automaticCheck = false;
        var request = pending = new CancellationTokenSource();
        RefreshActions();
        progress.Value = 0;
        cancel.Enabled = cancel.Visible = progress.Visible = true;
        status.ForeColor = ForeColor;
        status.Text = "Preparing to download version " + available + "…";
        var reporter = new Progress<int>(percent =>
        {
            // A queued callback may arrive after cancellation, a retry, or shutdown.
            if (pending != request || request.IsCancellationRequested || IsDisposed || installing) return;
            progress.Value = Math.Max(0, Math.Min(100, percent));
            status.Text = progress.Value == 100 ? "Installer verified." :
                "Downloading version " + available + "… " + progress.Value + "%";
        });
        string failure = "Could not download or verify the update. Check for updates again or view releases on GitHub.";
        UpdatePackage package = null;
        try
        {
            package = await download(available, reporter, request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (IsDisposed || package == null) return;
            cancel.Visible = progress.Visible = false;
            status.Text = "Starting the installer…";
            failure = "Could not start the installer. Try again or view releases on GitHub.";
            install(package);
            installing = true;
        }
        catch (OperationCanceledException) { failure = "Download cancelled. You can retry with Update now."; }
        catch (IOException) { }
        catch (HttpRequestException) { }
        catch (Win32Exception) { }
        catch (UnauthorizedAccessException) { failure = "Access denied. Check your permissions and try again."; }
        finally
        {
            pending = null;
            request.Dispose();
            if (package != null && !installing) UpdateDownloader.TryDelete(package.FilePath);
            if (!IsDisposed && !installing)
            {
                cancel.Visible = progress.Visible = false;
                status.Text = failure;
                RefreshActions();
            }
        }
        if (installing && UpdateStarted != null) UpdateStarted();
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
