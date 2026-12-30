using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        bool firstInstance;
        // Share a mutex with legacy builds so they cannot register the same game shortcuts.
        using (var instance = new Mutex(true, @"Local\PoE2ShopDesk", out firstInstance))
        {
            if (!firstInstance)
            {
                MessageBox.Show("The overlay is already running. Open it from the Windows system tray.", AppInfo.Name);
                return;
            }

            GameWindows.EnablePhysicalCoordinates();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            UpdateDownloader.CleanUp();
            using (var app = new OverlayApp(args.Length == 1 && args[0] == "--settings"))
                Application.Run(app);
        }
    }
}

internal enum DeskTab
{
    Vendor, Price, Craft, Favorites, Seller, Infusions, Expedition, Hotkeys, Settings, Diagnostics
}

internal sealed partial class OverlayApp : ApplicationContext
{
    private const int VendorHotkey = 1;
    private const int PriceHotkey = 2;
    private const int VendorScanHotkey = 3;
    private const int SellerRetryHotkey = 4;
    private const int SellerSkipHotkey = 7;
    private const int SellerStepHotkey = 8;
    private const int SellerPauseHotkey = 13;
    private const int AlternateVendorHotkey = 12;
    private readonly ShopSettings settings;
    private readonly DeskWindow desk;
    private readonly VendorButton button = new VendorButton();
    private readonly ClipboardNotice clipboardNotice = new ClipboardNotice();
    private readonly VendorPickerMenu filters = new VendorPickerMenu();
    private readonly VendorMatchOverlay matchOverlay = new VendorMatchOverlay();
    private readonly InfusionOverlay infusions = new InfusionOverlay();
    private readonly VendorDismissal vendorDismissal;
    private readonly NotifyIcon tray;
    private bool updateBalloon;
    private int gloryRequest;
    private readonly Timer foregroundTimer = new Timer { Interval = 160 };
    private readonly Timer shortcutTimer = new Timer { Interval = 20 };
    private readonly ScanShortcutDiagnostics scanDiagnostics = new ScanShortcutDiagnostics();
    private readonly Timer copiedTimer = new Timer { Interval = 2400 };
    private readonly Timer vendorLifetime = new Timer { Interval = 15000 };
    private readonly Timer whisperTimer = new Timer { Interval = 500 };
    private readonly TradeWhisperWatcher whisperWatcher = new TradeWhisperWatcher();
    private readonly ToolStripMenuItem whisperMenu = new ToolStripMenuItem("Extra whisper sound");
    private IntPtr game;
    private IntPtr clipboardNoticeWindow;
    private IntPtr vendorWindow;
    private Rectangle vendorClient;
    private DateTime keepOutlinesForCaptureUntil;
    private int vendorRevision;
    private bool keysRequested;
    private bool vendorKeyRegistered;
    private bool priceKeyRegistered;
    private bool scanKeyRegistered;
    private bool alternateVendorRegistered;
    private bool warnedAboutHotkey;
    private bool warnedAboutScanKey;
    private bool scanning;
    private bool sellerKeysRequested;
    private readonly List<int> sellerShortcuts = new List<int>();

