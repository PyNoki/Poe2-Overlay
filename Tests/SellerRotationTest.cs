using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

// Exercise the actual panel with fake chat actions. No keys or clipboard access.
internal static class SellerRotationTest
{
    private static void Check(bool passed, string reason)
    {
        if (!passed) throw new InvalidOperationException("Chat Seller. " + reason);
    }

    private static string Finish(Task<string> step)
    {
        for (int i = 0; !step.IsCompleted && i < 10; i++) Application.DoEvents();
        Check(step.IsCompleted, "The simulated chat action did not finish.");
        return step.GetAwaiter().GetResult();
    }

    internal static void Run()
    {
        DebugLog.Clear();
        var settings = ShopSettings.CreateDefault();
        settings.ChatSeller.Listing = "private seller message";
        settings.ChatSeller.CommandTemplate = "/private-command {channel}";
        bool canSave = true;
        using (var panel = new TradeChatPanel(settings, () => canSave))
        {
            var enabled = (CheckBox)panel.Controls.Find("SellerEnabled", true)[0];
            var status = panel.Controls.Find("SellerStatus", true)[0];
            var help = panel.Controls.Find("SellerHelp", true)[0];
            var start = (Button)panel.Controls.Find("SellerStart", true)[0];
            var stop = (Button)panel.Controls.Find("SellerStop", true)[0];
            int changes = 0, sends = 0, links = 0;
            panel.RotationChanged += delegate { changes++; };
            panel.HotkeysRequested += delegate { links++; };
            ((IButtonControl)panel.Controls.Find("SellerHotkeys", true)[0]).PerformClick();
            Check(links == 1 && enabled.Checked && enabled.Text.Contains("Space"), "Default shortcut or Hotkeys link.");

            var drafts = new List<string>();
            Func<string, Task<string>> paste = line => { drafts.Add(line); return Task.FromResult<string>(null); };
            Func<Task<string>> enter = () => { sends++; return Task.FromResult<string>(null); };
            Func<string> press = () => Finish(panel.GameNextStep(paste, enter));
            start.PerformClick();
            Check(panel.IsActive && changes == 1 && status.Text.Contains("Space"), "Start must arm the saved key.");
            press();
            Check(drafts.Count == 1 && drafts[0] == "/private-command 1" && sends == 0, "First press submitted early.");

            settings.SellerKey = "Ctrl+Alt+L";
            panel.RefreshHotkey();
            Check(enabled.Text.Contains(settings.SellerKey) && help.Text.Contains(settings.SellerKey) &&
                status.Text.Contains(settings.SellerKey), "Stale labels after rebinding.");
            Check(press().Contains(settings.SellerKey) && drafts.Count == 2 && sends == 0, "Rebinding retained a draft.");
            Check(press().Contains(settings.SellerKey) && sends == 1, "Second press should only send Enter.");
            press();
            Check(drafts[2] == "$private seller message", "Missing listing after join.");
            panel.ClearPreparedLine();
            press();
            Check(sends == 1 && drafts[3] == drafts[2], "Changing client preserved confirmation.");

            enabled.Checked = false;
            press();
            Check(!settings.ChatSeller.UseSpaceInGame && changes == 2 && sends == 1 && drafts.Count == 4,
                "Disabled seller shortcut advanced the rotation.");
            canSave = false;
            enabled.Checked = true;
            Check(!enabled.Checked && changes == 2, "Failed save changed the active shortcut.");
            canSave = true;
            enabled.Checked = true;
            Check(changes == 3 && panel.RetryJoin().Contains(settings.SellerKey) && panel.Skip().Contains(settings.SellerKey),
                "Retry or skip failed to use the new shortcut.");

            var pending = new TaskCompletionSource<string>();
            var waiting = panel.GameNextStep(line => pending.Task, enter);
            press();
            Check(panel.IsSubmitting && sends == 1 && drafts.Count == 4, "Busy input started another step.");
            panel.ClearPreparedLine();
            pending.SetResult(null);
            Finish(waiting);
            press();
            Check(sends == 1 && drafts[4] == "/private-command 2", "Late paste permitted Enter after losing focus.");
            pending = new TaskCompletionSource<string>();
            waiting = panel.GameNextStep(paste, () => pending.Task);
            panel.ClearPreparedLine();
            pending.SetResult(null);
            Finish(waiting);
            press();
            Check(drafts[5] == drafts[4], "Late Enter advanced a different client.");

            Finish(panel.GameNextStep(paste, () => Task.FromResult("private failure")));
            Finish(panel.GameNextStep(line => Task.FromResult("private failure"), enter));
            press();
            Check(drafts[6] == drafts[4] && sends == 1, "Failed input changed the rotation.");
            stop.PerformClick();
            press();
            Check(!panel.IsActive && changes == 4 && sends == 1 && drafts.Count == 7, "Stopped rotation still active.");
        }
        string log = DebugLog.Export();
        Check(log.Contains("[Seller]") && log.Contains("Rotation started") && log.Contains("Paste keys sent") &&
            log.Contains("Enter sent") && log.Contains("interrupted") && log.Contains("failed") &&
            log.Contains("Rotation stopped") && !log.Contains("private"), "Missing or sensitive diagnostic events.");
        DebugLog.Clear();
        Console.WriteLine("PASS  Chat Seller rebinding, two-step confirmation, focus loss and private log contents.");
    }
}
