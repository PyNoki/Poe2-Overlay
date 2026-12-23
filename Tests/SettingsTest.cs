using System;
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
        const string xml = "<ShopSettings><League>Example</League><ShowGameButton>true</ShowGameButton></ShopSettings>";
        File.WriteAllText(legacy, xml);
        var migrated = ShopSettings.LoadProfile(path, root);
        Check(migrated.CheckForUpdates && migrated.CloseToTray && migrated.ShowGameButton &&
            migrated.League == "Example" && File.ReadAllText(path) == xml, "Legacy migration");
        migrated.CheckForUpdates = migrated.CloseToTray = false;
        migrated.League = "New";
        migrated.Save(path);
        var saved = ShopSettings.LoadProfile(path, root);
        Check(!saved.CheckForUpdates && !saved.CloseToTray && saved.League == "New" &&
            File.ReadAllText(legacy) == xml, "New settings take priority and preserve original");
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
    private static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "Poe2Overlay-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Profile(root);
            Updates();
            Cancellation();
            UpdateButton(root);
            CancelOnDispose(root);
            Console.WriteLine("PASS  Preferences, migration, update notices, opt-out, download, cancellation and install handoff.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { Directory.Delete(root, true); }
    }
}