    public OverlayApp(bool openSettings)
    {
        const string settingsWarning = "Could not read saved settings. The starter preset is available.";
        ShopSettings loaded = null;
        try { loaded = ShopSettings.LoadProfile(AppInfo.SettingsPath, AppDomain.CurrentDomain.BaseDirectory); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (InvalidOperationException) { }
        settings = loaded ?? ShopSettings.CreateDefault();
        DebugLog.Write("Session", AppInfo.Name + " v" + AppInfo.Version + " started. Focus PoE2 to activate shortcuts.");

        desk = new DeskWindow(settings, SaveSettings);
        desk.Presets.CopyRequested += CopyFilter;
        desk.Price.LeagueChanged += delegate
        {
            settings.League = desk.Price.League;
            desk.Favorites.League = settings.League;
            SyncExpeditionLeague(settings.League);
            SaveSettings();
        };
        desk.Favorites.LeagueChanged += delegate
        {
            settings.League = desk.Favorites.League;
            desk.Price.League = settings.League;
            SyncExpeditionLeague(settings.League);
            SaveSettings();
        };
        desk.ShortcutPressed += (id, key, time) => OnShortcut(id, key, time, false);
        desk.ScanKeyPressed += scanDiagnostics.DeviceKey;
        InitializeOverlayWheel();
        desk.LootEditorRequested += OpenLootEditor;
        ConfigureTradeLink();
        desk.Hotkeys.ShortcutsChanged += delegate
        {
            ConfigureTradeLink();
            warnedAboutExpeditionKey = warnedAboutScanKey = false;
            if (vendorWindow != IntPtr.Zero) DismissVendor();
            SetSellerTarget(IntPtr.Zero);
            SetGameHotkeys(false);
            desk.Presets.RefreshHotkey();
            desk.Seller.RefreshHotkey();
            desk.Expedition.SetShortcut(OverlayShortcuts.ScanLabel(settings));
            UpdateShortcutFocus();
        };
        desk.Seller.RotationChanged += UpdateShortcutFocus;
        desk.Favorites.LeagueResolved += delegate { SyncExpeditionLeague(desk.Favorites.ResolvedLeague); };
        desk.Seller.WhisperSettingsChanged += ConfigureWhisperSound;
        desk.Seller.TestWhisperSound += PlayWhisperSound;
        desk.Infusions.LearnGloryRequested += LearnGlory;
        desk.Settings.UpdateStarted += ExitThread;
        desk.Shown += delegate { RefreshGame(); desk.Settings.StartUpdates(); };
        desk.FormClosed += delegate { ExitThread(); };
        button.OpenRequested += delegate { OpenManualPicker(game); };
        filters.Closed += OnPickerClosed;
        vendorDismissal = new VendorDismissal(OnVendorKeyDown, OnVendorPointerAction);
        vendorLifetime.Tick += delegate
        {
            if (copyWatch.Active && !copyWatch.Attempted && expeditionRows != null &&
                Array.Exists(expeditionRows, row => row.Row.Ritual != null && row.Row.Ritual.Verify))
                DebugLog.Write("Verify", "No slot copy detected before timeout. Try a Verify slot key in Hotkeys.");
            if (expeditionOverlay.Visible)
                DebugLog.Write("Rewards", "Results expired after 15 seconds. Scan again to verify a slot.");
            DismissVendor();
        };

        var trayMenu = new ContextMenuStrip();
        trayMenu.Items.Add("Vendor filters…", null, delegate { ShowDesk(DeskTab.Vendor); });
        trayMenu.Items.Add("Price check…", null, delegate { ShowDesk(DeskTab.Price); });
        trayMenu.Items.Add("Master Crafter…", null, delegate { ShowDesk(DeskTab.Craft); });
        trayMenu.Items.Add("Price favorites…", null, delegate { ShowDesk(DeskTab.Favorites); });
        trayMenu.Items.Add("Chat Seller…", null, delegate { ShowDesk(DeskTab.Seller); });
        whisperMenu.Click += delegate { desk.Seller.ToggleWhisperSound(); };
        trayMenu.Items.Add(whisperMenu);
        trayMenu.Items.Add("Infusions…", null, delegate { ShowDesk(DeskTab.Infusions); });
        trayMenu.Items.Add("Rewards…", null, delegate { ShowDesk(DeskTab.Expedition); });
        trayMenu.Items.Add("Loot filter…", null, delegate { OpenLootEditor(); });
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Hotkeys…", null, delegate { ShowDesk(DeskTab.Hotkeys); });
        var settingsMenu = trayMenu.Items.Add("Settings…", null, delegate { ShowDesk(DeskTab.Settings); });
        trayMenu.Items.Add("Debug Log…", null, delegate { ShowDesk(DeskTab.Diagnostics); });
        trayMenu.Items.Add("Exit", null, delegate { ExitThread(); });
        tray = new NotifyIcon
        {
            Text = AppInfo.Name,
            Icon = desk.Icon,
            Visible = true,
            ContextMenuStrip = trayMenu
        };
        tray.DoubleClick += delegate { ShowDesk(DeskTab.Vendor); };
        tray.BalloonTipClicked += delegate { if (updateBalloon) ShowDesk(DeskTab.Settings); };
        desk.Settings.UpdateAvailable += delegate(Version version, bool automatic)
        {
            if (version == null)
            {
                settingsMenu.Text = "Settings…";
                updateBalloon = false;
                return;
            }
            settingsMenu.Text = "Settings · Update to " + version + "…";
            if (automatic)
            {
                updateBalloon = true;
                tray.ShowBalloonTip(5000, AppInfo.Name + " " + version + " is available",
                    "Open Settings and choose Update now to install it.", ToolTipIcon.Info);
            }
        };
        foregroundTimer.Tick += delegate { RefreshGame(); };
        shortcutTimer.Tick += delegate
        {
            // Pick up a switch back to the game before the next HUD capture.
            if (GameWindows.Foreground != lastForeground) UpdateShortcutFocus();
            if (game == IntPtr.Zero || GameWindows.Foreground != game || filters.Visible) return;
            SetScanTarget(game);
            if (scanDiagnostics.Poll(scanFunction, settings.ExpeditionF6, expeditionRegistered, alternateExpeditionRegistered))
                OnShortcut(ExpeditionHotkey, scanFunction, 0, true);
            if (stashGrid != null || ritualGrid != null) PollSlotCopy();
        };
        copiedTimer.Tick += delegate { HideClipboardNotice(); };
        whisperTimer.Tick += delegate
        {
            whisperWatcher.Poll(GameWindows.GameFocused, PlayWhisperSound);
        };
        ConfigureWhisperSound();
        foregroundTimer.Start();
        shortcutTimer.Start();
        ShowDesk(openSettings ? DeskTab.Settings : DeskTab.Vendor);
        if (loaded == null)
            desk.Presets.ShowStatus(settingsWarning);
    }

    private void ShowDesk(DeskTab tab, bool inGame = false)
    {
        desk.SelectTab(tab);
        desk.TopMost = inGame;
        if (inGame)
        {
            Rectangle work = Screen.FromHandle(game).WorkingArea;
            desk.StartPosition = FormStartPosition.Manual;
            desk.Location = new Point(work.Left + Math.Max(0, (work.Width - desk.Width) / 2),
                work.Top + Math.Max(0, (work.Height - desk.Height) / 2));
        }
        if (!desk.Visible)
            desk.Show();
        if (desk.WindowState == FormWindowState.Minimized)
            desk.WindowState = FormWindowState.Normal;
        desk.Activate();
    }

    private async void LearnGlory()
    {
        int request = ++gloryRequest;
        var options = settings.Infusions;
        desk.Hide();
        // A countdown toast could cover the skill bar during capture.
        await Task.Delay(5000);
        if (request != gloryRequest || desk.IsDisposed) return;
        if (desk.Visible || options != settings.Infusions || !options.TrackGlory)
        {
            Notify("Glory capture cancelled. No new icon was learned.");
            return;
        }
        var active = GameWindows.Foreground;
        Rectangle client;
        string reference = null;
        if (GameWindows.TryGetGameArea(active, out client) && client.Width >= 640 && client.Height >= 480)
        {
            try
            {
                var slot = SkillBar.Area(client.Size, options.GlorySlot);
                using (var icon = InfusionOverlay.CaptureRegion(active, client, Screen.FromHandle(active).Bounds, slot))
                {
                    Rectangle current;
                    if (icon != null && GameWindows.Foreground == active &&
                        GameWindows.TryGetClientBounds(active, out current) && current == client)
                        reference = GloryReader.Learn(icon);
                }
            }
            catch (InvalidOperationException) { }
            catch (ArgumentException) { }
            catch (ExternalException) { }
        }
        if (reference == null)
            Notify("Could not read the Glory skill. Check its slot and keep the lit icon visible, then try again.");
        else if (desk.Infusions.SetGloryReference(reference))
            Notify("Glory ready icon saved. The gold badge lights up when this icon matches.");
        else
            Notify("Could not save the Glory ready icon. Check your settings and try again.");
    }

    private void RefreshGame()
    {
        IntPtr active = GameWindows.Foreground;
        if (clipboardNotice.Visible && active != clipboardNoticeWindow)
            HideClipboardNotice();
        Rectangle client;
        if (vendorWindow != IntPtr.Zero)
        {
            bool inSameGame = active == vendorWindow &&
                GameWindows.TryGetGameArea(active, out client) && client == vendorClient;
            bool trackingPanel = stashVisibility != null || ritualVisibility != null || runeshapeVisibility != null;
            if (!inSameGame && (trackingPanel || !HasPickerFocus(active)))
            {
                if (!trackingPanel && KeepOutlinesForCapture)
                {
                    if (filters.Visible)
                        filters.Close();
                }
                else
                    DismissVendor();
            }
        }
        RefreshExpeditionAge();
        desk.Favorites.RefreshAge();
        bool inGame = UpdateShortcutFocus(active, out client);
        UpdateLootEditorFocus(inGame);
        if (pickingLoot)
        {
            CheckLootPicker();
            return;
        }
        if (filters.Visible)
        {
            infusions.ClearRings();
            return;
        }

        if (inGame && settings.Infusions.CanTrack && vendorWindow == IntPtr.Zero && !scanning)
            infusions.Track(game, client, settings.Infusions);
        else
            infusions.ClearRings();
        if (desk.Visible && desk.TopMost && !inGame && active != desk.Handle && !desk.ContainsFocus)
            desk.TopMost = false;

        if (!inGame || !settings.ShowGameButton)
        {
            button.Hide();
            return;
        }

        Rectangle screen = Screen.FromHandle(game).WorkingArea;
        Rectangle area = Rectangle.Intersect(screen, client);
        if (area.Width < button.Width + 24 || area.Height < button.Height + 24)
        {
            button.Hide();
            return;
        }
        var location = new Point(area.Right - button.Width - 14, area.Top + (area.Height - button.Height) / 2);
        if (button.Location != location)
            button.Location = location;
        if (!button.Visible)
            button.Show();
    }

    private void SetGameHotkeys(bool enabled)
    {
        if (keysRequested == enabled)
            return;
        keysRequested = enabled;
        DebugLog.Write("Focus", enabled ? "PoE2 active." : "PoE2 lost focus. Game shortcuts paused.");
        SetExpeditionShortcut(enabled);
        if (!enabled)
        {
            scanInput.Stop();
            vendorInput.Stop();
            shortcutGeneration++;
            if (vendorKeyRegistered)
                desk.RemoveShortcut(VendorHotkey);
            if (priceKeyRegistered)
                desk.RemoveShortcut(PriceHotkey);
            if (scanKeyRegistered)
                desk.RemoveShortcut(VendorScanHotkey);
            if (alternateVendorRegistered)
                desk.RemoveShortcut(AlternateVendorHotkey);
            alternateVendorRegistered = false;
            vendorKeyRegistered = false;
            priceKeyRegistered = false;
            scanKeyRegistered = false;
            return;
        }
        vendorKeyRegistered = desk.AddShortcut(VendorHotkey, Keys.V);
        priceKeyRegistered = desk.AddShortcut(PriceHotkey, Keys.P);
        string vendor = settings.VendorKey;
        vendorFunction = OverlayShortcuts.Key(vendor);
        bool modified = OverlayShortcuts.Modified(vendor);
        scanKeyRegistered = desk.AddShortcut(VendorScanHotkey, vendorFunction, modified ? 3u : 0u);
        alternateVendorRegistered = !modified && desk.AddShortcut(AlternateVendorHotkey, vendorFunction);
        if (!modified) CapturePlainKey(vendorInput, VendorScanHotkey, vendorFunction);
        DebugLog.Write("Shortcuts", "Vendor filters. " + vendor + (scanKeyRegistered ? " registered." :
            vendorInput.Listening ? " using direct capture." : " unavailable.") +
            (modified ? "" : " Ctrl+Alt+" + vendor + (alternateVendorRegistered ? " registered." : " unavailable.")) +
            " Copied item. Ctrl+Alt+P " + (priceKeyRegistered ? "registered." : "unavailable."));
        if (!scanKeyRegistered && !vendorInput.Listening && !warnedAboutScanKey)
        {
            warnedAboutScanKey = true;
            string message = vendor + " is unavailable. Choose another vendor key in Hotkeys." +
                (alternateVendorRegistered ? " Ctrl+Alt+" + vendor + " also works." : "");
            desk.Presets.ShowStatus(message);
            Notify(message);
        }
        if (!warnedAboutHotkey && (!vendorKeyRegistered || !priceKeyRegistered))
        {
            warnedAboutHotkey = true;
            Notify("A Poe2 Overlay shortcut is in use. The vendor button and Price check tab are available.");
        }
    }

    private async void OnShortcut(int id, Keys function, int messageTime, bool recovered, bool captured = false)
    {
        if (pickingLoot) return;
        if (id == TradeArmHotkey)
        {
            TradeShortcut(function, messageTime);
            return;
        }
        bool vendorScan = id == VendorScanHotkey || id == AlternateVendorHotkey;
        bool sellerStep = id == SellerStepHotkey;
        bool togglePause = id == SellerPauseHotkey;
        string key = id == ExpeditionHotkey ? settings.ScanKey : id == AlternateExpeditionHotkey ? "Ctrl+Alt+" + settings.ScanKey :
            id == VendorScanHotkey ? settings.VendorKey : id == AlternateVendorHotkey ? "Ctrl+Alt+" + settings.VendorKey :
            id == PriceHotkey ? "Ctrl+Alt+P" : null;
        Rectangle client;
        IntPtr active = GameWindows.Foreground;
        if (active != game || !GameWindows.TryGetGameArea(active, out client))
        {
            if (sellerStep || togglePause) DebugLog.Write("Seller", "Ignored shortcut after a focus change.");
            if (active != game) UpdateShortcutFocus();
            if (key != null) DebugLog.Write("Shortcut", key + " ignored. PoE2 is no longer active.");
            return;
        }
        if (id == ExpeditionHotkey || id == AlternateExpeditionHotkey)
        {
            bool alternate = id == AlternateExpeditionHotkey;
            if (!keysRequested || function != scanFunction || (recovered && active != scanTarget) ||
                (alternate ? !alternateExpeditionRegistered : !settings.ExpeditionF6 ||
                    (captured ? !scanInput.Listening : !expeditionRegistered || scanInput.Duplicate(messageTime))))
                return;
            SetScanTarget(active);
            if (!recovered && !scanDiagnostics.Delivered(alternate, messageTime)) return;
        }
        if (vendorScan && (function != vendorFunction || (id == AlternateVendorHotkey ? !alternateVendorRegistered :
            captured ? !vendorInput.Listening : !scanKeyRegistered || vendorInput.Duplicate(messageTime)))) return;
        if (id == VerifySlotHotkey)
        {
            if ((captured ? verifyInput.Listening : verifyRegistered && !verifyInput.Duplicate(messageTime)) &&
                function == verifyFunction && active == vendorWindow && client == vendorClient)
                TryConfirmSlot(true);
            return;
        }
        if (key != null)
        {
            DebugLog.Write("Shortcut", key + (captured ? " captured directly. " : recovered ? " received via backup. " : " received. ") +
                (vendorScan ? "Vendor filters. Use " + OverlayShortcuts.ScanLabel(settings) + " for stash prices." :
                id == PriceHotkey ? "Checking copied item." : "Stash and rewards."));
            if (id != PriceHotkey)
                GameWindows.LogDisplay(active, client);
        }
        if (id == ExpeditionHotkey || id == AlternateExpeditionHotkey)
            await ScanExpedition(active, client);
        else if (vendorScan)
            ScanVendor(active, client);
        else if (id == VendorHotkey)
            OpenManualPicker(active);
        else if (id == PriceHotkey)
        {
            DismissVendor();
            ShowDesk(DeskTab.Price, true);
            desk.Price.ReadClipboardItem();
        }
        else if ((sellerStep || togglePause || id == SellerRetryHotkey || id == SellerSkipHotkey) &&
            desk.Seller.IsActive && !filters.Visible)
        {
            if (!togglePause && (desk.Seller.IsPaused || desk.Seller.IsSubmitting || pauseShortcut.Queued))
                return;
            string message;
            if (sellerStep || togglePause)
            {
                SellerShortcut shortcut = sellerStep ? stepShortcut : pauseShortcut;
                string binding = sellerStep ? settings.SellerKey : settings.SellerPauseKey;
                if (active != shortcut.Target || (captured ? !shortcut.Input.Listening : !shortcut.Registered) ||
                    function != OverlayShortcuts.Key(binding) || unchecked(messageTime - shortcut.ArmedAt) < 0)
                    return;
                if (unchecked(Environment.TickCount - messageTime) > 700)
                {
                    DebugLog.Write("Seller", "Discarded a delayed " + binding + " press. Check the rotation and press again.");
                    return;
                }
                DebugLog.Write("Seller", binding + (captured ? " captured directly." : " received from Windows."));
            }
            if (togglePause)
                message = desk.Seller.TogglePause();
            else if (sellerStep)
            {
                int generation = stepShortcut.Generation;
                Func<bool> focused = () => SellerWindowStillFocused(active, generation);
                if (!focused()) return;
                sellerReceived = true;
                message = await desk.Seller.GameNextStep(
                    text => SellerChatSubmit.PasteDraftAsync(text, focused),
                    () => SellerChatSubmit.PressEnterAsync(focused));
                if (!focused() || String.IsNullOrEmpty(message))
                    return;
            }
            else if (!sellerKeysRequested || !sellerShortcuts.Contains(id))
                return;
            else if (id == SellerRetryHotkey)
                message = desk.Seller.RetryJoin();
            else
                message = desk.Seller.Skip();
            var area = Rectangle.Intersect(client, Screen.FromHandle(active).WorkingArea);
            var anchor = new Point(Math.Max(area.Left, area.Right - 440), area.Top + 82);
            if (GameWindows.Foreground == active && clipboardNotice.ShowNear(anchor, area, message))
            {
                clipboardNoticeWindow = active;
                copiedTimer.Stop();
                copiedTimer.Start();
            }
        }
    }

    private void SetSellerHotkeys(bool enabled)
    {
        if (sellerKeysRequested == enabled)
            return;
        sellerKeysRequested = enabled;
        if (!enabled)
        {
            foreach (int shortcut in sellerShortcuts)
                desk.RemoveShortcut(shortcut);
            sellerShortcuts.Clear();
            return;
        }
        if (desk.AddShortcut(SellerRetryHotkey, Keys.J))
            sellerShortcuts.Add(SellerRetryHotkey);
        if (desk.AddShortcut(SellerSkipHotkey, Keys.K))
            sellerShortcuts.Add(SellerSkipHotkey);
        if (sellerShortcuts.Count < 2)
            desk.Seller.ShowStatus("A Chat Seller shortcut is in use. Its button is available in Poe2 Overlay.");
    }

    private async void ScanVendor(IntPtr source, Rectangle client)
    {
        if (scanning)
        {
            DebugLog.Write("Vendor", "A vendor scan is already running.");
            return;
        }

        DismissVendor();
        int revision = BeginVendor(source, client);
        scanning = true;
        try
        {
            Rectangle visible = Rectangle.Intersect(client, Screen.FromHandle(source).Bounds);
            if (GameWindows.Foreground != source)
            {
                DebugLog.Write("Vendor", "Lost focus before capture.");
                return;
            }

            VendorPanel panel;
            Rectangle[] matches = new Rectangle[0];
            using (Bitmap frame = VendorScreenCapture.Capture(visible))
            {
                if (GameWindows.Foreground != source)
                {
                    DebugLog.Write("Vendor", "Lost focus during capture.");
                    return;
                }
                panel = await VendorSearchDetector.FindAsync(frame);
                if (revision == vendorRevision && panel != null && settings.ShowPurpleMatches)
                    matches = await Task.Run(() =>
                        VendorMatchDetector.FindInGrid(frame, panel.ItemGrid, panel.GridRows, panel.SearchField.Top));
            }

            Rectangle current;
            if (desk.IsDisposed || revision != vendorRevision || GameWindows.Foreground != source ||
                !GameWindows.TryGetGameArea(source, out current) || current != client || filters.Visible)
            {
                DebugLog.Write("Vendor", "Scan cancelled or game window changed.");
                return;
            }

            if (panel != null)
            {
                DebugLog.Write("Vendor", "Search field found." +
                    (settings.ShowPurpleMatches ? " Matches detected " + matches.Length + "." : ""));
                Rectangle field = panel.SearchField;
                for (int i = 0; i < matches.Length; i++)
                    matches[i].Offset(visible.Location);
                matchOverlay.ShowMatches(matches);
                OpenPicker(new Point(visible.Left + field.Left, visible.Top + field.Top - 4),
                    matchCount: settings.ShowPurpleMatches ? (int?)matches.Length : null);
            }
            else
            {
                DebugLog.Write("Vendor", "No vendor search field detected. Opening presets.");
                OpenPicker(null, true);
            }
        }
        catch (InvalidOperationException ex)
        {
            DebugLog.Error("Vendor", "Vendor scan unavailable.", ex);
            if (!desk.IsDisposed)
                Notify("Vendor scan unavailable. Use Ctrl+Alt+V to open presets.");
        }
        catch (ArgumentOutOfRangeException ex)
        {
            DebugLog.Error("Vendor", "Game window outside capture limits.", ex);
            if (!desk.IsDisposed)
                Notify("The game window could not be scanned. Use Ctrl+Alt+V to open presets.");
        }
        finally
        {
            scanning = false;
            if (revision == vendorRevision && !filters.Visible && !matchOverlay.Visible)
                DismissVendor();
        }
    }

    private void OpenManualPicker(IntPtr source)
    {
        if (filters.Visible)
        {
            DismissVendor();
            return;
        }

        Rectangle client;
        if (!GameWindows.TryGetGameArea(source, out client))
            return;
        DismissVendor();
        BeginVendor(source, client);
        OpenPicker(null);
    }

    private void OpenPicker(Point? searchAnchor, bool scanMissed = false, int? matchCount = null)
    {
        while (filters.Items.Count > 0)
        {
            ToolStripItem previous = filters.Items[0];
            filters.Items.RemoveAt(0);
            previous.Dispose();
        }
        if (scanMissed)
        {
            filters.Items.Add(new ToolStripMenuItem("Shop field not found · choose a preset to copy") { Enabled = false });
            filters.Items.Add(new ToolStripMenuItem("Use " + OverlayShortcuts.ScanLabel(settings) + " for stash prices") { Enabled = false });
            filters.Items.Add(new ToolStripSeparator());
        }
        else if (matchCount.HasValue)
        {
            string status = matchCount.Value == 0 ? "No gold matches detected · apply filter, then " + settings.VendorKey :
                matchCount.Value == 1 ? "1 item outlined in purple" : matchCount.Value + " items outlined in purple";
            filters.Items.Add(new ToolStripMenuItem(status) { Enabled = false });
            filters.Items.Add(new ToolStripSeparator());
        }
        if (settings.Presets.Count == 0)
            filters.Items.Add(new ToolStripMenuItem("No saved filters") { Enabled = false });
        foreach (VendorPreset preset in settings.Presets)
        {
            string name = preset.Name.Replace("&", "&&");
            var item = new ToolStripMenuItem { Text = name };
            item.Click += delegate { CopyPreset(preset.Pattern, searchAnchor ?? filters.Location); };
            filters.Items.Add(item);
        }
        filters.Items.Add(new ToolStripSeparator());
        if (matchOverlay.Visible)
            filters.Items.Add("Keep purple outlines", null, delegate { filters.Close(ToolStripDropDownCloseReason.ItemClicked); });
        filters.Items.Add("Manage presets…", null, delegate { DismissVendor(); ShowDesk(DeskTab.Vendor); });
        if (searchAnchor.HasValue)
            filters.Show(searchAnchor.Value, ToolStripDropDownDirection.AboveRight);
        else if (button.Visible)
            filters.Show(button, new Point(button.Width, button.Height), ToolStripDropDownDirection.BelowLeft);
        else
            filters.Show(Cursor.Position);
        RestartVendorLifetime();
    }

    private int BeginVendor(IntPtr source, Rectangle client)
    {
        infusions.ClearRings();
        HideClipboardNotice();
        vendorWindow = source;
        vendorClient = client;
        vendorDismissal.Start();
        RestartVendorLifetime();
        return ++vendorRevision;
    }

    private void RestartVendorLifetime()
    {
        vendorLifetime.Stop();
        vendorLifetime.Start();
    }

    private bool HasPickerFocus(IntPtr window)
    {
        return filters.Visible && filters.IsHandleCreated && window == filters.Handle ||
            button.Visible && button.IsHandleCreated && window == button.Handle;
    }

    private void OnPickerClosed(object sender, ToolStripDropDownClosedEventArgs e)
    {
        if (vendorWindow == IntPtr.Zero)
            return;
        if (e.CloseReason != ToolStripDropDownCloseReason.ItemClicked)
        {
            if (!KeepOutlinesForCapture)
                DismissVendor();
            return;
        }

        int revision = vendorRevision;
        desk.BeginInvoke((Action)delegate
        {
            if (revision == vendorRevision && !matchOverlay.Visible && !filters.Visible)
                DismissVendor();
        });
    }

    private void OnVendorPointerAction(Point pointer, bool leftClick)
    {
        if (KeepOutlinesForCapture && GameWindows.Foreground != vendorWindow)
            return;
        if (leftClick && TryRefreshRitual(pointer))
            return;
        if (!filters.Visible || !filters.Bounds.Contains(pointer))
            ScheduleVendorDismissal();
    }

    private void OnVendorKeyDown(Keys key)
    {
        if (key == Keys.C && TryConfirmSlot(false))
            return;
        if (rewardScanPending && key == verifyFunction && key != Keys.None && TryConfirmSlot(true))
            return;
        if (VendorDismissal.IsScreenshotShortcut(key))
        {
            if (matchOverlay.Visible || (expeditionOverlay.Visible && !rewardScanPending))
                keepOutlinesForCaptureUntil = DateTime.UtcNow.AddSeconds(2);
            return;
        }
        if (KeepOutlinesForCapture && GameWindows.Foreground != vendorWindow)
            return;

        bool modifier = key == Keys.ControlKey || key == Keys.LControlKey || key == Keys.RControlKey ||
            key == Keys.Menu || key == Keys.LMenu || key == Keys.RMenu ||
            key == Keys.ShiftKey || key == Keys.LShiftKey || key == Keys.RShiftKey ||
            key == Keys.LWin || key == Keys.RWin;
        bool shortcut = key == vendorFunction || key == scanFunction ||
            ((verifyRegistered || verifyInput.Listening) && key == verifyFunction);
        if (key == Keys.Escape || (!modifier && !shortcut && !filters.ContainsFocus))
            ScheduleVendorDismissal();
    }

    private bool KeepOutlinesForCapture
    {
        get { return (matchOverlay.Visible || (expeditionOverlay.Visible && !rewardScanPending)) &&
            DateTime.UtcNow < keepOutlinesForCaptureUntil; }
    }

    private void ScheduleVendorDismissal()
    {
        if (desk.IsDisposed || !desk.IsHandleCreated)
            return;
        int revision = vendorRevision;
        desk.BeginInvoke((Action)delegate
        {
            if (revision == vendorRevision)
            {
                if (expeditionOverlay.Visible || rewardScanPending)
                    DebugLog.Write("Rewards", "Closing scan after keyboard, click or scroll input.");
                DismissVendor();
            }
        });
    }

    private void DismissVendor()
    {
        vendorRevision++;
        DismissExpedition();
        vendorWindow = IntPtr.Zero;
        vendorClient = Rectangle.Empty;
        keepOutlinesForCaptureUntil = DateTime.MinValue;
        vendorLifetime.Stop();
        vendorDismissal.Stop();
        matchOverlay.Hide();
        if (filters.Visible)
            filters.Close();
    }

    private void CopyPreset(string pattern, Point anchor)
    {
        IntPtr source = vendorWindow;
        Rectangle client = vendorClient;
        if (matchOverlay.Visible)
            filters.Close(ToolStripDropDownCloseReason.ItemClicked);
        else
            DismissVendor();
        if (!TryCopyFilter(pattern))
            return;

        const string message = "Copied to clipboard";
        desk.Presets.ShowStatus(message);
        IntPtr active = GameWindows.Foreground;
        if (source != IntPtr.Zero && active == source)
        {
            Rectangle area = Rectangle.Intersect(client, Screen.FromHandle(source).WorkingArea);
            if (clipboardNotice.ShowNear(anchor, area))
            {
                clipboardNoticeWindow = source;
                copiedTimer.Stop();
                copiedTimer.Start();
                return;
            }
        }
        Notify(message);
    }

    private void CopyFilter(string pattern)
    {
        if (TryCopyFilter(pattern))
            desk.Presets.ShowStatus("Copied to clipboard");
    }

    private bool TryCopyFilter(string pattern)
    {
        if (TrySetClipboardText(pattern))
            return true;
        desk.Presets.ShowStatus("Clipboard is busy. Choose the filter again.");
        Notify("Clipboard is busy. Choose the filter again.");
        return false;
    }

    internal static bool TrySetClipboardText(string text)
    {
        try
        {
            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, false, text);
            Clipboard.SetDataObject(data, true, 3, 45);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }

    private void HideClipboardNotice()
    {
        copiedTimer.Stop();
        clipboardNotice.Hide();
        clipboardNoticeWindow = IntPtr.Zero;
    }

    private bool SaveSettings()
    {
        try
        {
            settings.Save(AppInfo.SettingsPath);
            return true;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        const string message = @"Could not save settings. Check write access to %LOCALAPPDATA%\Poe2Overlay.";
        desk.Presets.ShowStatus(message);
        Notify(message);
        return false;
    }

    private void Notify(string message)
    {
        updateBalloon = false;
        tray.ShowBalloonTip(2400, AppInfo.Name, message, ToolTipIcon.Info);
    }

    private void ConfigureWhisperSound()
    {
        TradeChatSettings seller = settings.ChatSeller;
        whisperWatcher.Configure(seller, GameWindows.FindClientLog);
        whisperTimer.Enabled = whisperWatcher.HasLog;
        whisperMenu.Checked = seller != null && seller.WhisperAlertsEnabled;
        desk.Seller.ShowWhisperLogStatus(whisperWatcher.HasLog);
    }

    private static void PlayWhisperSound()
    {
        SystemSounds.Asterisk.Play();
    }

    protected override void ExitThreadCore()
    {
        gloryRequest++;
        if (lootPicker != null) lootPicker.DialogResult = DialogResult.Abort;
        if (lootEditor != null) lootEditor.Dispose();
        foregroundTimer.Dispose();
        CloseTradeLink();
        DisposeOverlayWheel();
        copiedTimer.Dispose();
        whisperTimer.Dispose();
        whisperWatcher.Configure(null, null);
        DismissVendor();
        vendorLifetime.Dispose();
        vendorDismissal.Dispose();
        matchOverlay.Dispose();
        expeditionOverlay.Dispose();
        infusions.Dispose();
        SetGameHotkeys(false);
        shortcutTimer.Dispose();
        SetSellerTarget(IntPtr.Zero);
        stepShortcut.Input.Dispose();
        pauseShortcut.Input.Dispose();
        vendorInput.Dispose();
        verifyInput.Dispose();
        scanInput.Dispose();
        filters.Dispose();
        tray.Visible = false;
        tray.ContextMenuStrip.Dispose();
        tray.Dispose();
        button.Dispose();
        clipboardNotice.Dispose();
        desk.Dispose();
        base.ExitThreadCore();
    }
}

internal sealed class DeskWindow : Form
{
    private readonly TabControl tabs = new TabControl();
    private readonly ShopSettings preferences;
    internal readonly ScoutMarket Scout = new ScoutMarket();
    internal readonly PriceFavoritesMarket Exchange = new PriceFavoritesMarket();

    public VendorPresetsPanel Presets { get; private set; }
    public PriceCheckPanel Price { get; private set; }
    internal CraftPanel Craft { get; private set; }
    public PriceFavoritesPanel Favorites { get; private set; }
    public TradeChatPanel Seller { get; private set; }
    public ExpeditionPanel Expedition { get; private set; }
    public InfusionPanel Infusions { get; private set; }
    public SettingsPanel Settings { get; private set; }
    public HotkeysPanel Hotkeys { get; private set; }
    internal event Action LootEditorRequested;
    public event Action<int, Keys, int> ShortcutPressed;
    internal readonly ScanKeyInput ScanInput = new ScanKeyInput();
    internal event Action<bool, Keys, int> ScanKeyPressed;
    internal Action RitualCopyPressed;

    public DeskWindow(ShopSettings settings, Func<bool> saveSettings)
    {
        preferences = settings;
        Text = AppInfo.Name;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = new Font("Segoe UI", 10F);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(790, 550);
        MinimumSize = new Size(680, 480);

        var toolbar = new TableLayoutPanel { Height = 43, Dock = DockStyle.Top, BackColor = Color.FromArgb(35, 49, 65),
            ColumnCount = 4, RowCount = 1, Padding = new Padding(10,0,10,0) };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        toolbar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var show = new CheckBox
        {
            Text = "Show presets in game",
            ForeColor = Color.White,
            Checked = settings.ShowGameButton,
            AutoEllipsis = true,
            Dock = DockStyle.Fill
        };
        show.CheckedChanged += delegate
        {
            if (settings.ShowGameButton == show.Checked)
                return;
            bool before = settings.ShowGameButton;
            settings.ShowGameButton = show.Checked;
            if (!saveSettings())
            {
                settings.ShowGameButton = before;
                show.Checked = before;
            }
        };
        toolbar.Controls.Add(show, 0, 0);
        var loot = new Button { Text = "Loot filter…", AutoSize = true, FlatStyle = FlatStyle.Flat,
            ForeColor = Color.White, BackColor = Color.FromArgb(61, 74, 95), Anchor = AnchorStyles.None };
        loot.FlatAppearance.BorderSize = 0;
        loot.Click += delegate { if (LootEditorRequested != null) LootEditorRequested(); };
        toolbar.Controls.Add(loot, 1, 0);
        Settings = new SettingsPanel(settings, saveSettings, ReleaseChecker.CheckAsync,
            UpdateDownloader.DownloadAsync, package => package.Start());
        var versionLink = new LinkLabel
        {
            Text = AppInfo.Name + "  v" + ReleaseChecker.CurrentVersion,
            Dock = DockStyle.Fill, AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleRight, LinkColor = Color.White,
            ActiveLinkColor = Color.LightCyan, LinkBehavior = LinkBehavior.HoverUnderline
        };
        versionLink.LinkClicked += delegate { SelectTab(DeskTab.Settings); };
        Settings.UpdateAvailable += delegate(Version version, bool automatic)
        {
            versionLink.Text = version == null ? AppInfo.Name + "  v" + ReleaseChecker.CurrentVersion :
                "Update available · v" + version;
            versionLink.LinkColor = version == null ? Color.White : Color.FromArgb(255, 213, 128);
        };
        toolbar.Controls.Add(versionLink, 3, 0);

        Presets = new VendorPresetsPanel(settings, saveSettings);
        Price = new PriceCheckPanel(Scout) { Dock = DockStyle.Fill, League = settings.League ?? "" };
        Craft = new CraftPanel(Price, Scout, Exchange);
        Craft.PriceRequested += delegate(Poe2ClipboardItem item) {
            SelectTab(DeskTab.Price);
            Price.ShowItem(item);
        };
        Price.CraftRequested += delegate(Poe2ClipboardItem item) {
            SelectTab(DeskTab.Craft);
            Craft.ShowItem(item);
        };
        var paste = CraftPanel.MakeButton("Paste item   Ctrl+V", true);
        paste.Anchor = AnchorStyles.None;
        paste.Click += delegate { PasteItem(); };
        toolbar.Controls.Add(paste, 2, 0);
        Favorites = new PriceFavoritesPanel(settings, saveSettings, Scout, Exchange);
        Seller = new TradeChatPanel(settings, saveSettings);
        Expedition = new ExpeditionPanel(settings, saveSettings);
        Hotkeys = new HotkeysPanel(settings, saveSettings);
        Expedition.ShortcutSettingsRequested += delegate { SelectTab(DeskTab.Hotkeys); };
        Seller.HotkeysRequested += delegate { SelectTab(DeskTab.Hotkeys); };
        Settings.HotkeysRequested += delegate { SelectTab(DeskTab.Hotkeys); };
        var vendorTab = new TabPage("Vendor filters");
        var priceTab = new TabPage("Price check");
        var craftTab = new TabPage("Master Crafter");
        var favoritesTab = new TabPage("Price favorites");
        var sellerTab = new TabPage("Chat Seller");
        var infusionsTab = new TabPage("Infusions");
        var expeditionTab = new TabPage("Rewards");
        vendorTab.Controls.Add(Presets);
        priceTab.Controls.Add(Price);
        craftTab.Controls.Add(Craft);
        favoritesTab.Controls.Add(Favorites);
        sellerTab.Controls.Add(Seller);
        Infusions = new InfusionPanel(settings, saveSettings);
        infusionsTab.Controls.Add(Infusions);
        expeditionTab.Controls.Add(Expedition);
        tabs.Dock = DockStyle.Fill;
        tabs.TabPages.Add(vendorTab);
        tabs.TabPages.Add(priceTab);
        tabs.TabPages.Add(craftTab);
        tabs.TabPages.Add(favoritesTab);
        tabs.TabPages.Add(sellerTab);
        tabs.TabPages.Add(infusionsTab);
        tabs.TabPages.Add(expeditionTab);
        var hotkeysTab = new TabPage("Hotkeys");
        hotkeysTab.Controls.Add(Hotkeys);
        tabs.TabPages.Add(hotkeysTab);
        var settingsTab = new TabPage("Settings");
        settingsTab.Controls.Add(Settings);
        tabs.TabPages.Add(settingsTab);
        var debugTab = new TabPage("Debug Log");
        var debugPanel = new DebugLogPanel(settings);
        debugTab.Controls.Add(debugPanel);
        tabs.TabPages.Add(debugTab);
        tabs.Multiline = true;
        Controls.Add(tabs);
        Controls.Add(toolbar);
        // A nested control's VisibleChanged is not reliable on a tab change.
        tabs.Selected += delegate(object sender, TabControlEventArgs e)
        {
            if (e.TabPage == debugTab) debugPanel.RefreshLog();
        };
        tabs.Deselected += delegate(object sender, TabControlEventArgs e)
        {
            if (e.TabPage == priceTab) Price.CancelLookup();
            if (e.TabPage == favoritesTab) Favorites.CancelLookup();
        };
        Deactivate += delegate { CancelPriceLookups(); };
        VisibleChanged += delegate { if (!Visible) CancelPriceLookups(); };
        Resize += delegate { if (WindowState == FormWindowState.Minimized) CancelPriceLookups(); };
    }

    private void CancelPriceLookups()
    {
        Price.CancelLookup();
        Favorites.CancelLookup();
    }

    public void SelectTab(DeskTab tab)
    {
        tabs.SelectedIndex = (int)tab;
    }

    private void PasteItem()
    {
        if (tabs.SelectedIndex == (int)DeskTab.Price)
            Price.ReadClipboardItem();
        else
        {
            SelectTab(DeskTab.Craft);
            Craft.ReadClipboardItem();
        }
    }

    // Preserve native paste in the seller, search and settings editors.
    internal static bool ItemPasteAllowed(Control focused)
    {
        for (Control c = focused; c != null; c = c.Parent)
        {
            TextBoxBase text = c as TextBoxBase;
            if (text != null && !text.ReadOnly) return false;
            ComboBox combo = c as ComboBox;
            if (combo != null && combo.DropDownStyle != ComboBoxStyle.DropDownList) return false;
            if (c is UpDownBase || c is DataGridView) return false;
        }
        return true;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing && preferences.CloseToTray)
        {
            e.Cancel = true;
            TopMost = false;
            Hide();
        }
        base.OnFormClosing(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.V) && ItemPasteAllowed(Control.FromChildHandle(msg.HWnd)))
        {
            PasteItem();
            return true;
        }
        if (keyData == Keys.Escape)
        {
            TopMost = false;
            Hide();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    public bool AddShortcut(int id, Keys key)
    {
        const uint ctrlAlt = 0x0002 | 0x0001;
        return AddShortcut(id, key, ctrlAlt);
    }

    public bool AddShortcut(int id, Keys key, uint modifiers)
    {
        const uint noRepeat = 0x4000;
        if (RegisterHotKey(Handle, id, modifiers | noRepeat, (uint)key)) return true;
        int error = Marshal.GetLastWin32Error();
        DebugLog.Write("Shortcuts", "Could not register " + (modifiers == 6 ? "Ctrl+Shift+" : modifiers == 3 ? "Ctrl+Alt+" : modifiers == 2 ? "Ctrl+" : "") + key +
            ". Windows error " + error + (error == 1409 ? " (shortcut already registered)." : "."));
        return false;
    }

    public void RemoveShortcut(int id)
    {
        UnregisterHotKey(Handle, id);
    }

    protected override void WndProc(ref Message message)
    {
        const int hotkeyMessage = 0x0312, inputMessage = 0x00ff;
        if (message.Msg == hotkeyMessage && ShortcutPressed != null)
            ShortcutPressed(message.WParam.ToInt32(), (Keys)((message.LParam.ToInt64() >> 16) & 0xffff), GetMessageTime());
        else if (message.Msg == inputMessage && ScanKeyPressed != null)
            ScanInput.Receive(message.LParam, GetMessageTime(), ScanKeyPressed, RitualCopyPressed);
        base.WndProc(ref message);
    }

    [DllImport("user32.dll")]
    private static extern int GetMessageTime();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}

internal sealed class VendorButton : Form
{
    private readonly Button open;
    public event Action OpenRequested;

    public VendorButton()
    {
        Text = "Vendor filters";
        ClientSize = new Size(139, 33);
        FormBorderStyle = FormBorderStyle.None;
        TopMost = true;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        open = new Button
        {
            Text = "Vendor filters \u25be",
            Dock = DockStyle.Fill,
            TabStop = false,
            BackColor = Color.FromArgb(32, 47, 65),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10F),
            FlatStyle = FlatStyle.Flat
        };
        open.FlatAppearance.BorderColor = Color.FromArgb(119, 180, 219);
        open.FlatAppearance.MouseOverBackColor = Color.FromArgb(42, 69, 92);
        open.Click += delegate { if (OpenRequested != null) OpenRequested(); };
        Controls.Add(open);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000 | 0x80;
            return parameters;
        }
    }

}

