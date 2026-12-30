using System;
using System.Collections.Generic;
using System.IO;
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

    private static void CheckPause()
    {
        var settings = ShopSettings.CreateDefault();
        settings.ChatSeller.Listing = "private listing";
        using (var panel = new TradeChatPanel(settings, () => true))
        {
            var start = (Button)panel.Controls.Find("SellerStart", true)[0];
            var pause = (Button)panel.Controls.Find("SellerPause", true)[0];
            var stop = (Button)panel.Controls.Find("SellerStop", true)[0];
            var retry = panel.Controls.Find("SellerRetry", true)[0];
            var skip = panel.Controls.Find("SellerSkip", true)[0];
            var help = panel.Controls.Find("SellerHelp", true)[0];
            var status = panel.Controls.Find("SellerStatus", true)[0];
            var drafts = new List<string>();
            int changes = 0, sends = 0;
            panel.RotationChanged += delegate { changes++; };
            Func<string, Task<string>> paste = line => { drafts.Add(line); return Task.FromResult<string>(null); };
            Func<Task<string>> enter = () => { sends++; return Task.FromResult<string>(null); };
            Func<string> press = () => Finish(panel.GameNextStep(paste, enter));

            panel.TogglePause();
            Check(!panel.IsActive && !panel.IsPaused && !pause.Enabled && changes == 0 &&
                help.Text.Contains("Ctrl+Space"), "Idle pause key or default binding.");
            start.PerformClick();
            panel.Skip();
            press();
            press();
            press();
            Check(drafts[0] == "/trade 2" && drafts[1] == "$private listing", "Expected a listing on trade 2.");
            pause.PerformClick();
            Check(panel.IsActive && panel.IsPaused && changes == 2 && pause.Text == "Resume" &&
                !retry.Enabled && !skip.Enabled && !start.Enabled && stop.Enabled &&
                help.Text.Contains("Space is available in game") && !help.Text.Contains("to open chat") &&
                status.Text.Contains("Esc") && status.Text.Contains("Ctrl+Space"), "Pause controls and draft warning.");
            press();
            panel.Skip();
            panel.RetryJoin();
            Check(sends == 1 && drafts.Count == 2 && changes == 2, "Paused rotation accepted input.");

            settings.SellerPauseKey = "F10";
            panel.RefreshHotkey();
            Check(panel.IsPaused && help.Text.Contains("fresh draft") && status.Text.Contains("F10") &&
                !status.Text.Contains("Ctrl+Space"),
                "Changing the pause shortcut lost the paused state.");
            string notice = panel.TogglePause();
            Check(!panel.IsPaused && changes == 3 && pause.Text == "Pause" && retry.Enabled && skip.Enabled &&
                help.Text.Contains("to open chat") && notice.Contains("trade 2") && !notice.Contains("private"),
                "Resume controls or notice.");
            press();
            Check(sends == 1 && drafts[2] == drafts[1], "Resume sent an old draft or lost the listing phase.");
            press();

            var pending = new TaskCompletionSource<string>();
            var waiting = panel.GameNextStep(line => pending.Task, enter);
            pause.PerformClick();
            pending.SetResult(null);
            Finish(waiting);
            Check(panel.IsPaused && status.Text.Contains("Paused"), "A late paste ended the pause.");
            pause.PerformClick();
            press();
            Check(sends == 2 && drafts[3] == "/trade 3", "A paste completed while paused allowed Enter.");
            pending = new TaskCompletionSource<string>();
            waiting = panel.GameNextStep(paste, () => pending.Task);
            panel.TogglePause();
            panel.TogglePause();
            pending.SetResult(null);
            Finish(waiting);
            press();
            Check(sends == 2 && drafts[4] == drafts[3], "A late Enter advanced the rotation after resume.");

            panel.TogglePause();
            stop.PerformClick();
            Check(!panel.IsPaused && !panel.IsActive && !pause.Enabled, "Stop kept the pause active.");
            start.PerformClick();
            press();
            Check(sends == 2 && drafts[5] == "/trade 1", "A new rotation inherited a paused draft.");
        }
    }

    private static void CheckWhisperPreferences(string root)
    {
        var defaults = ShopSettings.CreateDefault().ChatSeller;
        Check(!defaults.WhisperAlertsEnabled && !defaults.WhisperBackgroundOnly, "New profile opted into whisper alerts.");
        string path = Path.Combine(root, "seller.xml");
        File.WriteAllText(path, "<ShopSettings><ChatSeller><WhisperAlertsEnabled>true</WhisperAlertsEnabled>" +
            "<Listing>test listing</Listing><ClientLogPath>test.log</ClientLogPath></ChatSeller></ShopSettings>");
        var settings = ShopSettings.Load(path);
        bool canSave = true;
        using (var panel = new TradeChatPanel(settings, () => {
            if (!canSave) return false;
            settings.Save(path);
            return true;
        }))
        {
            int changes = 0, rotations = 0, previews = 0;
            panel.WhisperSettingsChanged += delegate { changes++; };
            panel.RotationChanged += delegate { rotations++; };
            panel.TestWhisperSound += delegate { previews++; };
            var sound = (CheckBox)panel.Controls.Find("SellerWhisperSound", true)[0];
            var background = (CheckBox)panel.Controls.Find("SellerWhisperBackground", true)[0];
            var test = (Button)panel.Controls.Find("SellerTestChime", true)[0];
            var hint = panel.Controls.Find("SellerWhisperHint", true)[0];
            Check(sound.Checked && background.Enabled && !background.Checked, "Legacy alerts changed mode.");
            test.PerformClick();
            Check(previews == 1 && changes == 0, "Testing the chime changed alert settings.");
            canSave = false;
            background.Checked = true;
            panel.ToggleWhisperSound();
            Check(sound.Checked && background.Enabled && !background.Checked && settings.ChatSeller.WhisperAlertsEnabled &&
                !settings.ChatSeller.WhisperBackgroundOnly && changes == 0, "Failed save changed the alert mode.");
            canSave = true;
            background.Checked = true;
            panel.ToggleWhisperSound();
            var saved = ShopSettings.Load(path).ChatSeller;
            test.PerformClick();
            Check(previews == 1 && !test.Enabled && hint.Text.Contains("Game sounds only"),
                "Muted overlay allowed a preview or lost the native audio hint.");
            Check(!sound.Checked && !background.Enabled && background.Checked &&
                !saved.WhisperAlertsEnabled && saved.WhisperBackgroundOnly && changes == 2 && rotations == 0,
                "Tray mute lost the background preference or affected the rotation.");
            sound.Checked = true;
            Check(background.Enabled && background.Checked && changes == 3 && rotations == 0,
                "Panel did not restore the previous alert mode.");
            ((Button)panel.Controls.Find("SellerStart", true)[0]).PerformClick();
            saved = ShopSettings.Load(path).ChatSeller;
            Check(panel.IsActive && saved.WhisperAlertsEnabled && saved.WhisperBackgroundOnly &&
                saved.ClientLogPath == "test.log" && saved.UseSpaceInGame, "Starting a rotation lost whisper preferences.");
            panel.ToggleWhisperSound();
            Check(!sound.Checked && panel.IsActive && rotations == 1 && settings.ChatSeller.UseSpaceInGame,
                "Muting alerts affected a running rotation.");
        }
    }

    private static void CheckWhisperPlayback(string root)
    {
        const string incoming = "2026/12/29 12:34:56 123 1ab [INFO Client 12] @From Tester: private whisper\r\n";
        string log = Path.Combine(root, "Client.txt");
        File.WriteAllText(log, incoming);
        int plays = 0, lookups = 0;
        Func<string> findLog = () => { lookups++; return log; };
        Action play = () => { plays++; };
        var watcher = new TradeWhisperWatcher();
        var seller = new TradeChatSettings();
        watcher.Configure(seller, findLog);
        watcher.Poll(false, play);
        Check(lookups == 0 && plays == 0, "Disabled alerts requested the game log.");
        seller.WhisperAlertsEnabled = true;
        watcher.Configure(seller, () => null);
        Check(!watcher.HasLog, "Missing log was reported as connected.");
        watcher.Configure(seller, findLog);
        Check(watcher.HasLog, "Log not detected when the game became available.");
        File.AppendAllText(log, incoming.Replace("@From", "@To"));
        watcher.Poll(true, play);
        Check(plays == 0, "History or an outgoing whisper played an alert.");
        File.AppendAllText(log, incoming);
        watcher.Poll(true, play);
        watcher.Poll(false, play);
        Check(plays == 1, "All-window mode missed or repeated a focused whisper.");
        seller.WhisperBackgroundOnly = true;
        watcher.Configure(seller, findLog);
        File.AppendAllText(log, incoming);
        watcher.Poll(true, play);
        watcher.Poll(false, play);
        Check(plays == 1, "A focused whisper played immediately or after losing focus.");
        File.AppendAllText(log, incoming);
        watcher.Poll(false, play);
        Check(plays == 2, "Background whisper was missed.");
        File.AppendAllText(log, incoming);
        seller.WhisperAlertsEnabled = false;
        watcher.Configure(seller, findLog);
        watcher.Poll(false, play);
        Check(!watcher.HasLog, "Muted overlay retained its log connection.");
        File.AppendAllText(log, incoming);
        seller.WhisperAlertsEnabled = true;
        watcher.Configure(seller, findLog);
        watcher.Poll(false, play);
        Check(plays == 2, "A queued or muted whisper was replayed.");
        File.AppendAllText(log, incoming);
        watcher.Poll(false, play);
        Check(plays == 3, "Re-enabling alerts missed the next whisper.");
    }

    internal static void Run(string root)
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
        CheckPause();
        CheckWhisperPreferences(root);
        CheckWhisperPlayback(root);
        Console.WriteLine("PASS  Whisper alert preferences, tray toggle, focus changes and silent periods.");
        string log = DebugLog.Export();
        Check(log.Contains("[Seller]") && log.Contains("Rotation started") && log.Contains("Paste keys sent") &&
            log.Contains("Rotation paused") && log.Contains("Rotation resumed") &&
            log.Contains("Enter sent") && log.Contains("interrupted") && log.Contains("failed") &&
            log.Contains("Rotation stopped") && !log.Contains("private"), "Missing or sensitive diagnostic events.");
        DebugLog.Clear();
        Console.WriteLine("PASS  Chat Seller pause and resume, rebinding, two-step confirmation, focus loss and private log contents.");
    }
}
