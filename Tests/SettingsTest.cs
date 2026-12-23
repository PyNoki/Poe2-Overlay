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
            Console.WriteLine("PASS  Preferences, migration, update notices, opt-out and cancellation.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { Directory.Delete(root, true); }
    }
}