internal sealed class ClipboardNotice : Form
{
    private readonly Label label;

    public ClipboardNotice()
    {
        ClientSize = new Size(189, 34);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        ShowInTaskbar = false;
        BackColor = Color.FromArgb(32, 47, 65);
        Opacity = 0.98;
        label = new Label
        {
            Text = "Copied to clipboard",
            Dock = DockStyle.Fill,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10F),
            TextAlign = ContentAlignment.MiddleCenter,
            UseMnemonic = false
        };
        Controls.Add(label);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            // No activation, no taskbar button, and mouse clicks pass through the layered notice.
            parameters.ExStyle |= 0x08000000 | 0x80 | 0x20;
            return parameters;
        }
    }

    public bool ShowNear(Point anchor, Rectangle area, string message = "Copied to clipboard")
    {
        label.Text = message;
        int width = Math.Min(420, Math.Max(189, TextRenderer.MeasureText(message, label.Font).Width + 24));
        Size measured = TextRenderer.MeasureText(message, label.Font, new Size(width - 16, Int32.MaxValue), TextFormatFlags.WordBreak);
        ClientSize = new Size(width, Math.Max(34, measured.Height + 14));
        if (area.Width < Width || area.Height < Height)
            return false;

        int x = Math.Max(area.Left, Math.Min(anchor.X, area.Right - Width));
        int y = Math.Max(area.Top, Math.Min(anchor.Y - Height - 6, area.Bottom - Height));
        Location = new Point(x, y);
        Show();
        return true;
    }
}

