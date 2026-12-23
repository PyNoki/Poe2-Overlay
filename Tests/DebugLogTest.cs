using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class DebugLogTest
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        DebugLog.Clear();
        int count, revision;
        string secret = "secret-path-and-item";
        DebugLog.Error("Market", "Download failed.", new IOException(secret, new TimeoutException(secret)));
        string exported = DebugLog.Export();
        Check(exported.Contains(AppInfo.Version) && exported.Contains("TimeoutException") &&
            !exported.Contains(secret), "Log must include version and failure type without sensitive details.");
        DebugLog.Write("Verify", "one\r\ntwo" + new string('x', 500));
        string[] lines = DebugLog.Snapshot(out count, out revision).Split(new[] { Environment.NewLine }, StringSplitOptions.None);
        Check(lines.Length == 2 && lines[1].Length <= 320 && lines[1].Contains("two"), "Bounded single-line entries");
        Parallel.For(0, DebugLog.Capacity * 2, i => DebugLog.Write("Test", "Entry " + i));
        DebugLog.Write("Verify", "Latest event");
        string current = DebugLog.Snapshot(out count, out revision);
        Check(count == DebugLog.Capacity && revision == DebugLog.Revision && current.EndsWith("Latest event") &&
            !current.Contains("Download failed"), "Concurrent writes and retention");

        using (var panel = new DebugLogPanel(ShopSettings.CreateDefault()))
        {
            var entries = (TextBox)panel.Controls.Find("LogEntries", true)[0];
            var clear = (Button)panel.Controls.Find("ClearLog", true)[0];
            var save = (Button)panel.Controls.Find("SaveLog", true)[0];
            var copy = (Button)panel.Controls.Find("CopyLog", true)[0];
            Check(entries.ReadOnly && entries.Text == current && copy.Enabled && save.Enabled, "Read-only log viewer");
            clear.PerformClick();
            Check(!clear.Enabled && !save.Enabled && !copy.Enabled && !DebugLog.Export().Contains("Latest event"),
                "Clear removes all retained events");
            DebugLog.Write("Shortcut", "Ctrl+Alt+F6 received.");
            panel.RefreshLog();
            Check(entries.Text.Contains("Ctrl+Alt+F6") && copy.Enabled && save.Enabled, "Live viewer after clear");
        }
        DebugLog.Clear();
        Check(OverlayApp.VerificationHint(false, false, false).Contains("Wait") &&
            OverlayApp.VerificationHint(true, true, true).Contains("Alt") &&
            OverlayApp.VerificationHint(true, false, false).Contains("slot") &&
            OverlayApp.VerificationHint(true, false, true) == null, "Verification retries must keep the overlay open");
        Check(!SellerChatSubmit.CopyItemAsync(IntPtr.Zero, () => true, 1).GetAwaiter().GetResult() &&
            !SellerChatSubmit.CopyItemAsync(new IntPtr(1), () => false, 1).GetAwaiter().GetResult(),
            "Verification must refuse missing or unfocused targets");
        Console.WriteLine("PASS  Debug log privacy, retention, viewer, verification prompts and focus checks.");
    }
}
