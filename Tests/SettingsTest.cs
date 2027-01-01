using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class SettingsTest
{
    private static void Check(bool actual, string reason)
    {
        if (!actual) throw new InvalidOperationException(reason);
    }

    private static void Profile(string root)
    {
        string legacy = Path.Combine(root, "PoE2ShopDesk.settings.xml");
        string path = Path.Combine(root, "profile", "settings.xml");
        var fresh = ShopSettings.LoadProfile(path, root);
        Check(fresh.CheckForUpdates && fresh.CloseToTray && fresh.Presets.Count > 0, "First run");
        Check(fresh.ScanKey == "F6" && fresh.VerifyKey == "Ctrl+C" && fresh.VendorKey == "F5" && fresh.SellerKey == "Space" &&
            fresh.SellerPauseKey == "Ctrl+Space" && OverlayShortcuts.ScanLabel(fresh) == "F6 or Ctrl+Alt+F6", "Default game shortcuts");
        const string xml = "<ShopSettings><League>Example</League><ShowGameButton>true</ShowGameButton><ShowPurpleMatches>true</ShowPurpleMatches>" +
            "<ExpeditionF6>false</ExpeditionF6></ShopSettings>";
        File.WriteAllText(legacy, xml);
        var migrated = ShopSettings.LoadProfile(path, root);
        Check(migrated.CheckForUpdates && migrated.CloseToTray && migrated.ShowGameButton &&
            migrated.League == "Example" && File.ReadAllText(path) == xml, "Legacy migration");
        Check(!migrated.ExpeditionF6 && migrated.ScanKey == "F6" && migrated.VerifyKey == "Ctrl+C" &&
            OverlayShortcuts.ScanLabel(migrated) == "Ctrl+Alt+F6", "Legacy profile re-enabled plain F6");
        migrated.CheckForUpdates = migrated.CloseToTray = false;
        migrated.League = "New";
        Check(migrated.SellerKey == "Space" && migrated.SellerPauseKey == "Ctrl+Space" &&
            migrated.VendorKey == "F5", "Legacy shortcut migration");
        migrated.ScanKey = "F5";
        migrated.VendorKey = "Ctrl+Alt+F9";
        migrated.SellerKey = "F11";
        migrated.SellerPauseKey = "Ctrl+Alt+L";
        migrated.VerifyKey = "F1";
        migrated.Save(path);
        Check(!File.ReadAllText(path).Contains("ShowPurpleMatches"), "Obsolete vendor setting retained");
        var saved = ShopSettings.LoadProfile(path, root);
        Check(!saved.CheckForUpdates && !saved.CloseToTray && saved.League == "New" &&
            File.ReadAllText(legacy) == xml, "New settings take priority and preserve original");
        Check(!saved.ExpeditionF6 && saved.ScanKey == "F5" && saved.VerifyKey == "F1" &&
            saved.SellerKey == "F11" && saved.SellerPauseKey == "Ctrl+Alt+L" && saved.VendorKey == "Ctrl+Alt+F9" &&
            OverlayShortcuts.ScanLabel(saved) == "Ctrl+Alt+F5", "Shortcut round trip");
    }

    private static void InvalidShortcuts(string root)
    {
        foreach (string invalid in new[] { null, "", "F12", "112", "Ctrl+C", "Alt+F1", "F1, F2", "A" })
            Check(OverlayShortcuts.FunctionKey(invalid) == Keys.None, "Accepted invalid function key " + invalid);
        string path = Path.Combine(root, "shortcuts.xml");
        const string format = "<ShopSettings><ScanKey>{0}</ScanKey><VerifyKey>{1}</VerifyKey></ShopSettings>";
        File.WriteAllText(path, String.Format(format, "F5", "Alt+F1"));
        var invalidKeys = ShopSettings.Load(path);
        Check(invalidKeys.ScanKey == "F6" && invalidKeys.VerifyKey == "Ctrl+C", "Invalid profile shortcuts");
        File.WriteAllText(path, String.Format(format, " f9 ", "F9"));
        var duplicate = ShopSettings.Load(path);
        Check(duplicate.ScanKey == "F9" && duplicate.VerifyKey == "Ctrl+C", "Duplicate after normalization");
        File.WriteAllText(path, String.Format(format, "F12", "F6"));
        var fallback = ShopSettings.Load(path);
        Check(fallback.ScanKey == "F6" && fallback.VerifyKey == "Ctrl+C", "Collision with fallback scan key");
        foreach (var binding in OverlayShortcuts.SellerKeys)
            Check(OverlayShortcuts.Key(binding) != Keys.None, "Missing key mapping " + binding);
        foreach (var binding in OverlayShortcuts.SellerPauseKeys)
            Check(OverlayShortcuts.Key(binding) != Keys.None, "Missing pause key mapping " + binding);
        Check(OverlayShortcuts.Key("Ctrl+Space") == Keys.Space && OverlayShortcuts.Modifiers("Ctrl+Space") == 2u &&
            OverlayShortcuts.Modifiers("Space") == 0u && OverlayShortcuts.Modifiers("Ctrl+Alt+L") == 3u &&
            OverlayShortcuts.Conflict("F6", "Ctrl+C", "F5", "Space", "Ctrl+Space") == null, "Default pause chord");
        foreach (string invalid in new[] { null, "Enter", "A", "Ctrl+Alt+P", "Ctrl+Alt+C", "Ctrl+Alt+K", "Ctrl+Alt+V", "Ctrl+Alt+J", "F12" })
        {
            var rejected = new ShopSettings { SellerKey = invalid, VendorKey = invalid, SellerPauseKey = invalid };
            OverlayShortcuts.Normalize(rejected);
            Check(rejected.VendorKey == "F5" && rejected.SellerKey == "Space" && rejected.SellerPauseKey == "Ctrl+Space",
                "Unsupported or reserved key " + invalid);
        }
        var fixedCase = new ShopSettings { VendorKey = " ctrl+alt+b ", SellerKey = "ctrl+alt+l" };
        OverlayShortcuts.Normalize(fixedCase);
        Check(fixedCase.VendorKey == "Ctrl+Alt+B" && fixedCase.SellerKey == "Ctrl+Alt+L" &&
            OverlayShortcuts.Key(fixedCase.SellerKey) == Keys.L, "Chord normalization");
        var collision = new ShopSettings { VendorKey = "Ctrl+Alt+F6", SellerKey = "Ctrl+Alt+F5" };
        OverlayShortcuts.Normalize(collision);
        Check(collision.VendorKey == "F5" && collision.SellerKey == "Space", "Implicit binding collision");
        foreach (string duplicatePause in new[] { "F5", "Ctrl+Alt+F6", "F7", "Ctrl+Alt+F8", "Space" })
        {
            var profile = new ShopSettings { VerifyKey = "F7", SellerKey = "F8", SellerPauseKey = duplicatePause };
            OverlayShortcuts.Normalize(profile);
            Check(profile.SellerPauseKey == "Ctrl+Space" && profile.VerifyKey == "F7" && profile.SellerKey == "F8",
                "Pause must yield to existing shortcuts " + duplicatePause);
        }
    }

    private static void Shortcuts()
    {
        var settings = ShopSettings.CreateDefault();
        using (var desk = new DeskWindow(settings, () => true))
        {
            using (var editor = new TextBox())
            using (var combo = new DeskCombo())
            using (var number = new DeskNumber())
            {
                Check(!DeskWindow.ItemPasteAllowed(editor) && !DeskWindow.ItemPasteAllowed(combo)
                    && !DeskWindow.ItemPasteAllowed(number), "Editable controls must retain native paste");
                editor.ReadOnly = true;
                Check(DeskWindow.ItemPasteAllowed(editor) && DeskWindow.ItemPasteAllowed(desk.Presets),
                    "Item paste must be available outside editable controls");
            }
            Check(desk.SelectedPage == DeskTab.Vendor, "Expected vendor filters on launch");
            foreach (DeskTab page in Enum.GetValues(typeof(DeskTab)))
            {
                desk.SelectTab(page);
                var button = desk.Controls.Find("NavigateTo" + page, true);
                Check(button.Length == 1 && ((DeskNav)button[0]).Selected && desk.SelectedPage == page,
                    "Missing sidebar destination " + page);
            }
            Check(desk.Controls.Find("OpenLootFilter", true).Length == 1 &&
                desk.Controls.Find("PasteItem", true).Length == 1, "Quick actions missing");
            Check(desk.Settings.Controls.Find("OpenHotkeys", true).Length == 1 &&
                desk.Seller.Controls.Find("SellerHotkeys", true).Length == 1, "Links to Hotkeys missing");
        }
        int saves = 0, changes = 0;
        bool canSave = true;
        using (var panel = new HotkeysPanel(settings, () => { saves++; return canSave; }))
        {
            panel.ShortcutsChanged += delegate { changes++; };
            var scan = (ComboBox)panel.Controls.Find("ScanKey", true)[0];
            var verify = (ComboBox)panel.Controls.Find("VerifyKey", true)[0];
            var plain = (CheckBox)panel.Controls.Find("PlainScanKey", true)[0];
            var hint = panel.Controls.Find("ShortcutHint", true)[0];
            var verifyHint = panel.Controls.Find("VerifyHint", true)[0];
            var vendor = (ComboBox)panel.Controls.Find("VendorKey", true)[0];
            var seller = (ComboBox)panel.Controls.Find("SellerKey", true)[0];
            var pause = (ComboBox)panel.Controls.Find("SellerPauseKey", true)[0];
            var reset = (Button)panel.Controls.Find("RestoreDefaults", true)[0];
            Check(saves == 0 && (string)scan.SelectedItem == "F6" && (string)verify.SelectedItem == "Ctrl+C" &&
                plain.Checked && hint.Text.Contains("Ctrl+Alt+F6") && hint.Text.Contains("F5"), "Initial shortcut controls");
            Check(scan.DropDownStyle == ComboBoxStyle.DropDownList && verify.DropDownStyle == ComboBoxStyle.DropDownList &&
                scan.Items.Count == 11 && verify.Items.Count == 12 && (string)vendor.SelectedItem == "F5" &&
                (string)seller.SelectedItem == "Space" && (string)pause.SelectedItem == "Ctrl+Space" &&
                pause.DropDownStyle == ComboBoxStyle.DropDownList && !pause.Items.Contains("Space"),
                "Shortcut pickers must only allow supported choices");
            foreach (Keys key in OverlayShortcuts.FunctionKeys)
                Check(OverlayShortcuts.FunctionKey(key.ToString()) == key && scan.Items.Contains(key.ToString()) &&
                    verify.Items.Contains(key.ToString()) && vendor.Items.Contains(key.ToString()) &&
                    seller.Items.Contains(key.ToString()) && pause.Items.Contains(key.ToString()), "Shortcut choice " + key);

            scan.SelectedItem = "F8";
            Check(settings.ScanKey == "F8" && plain.Text.Contains("F8") && verify.Items.Contains("F6") &&
                OverlayShortcuts.ScanLabel(settings) == "F8 or Ctrl+Alt+F8",
                "Scan change did not update verification choices and hints");
            verify.SelectedItem = "F6";
            Check(settings.VerifyKey == "F6" && verifyHint.Text.Contains("F6") && verifyHint.Text.Contains("Ctrl+C") &&
                verifyHint.Text.Contains("scanned slot"), "Verification hint");
            scan.SelectedItem = "F6";
            Check(saves == 2 && changes == 2 && settings.ScanKey == "F8" && (string)scan.SelectedItem == "F8" &&
                settings.VerifyKey == "F6" && hint.Text.Contains("already"), "Shortcut conflict was silently accepted");
            plain.Checked = false;
            Check(!settings.ExpeditionF6 && hint.Text.Contains("Ctrl+Alt+F8") &&
                OverlayShortcuts.ScanLabel(settings) == "Ctrl+Alt+F8" && saves == 3 && changes == 3,
                "Disabling the plain key must keep the alternate scan shortcut");

            canSave = false;
            scan.SelectedItem = "F9";
            verify.SelectedItem = "F10";
            plain.Checked = true;
            Check(saves == 6 && changes == 3 && hint.Text.Contains("Could not save") &&
                settings.ScanKey == "F8" && settings.VerifyKey == "F6" && !settings.ExpeditionF6 &&
                (string)scan.SelectedItem == "F8" && (string)verify.SelectedItem == "F6" && !plain.Checked &&
                verify.Items.Contains("F9"), "Failed shortcut saves must roll back");
            canSave = true;
            verify.SelectedItem = "Ctrl+C";
            Check(settings.VerifyKey == "Ctrl+C" && saves == 7 && changes == 4 &&
                hint.Text.Contains("Ctrl+Alt+F8"), "Returning to native verification after a failed save");
            seller.SelectedItem = "Ctrl+Alt+F5";
            vendor.SelectedItem = "F8";
            Check(saves == 7 && changes == 4 && hint.Text.Contains("already"), "Conflict with built-in alternatives");
            vendor.SelectedItem = "F9";
            seller.SelectedItem = "F5";
            Check(settings.SellerKey == "F5" && settings.VendorKey == "F9" && changes == 6 &&
                hint.Text.Contains("Ctrl+Alt+F9"), "Freed F5 or changed vendor fallback");
            seller.SelectedItem = "Ctrl+Alt+L";
            vendor.SelectedItem = "Ctrl+Alt+B";
            Check(changes == 8 && settings.VendorKey == "Ctrl+Alt+B" && settings.SellerKey == "Ctrl+Alt+L",
                "Explicit modified bindings");
            pause.SelectedItem = "Ctrl+Alt+L";
            Check(changes == 8 && hint.Text.Contains("Pause / resume") && (string)pause.SelectedItem == "Ctrl+Space",
                "Pause and Chat Seller cannot share a chord");
            pause.SelectedItem = "F10";
            seller.SelectedItem = "Ctrl+Alt+F10";
            Check(changes == 9 && hint.Text.Contains("already") && settings.SellerPauseKey == "F10" &&
                (string)seller.SelectedItem == "Ctrl+Alt+L", "Changing Chat Seller displaced the pause binding");
            canSave = false;
            pause.SelectedItem = "Ctrl+Alt+R";
            Check(changes == 9 && hint.Text.Contains("Could not save") && settings.SellerPauseKey == "F10" &&
                (string)pause.SelectedItem == "F10", "Failed pause rebind must roll back");
            reset.PerformClick();
            Check(changes == 9 && (string)seller.SelectedItem == "Ctrl+Alt+L" && (string)vendor.SelectedItem == "Ctrl+Alt+B" &&
                (string)pause.SelectedItem == "F10" && settings.SellerPauseKey == "F10",
                "Failed restore lost bindings");
            canSave = true;
            reset.PerformClick();
            Check(changes == 10 && settings.ScanKey == "F6" && settings.VerifyKey == "Ctrl+C" &&
                settings.SellerPauseKey == "Ctrl+Space" && (string)pause.SelectedItem == "Ctrl+Space" &&
                settings.VendorKey == "F5" && settings.SellerKey == "Space" && settings.ExpeditionF6, "Restore defaults");
        }
    }

    private static void Updates()
    {
        var settings = ShopSettings.CreateDefault();
        settings.CheckForUpdates = false;
        bool canSave = false;
        int calls = 0, alerts = 0;
        Version remote = null;
        using (var panel = new SettingsPanel(settings, () => canSave, token =>
        {
            calls++;
            if (calls == 1) throw new IOException();
            return Task.FromResult(remote);
        }))
        {
            var automatic = (CheckBox)panel.Controls.Find("AutomaticUpdates", true)[0];
            var status = panel.Controls.Find("UpdateStatus", true)[0];
            var close = (CheckBox)panel.Controls.Find("CloseToTray", true)[0];
            panel.UpdateAvailable += delegate(Version version, bool background)
            {
                Check(version == remote && background, "Wrong update notice");
                alerts++;
            };
            panel.StartUpdates();
            automatic.Checked = true;
            Check(!automatic.Checked && !settings.CheckForUpdates && calls == 0, "Opt out and save failure");
            panel.CheckAsync(false).GetAwaiter().GetResult();
            Check(calls == 1 && status.Text.Contains("Could not"), "Manual offline check");
            panel.CheckAsync(false).GetAwaiter().GetResult();
            Check(calls == 2 && status.Text.Contains("up to date") && alerts == 0, "Manual check while opted out");
            remote = new Version(9, 1, 0);
            canSave = true;
            automatic.Checked = true;
            Check(calls == 3 && alerts == 1 && status.Text.Contains("9.1.0"), "Immediate notice on opt-in");
            panel.CheckAsync(true).GetAwaiter().GetResult();
            Check(alerts == 1, "Duplicate notification");
            remote = new Version(9, 2, 0);
            panel.CheckAsync(true).GetAwaiter().GetResult();
            Check(alerts == 2, "New version did not notify");
            automatic.Checked = false;
            close.Checked = false;
            panel.CheckAsync(true).GetAwaiter().GetResult();
            Check(!settings.CloseToTray && !settings.CheckForUpdates && calls == 5, "Disabled preferences");
        }
    }

    private static void Cancellation()
    {
        var response = new TaskCompletionSource<Version>();
        CancellationToken observed = CancellationToken.None;
        int calls = 0;
        using (var panel = new SettingsPanel(ShopSettings.CreateDefault(), () => true, token =>
        {
            observed = token;
            calls++;
            return response.Task;
        }))
        {
            Task pending = panel.CheckAsync(true);
            panel.CheckAsync(false).GetAwaiter().GetResult();
            ((CheckBox)panel.Controls.Find("AutomaticUpdates", true)[0]).Checked = false;
            Check(calls == 1 && observed.IsCancellationRequested, "Concurrent check or opt-out cancellation");
            response.SetResult(new Version(9, 2, 0));
            Application.DoEvents();
            Check(pending.IsCompleted && !panel.Controls.Find("UpdateStatus", true)[0].Text.Contains("9.2.0"),
                "Late update after cancellation");
        }
    }

    private static void UpdateButton(string root)
    {
        var remote = new Version(9, 2, 0);
        var response = new TaskCompletionSource<UpdatePackage>();
        int checks = 0, downloads = 0, launches = 0, exits = 0;
        CancellationToken observed = CancellationToken.None;
        IProgress<int> report = null;
        using (var panel = new SettingsPanel(ShopSettings.CreateDefault(), () => true,
            token => { checks++; return Task.FromResult(remote); },
            (version, progress, token) =>
            {
                Check(version == remote, "Unexpected download version");
                downloads++;
                observed = token;
                report = progress;
                return response.Task;
            },
            path =>
            {
                Check(path.FilePath == Path.Combine(root, "verified.exe"), "Installer must come from the verified download");
                if (++launches == 1) throw new System.ComponentModel.Win32Exception();
            }))
        {
            panel.UpdateStarted += delegate { exits++; };
            var update = (Button)panel.Controls.Find("UpdateNow", true)[0];
            var cancel = (Button)panel.Controls.Find("CancelUpdate", true)[0];
            var check = (Button)panel.Controls.Find("CheckNow", true)[0];
            var status = panel.Controls.Find("UpdateStatus", true)[0];
            var bar = (ProgressBar)panel.Controls.Find("UpdateProgress", true)[0];
            Check(!update.Enabled && !cancel.Visible && !bar.Visible, "Unexpected initial update actions");
            panel.CheckAsync(true).GetAwaiter().GetResult();
            Check(update.Enabled && downloads == 0 && launches == 0, "Update must require an explicit click");
            update.PerformClick();
            panel.UpdateAsync().GetAwaiter().GetResult();
            panel.CheckAsync(true).GetAwaiter().GetResult();
            Check(!check.Enabled && !update.Enabled && cancel.Visible && bar.Visible &&
                checks == 1 && downloads == 1, "Concurrent update or check");
            report.Report(43);
            Application.DoEvents();
            Check(bar.Value == 43 && status.Text.Contains("43%"), "Missing progress");
            ((CheckBox)panel.Controls.Find("AutomaticUpdates", true)[0]).Checked = false;
            Check(!observed.IsCancellationRequested, "Disabling automatic checks interrupted a manual update");
            cancel.PerformClick();
            Check(observed.IsCancellationRequested, "Cancel did not reach downloader");
            response.SetResult(new UpdatePackage(Path.Combine(root, "late.exe"), null));
            Application.DoEvents();
            Check(launches == 0 && check.Enabled && update.Enabled && !bar.Visible && !cancel.Visible &&
                status.Text.Contains("cancelled"), "Late or cancelled download launched");

            report.Report(99);
            response = new TaskCompletionSource<UpdatePackage>();
            Task retry = panel.UpdateAsync();
            Application.DoEvents();
            Check(bar.Value == 0, "Stale progress overwrote a retry");
            response.SetException(new IOException());
            Application.DoEvents();
            Check(retry.IsCompleted && update.Enabled && launches == 0 && status.Text.Contains("verify"),
                "Failed verification should allow retry without launching");

            response = new TaskCompletionSource<UpdatePackage>();
            response.SetResult(new UpdatePackage(Path.Combine(root, "verified.exe"), null));
            panel.UpdateAsync().GetAwaiter().GetResult();
            Check(launches == 1 && exits == 0 && update.Enabled && status.Text.Contains("start the installer"),
                "Installer start error must allow retry");

            bool withdrawn = false;
            panel.UpdateAvailable += (version, automatic) => { if (version == null) withdrawn = true; };
            remote = null;
            panel.CheckAsync(false).GetAwaiter().GetResult();
            Check(withdrawn && !update.Enabled && status.Text.Contains("up to date"), "Stale update remained available");
            remote = new Version(9, 3, 0);
            panel.CheckAsync(false).GetAwaiter().GetResult();
            update.PerformClick();
            update.PerformClick();
            Check(launches == 2 && exits == 1 && !update.Enabled && !check.Enabled, "Installer should launch once");
        }
    }

    private static void CancelOnDispose(string root)
    {
        bool launched = false;
        var response = new TaskCompletionSource<UpdatePackage>();
        CancellationToken observed = CancellationToken.None;
        Task update;
        using (var panel = new SettingsPanel(ShopSettings.CreateDefault(), () => true,
            token => Task.FromResult(new Version(9, 2, 0)),
            (version, progress, token) => { observed = token; return response.Task; },
            path => launched = true))
        {
            panel.CheckAsync(false).GetAwaiter().GetResult();
            update = panel.UpdateAsync();
        }
        response.SetResult(new UpdatePackage(Path.Combine(root, "late.exe"), null));
        Application.DoEvents();
        Check(observed.IsCancellationRequested && update.Status == TaskStatus.RanToCompletion && !launched,
            "Panel shutdown did not cancel the update");
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        string root = Path.Combine(Path.GetTempPath(), "Poe2Overlay-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            if (args.Length == 1 && (args[0] == "--preview" || args[0] == "--render-test"))
            {
                Preview(args[0] == "--preview");
                return 0;
            }
            Profile(root);
            DebugLogTest.Run();
            ScanShortcutTest.Run();
            SlotCopyTest.Run();
            SellerKeyInputTest.Run();
            SellerRotationTest.Run(root);
            TradePreferencesTest.Run();
            TradeLinkTest.Run();
            TradeHudTest.Run();
            TradeControlsTest.Run();
            Console.WriteLine("PASS  Local trade connection, preferences, in-game controls and shortcut ownership.");
            Console.WriteLine("PASS  Plain scan key recovery, shortcut diagnostics, fresh slot copies and duplicate prevention.");
            InvalidShortcuts(root);
            Shortcuts();
            Updates();
            Cancellation();
            UpdateButton(root);
            CancelOnDispose(root);
            Console.WriteLine("PASS  Preferences, migration, shortcuts, update notices, opt-out, download, cancellation and install handoff.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { Directory.Delete(root, true); }
    }

    // DrawToBitmap can supply a clean background. Real paints reuse buffers that
    // still contain pixels from other controls, so exercise the paint pass alone.
    private sealed class PaintProbe : Control
    {
        private void PaintOver(DeskCheck check, Bitmap frame, Color previous)
        {
            using (var g = Graphics.FromImage(frame))
            using (var args = new PaintEventArgs(g, check.ClientRectangle))
            {
                g.Clear(previous);
                InvokePaint(check, args);
            }
        }

        internal int VerifyChecks(Control parent)
        {
            int count = 0;
            foreach (Control child in parent.Controls)
            {
                if (!child.Visible) continue;
                var check = child as DeskCheck;
                if (check == null) { count += VerifyChecks(child); continue; }
                using (var a = new Bitmap(check.Width, check.Height))
                using (var b = new Bitmap(check.Width, check.Height))
                {
                    PaintOver(check, a, Color.Magenta);
                    PaintOver(check, b, Color.Lime);
                    for (int y = 0; y < a.Height; y++)
                        for (int x = 0; x < a.Width; x++)
                            if (a.GetPixel(x, y) != b.GetPixel(x, y))
                                throw new InvalidOperationException("Stale pixels behind " + check.Text);
                    // Sample the gap between the box and its label.
                    Check(a.GetPixel(19, a.Height / 2).ToArgb() == check.BackColor.ToArgb(),
                        "Wrong checkbox background for " + check.Text);
                }
                count++;
            }
            return count;
        }
    }

    private static void Preview(bool saveImages)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var settings = ShopSettings.CreateDefault();
        if (saveImages) Directory.CreateDirectory(".build/Preview");
        foreach (string resource in typeof(DeskWindow).Assembly.GetManifestResourceNames())
            Check(!resource.EndsWith(".js") && resource != "planner.html" && resource != "CraftData.json", "Unexpected calculator resource");
        using (var probe = new PaintProbe())
        using (var desk = new DeskWindow(settings, () => true))
        {
            var options = new InfusionSettings { TrackEclipse = true, TrackRainOfBlades = true, TrackShroud = true };
            if (saveImages)
            {
                var badges = options.Copy();
                badges.TrackSand = false;
                badges.HideEmpty = true;
                var sample = new InfusionStacks(0, 0, 0, shroud: 1, eclipse: 1, rainOfBladesSeconds: 14);
                using (var image = new Bitmap(206, 214))
                using (var g = Graphics.FromImage(image))
                {
                    g.Clear(Color.FromArgb(20, 16, 30));
                    InfusionRings.Draw(g, new PointF(1, 284), 1.4f, badges, sample);
                    image.Save(".build/Preview/AlertBadges.png", System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            using (var dialog = new InfusionPanel.ResourceOptionsDialog(options))
            {
                dialog.Opacity = 0;
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(-10000, -10000);
                dialog.Show();
                Application.DoEvents();
                Check(probe.VerifyChecks(dialog) == 6, "Missing resource tracker options");
                Check(dialog.AcceptButton != null && dialog.CancelButton != null, "Missing resource actions");
                using (var image = new Bitmap(dialog.Width, dialog.Height))
                {
                    dialog.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                    if (saveImages) image.Save(".build/Preview/Resources.png", System.Drawing.Imaging.ImageFormat.Png);
                }
                var colors = new[] { "Shroud", "Eclipse", "Tear", "Glory", "Rain", "Rage" };
                foreach (string badgeName in colors)
                {
                    var badge = (InfusionPanel.ResourceOptionsDialog.BadgeButton)dialog.Controls.Find(badgeName + "Color", true)[0];
                    var reset = (Button)dialog.Controls.Find("Reset" + badgeName + "Color", true)[0];
                    Check(!reset.Enabled && badge.SavedColor == null, "New profile overrides " + badgeName);
                    badge.SetColor(Color.FromArgb(255, 73, 181));
                    Check(reset.Enabled && badge.SavedColor == "#FF49B5", "Cannot edit " + badgeName);
                    if (badgeName != "Rain") reset.PerformClick();
                }
                var applied = options.Copy();
                dialog.Apply(applied);
                Check(options.RainColor == null && applied.RainColor == "#FF49B5" && applied.TrackRainOfBlades &&
                    applied.ShroudColor == null && applied.EclipseColor == null && applied.TearColor == null &&
                    applied.GloryColor == null && applied.RageColor == null && !applied.Enabled,
                    "Color edits must apply independently when confirmed.");
                using (var reopened = new InfusionPanel.ResourceOptionsDialog(applied))
                {
                    var rain = (InfusionPanel.ResourceOptionsDialog.BadgeButton)reopened.Controls.Find("RainColor", true)[0];
                    Check(rain.Text == "RAIN" && rain.SavedColor == "#FF49B5", "Saved Rain preview is incorrect.");
                }
            }
            using (var loot = new LootInspector("") { Size = new Size(420, 600) })
            {
                loot.CreateControl();
                loot.Inspect(new FilterEntry { Name = "Chaos Orb", Stackable = true }, new LootRule { Mute = true }, 1);
                Check(probe.VerifyChecks(loot) == 1, "Missing loot sound checkbox");
                loot.Inspect(new FilterEntry { Key = "Gear:Aberrant Sledge", Name = "Aberrant Sledge", Gear = true },
                    new LootRule { Sound = 3 }, 1, true);
                Check(probe.VerifyChecks(loot) == 8, "Missing gear or sound checkboxes");
                if (saveImages)
                    using (var image = new Bitmap(loot.Width, loot.Height))
                    {
                        loot.DrawToBitmap(image, loot.ClientRectangle);
                        image.Save(".build/Preview/Loot.png", System.Drawing.Imaging.ImageFormat.Png);
                    }
                loot.Width = LootInspector.MinimumLogicalSize.Width;
                loot.MarkMixedProtection();
                Check(probe.VerifyChecks(loot) == 8, "Missing gear checkboxes after resize");
            }
            desk.Opacity = 0;
            desk.ShowInTaskbar = false;
            desk.StartPosition = FormStartPosition.Manual;
            desk.Location = new System.Drawing.Point(-10000, -10000);
            desk.Show();
            foreach (var size in new[] { new System.Drawing.Size(1160,742), new System.Drawing.Size(740,516) })
            {
                desk.ClientSize = size;
                foreach (DeskTab tab in Enum.GetValues(typeof(DeskTab)))
                {
                    var nav = (DeskNav)desk.Controls.Find("NavigateTo" + tab, true)[0];
                    nav.PerformClick();
                    Application.DoEvents();
                    int checks = probe.VerifyChecks(desk);
                    if (tab == DeskTab.Vendor || tab == DeskTab.Seller || tab == DeskTab.Infusions)
                        Check(checks > 0, "Missing checkboxes on " + tab);
                    Check(desk.SelectedPage == tab && nav.Selected && nav.Visible, "Navigation failed on " + tab);
                    Check(desk.Presets.Visible == (tab == DeskTab.Vendor), "Vendor pane visibility on " + tab);
                    if (tab == DeskTab.Favorites)
                        Check(desk.Favorites.Visible && desk.Favorites.Width > 600, "Favorites not visible");
                    using (var frame = new System.Drawing.Bitmap(desk.Width, desk.Height))
                    {
                        desk.DrawToBitmap(frame, new System.Drawing.Rectangle(0, 0, frame.Width, frame.Height));
                        if (!saveImages) continue;
                        using (var image = frame.Clone(new System.Drawing.Rectangle(
                            desk.PointToScreen(System.Drawing.Point.Empty).X - desk.Left,
                            desk.PointToScreen(System.Drawing.Point.Empty).Y - desk.Top,
                            desk.ClientSize.Width, desk.ClientSize.Height), frame.PixelFormat))
                            image.Save(".build/Preview/" + tab + size.Width + ".png", System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
            }
            desk.SelectTab(DeskTab.Vendor);
            var vendor = desk.Presets;
            var pattern = vendor.Controls.Find("SearchPattern", true)[0];
            var name = vendor.Controls.Find("PresetName", true)[0];
            var save = (Button)vendor.Controls.Find("SavePreset", true)[0];
            var copy = (Button)vendor.Controls.Find("CopyFilter", true)[0];
            string copied = null;
            vendor.CopyRequested += text => copied = text;
            copy.PerformClick();
            Check(copied == ShopSettings.StarterPattern, "Starter preset cannot be copied");
            ((Button)vendor.Controls.Find("NewPreset", true)[0]).PerformClick();
            Check(!copy.Enabled && name.Text == "" && pattern.Text == "", "New preset must be blank");
            name.Text = "Example";
            pattern.Text = new string('x', ShopSettings.SearchLimit + 1);
            save.PerformClick();
            copy.PerformClick();
            Check(copied == ShopSettings.StarterPattern && settings.Presets.Count == 1, "Overlong preset accepted");
            pattern.Text = "movement";
            save.PerformClick();
            copy.PerformClick();
            Check(copied == pattern.Text && copied == "movement" && settings.Presets.Count == 2, "Preset edit lost");
            ((CheckBox)vendor.Controls.Find("ShowPresets", true)[0]).Checked = true;
            Check(settings.ShowGameButton, "In-game button preference lost");
        }
        Console.WriteLine("PASS  Rendered all sidebar pages in normal and compact windows.");
        Console.WriteLine("PASS  Verified checkbox repaints across the main window and loot editor.");
    }
}