internal sealed class VendorPickerMenu : ContextMenuStrip
{
    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            return parameters;
        }
    }

    protected override void WndProc(ref Message message)
    {
        const int mouseActivate = 0x0021;
        if (message.Msg == mouseActivate)
        {
            message.Result = new IntPtr(3); // MA_NOACTIVATE
            return;
        }
        base.WndProc(ref message);
    }
}

internal static class GameWindows
{
    private static IntPtr verifiedWindow;
    private static uint verifiedProcess;

    public static IntPtr Foreground { get { return GetForegroundWindow(); } }
    internal static bool GameFocused { get { return IsGame(Foreground); } }

    internal static CopySource ClipboardSource(IntPtr game)
    {
        IntPtr owner = GetClipboardOwner();
        if (owner == IntPtr.Zero) return CopySource.Unknown;
        uint writer, player;
        GetWindowThreadProcessId(owner, out writer);
        GetWindowThreadProcessId(game, out player);
        return writer != 0 && writer == player ? CopySource.Game : CopySource.Other;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetClipboardOwner();

    internal static void LogDisplay(IntPtr window, Rectangle client)
    {
        var monitor = Screen.FromHandle(window).Bounds;
        uint dpi = 0;
        try { dpi = GetDpiForWindow(window); }
        catch (EntryPointNotFoundException) { }
        DebugLog.Write("Display", "Game " + client.Width + "x" + client.Height +
            ", monitor " + monitor.Width + "x" + monitor.Height +
            (dpi == 0 ? "" : ", window DPI " + dpi) +
            (monitor.Contains(client) ? "." : ". Part of the game is outside this monitor."));
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);

    public static string FindClientLog()
    {
        foreach (Process process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (!IsGameProcessName(process.ProcessName) || !IsGame(process.MainWindowHandle))
                        continue;
                    string path = Path.Combine(Path.GetDirectoryName(process.MainModule.FileName), "logs", "Client.txt");
                    if (File.Exists(path))
                        return path;
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
        }
        string[] installPaths =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam", "steamapps", "common", "Path of Exile 2"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Grinding Gear Games", "Path of Exile 2"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Grinding Gear Games", "Path of Exile 2"),
        };
        foreach (string directory in installPaths)
        {
            string path = Path.Combine(directory, "logs", "Client.txt");
            if (File.Exists(path))
                return path;
        }
        return null;
    }

    public static bool TryGetGameArea(IntPtr window, out Rectangle bounds)
    {
        string reason;
        return TryGetGameArea(window, out bounds, out reason);
    }

    internal static bool TryGetGameArea(IntPtr window, out Rectangle bounds, out string reason)
    {
        bounds = Rectangle.Empty;
        if (window == IntPtr.Zero) { reason = "No foreground window."; return false; }
        if (!IsGame(window, out reason)) return false;
        if (TryGetClientBounds(window, out bounds)) return true;
        reason = "PoE2 was recognized but its game area is not visible.";
        return false;
    }

    public static bool TryGetClientBounds(IntPtr window, out Rectangle bounds)
    {
        bounds = Rectangle.Empty;
        if (IsIconic(window))
            return false;
        NativeRect client;
        var origin = new NativePoint();
        if (!GetClientRect(window, out client) || !ClientToScreen(window, ref origin) ||
            client.Right <= 0 || client.Bottom <= 0)
            return false;
        bounds = new Rectangle(origin.X, origin.Y, client.Right, client.Bottom);
        return true;
    }

    private static bool IsGame(IntPtr window)
    {
        string reason;
        return IsGame(window, out reason);
    }

    private static bool IsGame(IntPtr window, out string reason)
    {
        reason = "Could not identify the foreground process.";
        uint pid;
        GetWindowThreadProcessId(window, out pid);
        if (pid == 0)
            return false;
        if (window == verifiedWindow && pid == verifiedProcess)
        {
            reason = null;
            return true;
        }

        var title = new StringBuilder(128);
        GetWindowText(window, title, title.Capacity);
        if (!title.ToString().StartsWith("Path of Exile 2", StringComparison.OrdinalIgnoreCase))
        {
            reason = "Waiting for a foreground PoE2 window.";
            return false;
        }

        reason = "PoE2 title found but the game process could not be verified.";
        try
        {
            using (Process process = Process.GetProcessById((int)pid))
            {
                if (!IsGameProcessName(process.ProcessName))
                    return false;
            }
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (Win32Exception) { return false; }
        verifiedWindow = window;
        verifiedProcess = pid;
        reason = null;
        return true;
    }

    private static bool IsGameProcessName(string name)
    {
        return name.StartsWith("PathOfExile", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("PoE2", StringComparison.OrdinalIgnoreCase);
    }

    public static void EnablePhysicalCoordinates()
    {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
        catch (EntryPointNotFoundException) { SetProcessDPIAware(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int count);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr window, out NativeRect bounds);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr window, ref NativePoint origin);

    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr context);

    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();
}
