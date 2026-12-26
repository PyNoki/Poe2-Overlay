using System;
using System.ComponentModel;
using System.Drawing;
using System.Net.Sockets;
using System.Windows.Forms;

// Requests always describe the desired state. Only the linked tab can confirm a change.
internal sealed class TradeCommands
{
    private string session, pending;
    private int sentAt;
    internal bool Waiting { get { return pending != null; } }

    internal static bool SellerOwns(bool rotating, string pause, string binding)
    {
        return rotating && binding != "Off" && binding == pause;
    }

    internal static string Request(bool armControl, bool armed, bool live, string mode)
    {
        if (armControl) return armed ? "disarm" : "arm";
        if (live) return "stop";
        return mode == "limited" || mode == "error" ? null : "start";
    }

    internal void Sent(string id, string command, int now)
    {
        session = id;
        pending = command;
        sentAt = now;
    }

    // Never replay a timed-out click or carry it over to a replacement tab.
    internal bool Refresh(string id, bool armed, bool live, int now)
    {
        if (!Waiting) return true;
        bool done = id != session || (pending == "arm" && armed) || (pending == "disarm" && !armed) ||
            (pending == "start" && live) || (pending == "stop" && !live);
        if (done || unchecked(now - sentAt) >= 2500) pending = null;
        return done || Waiting;
    }
}

internal sealed partial class OverlayApp
{
    private const int TradeArmHotkey = 14;
    private readonly GameKeyInput tradeInput = new GameKeyInput();
    private readonly TradeCommands tradeCommands = new TradeCommands();
    private TradeHud tradeHud;
    private OverlayWheel overlayWheel;
    private TradeLink tradeLink;
    private TradeLink.State tradeDisplayed;
    private IntPtr tradeTarget;
    private int tradeGeneration, tradeArmedAt;
    private bool tradeRegistered;
    private string tradeBinding;
    private DateTime retryTradeKey;
    private string tradeStatus;

    private void InitializeOverlayWheel()
    {
        overlayWheel = new OverlayWheel(desk.Icon);
        overlayWheel.OpenLootFilter += delegate
        {
            if (!desk.IsDisposed && !filters.Visible && game != IntPtr.Zero && GameWindows.Foreground == game)
                OpenLootEditor();
        };
        overlayWheel.PickLoot += delegate { PickLoot(false); };
        overlayWheel.ToggleTradeBar += ToggleTradeBar;
    }

    private void DisposeOverlayWheel()
    {
        if (overlayWheel != null) overlayWheel.Dispose();
        overlayWheel = null;
    }

    private void SetTradeStatus(string status)
    {
        if (tradeStatus == status) return;
        tradeStatus = status;
        desk.Hotkeys.SetTradeStatus(status);
        DebugLog.Write("Trade", status);
    }

    private void ConfigureTradeLink()
    {
        // The Hotkeys checkbox pauses the entire link. The eye and wheel
        // only change which controls are painted while the link is active.
        if (!settings.TradePanelActive)
        {
            if (tradeLink != null) CloseTradeLink();
            SetTradeStatus(settings.TradeLinkEnabled
                ? "Paused. Browser link closed and trade shortcut released."
                : "Off. No local connection is open.");
            return;
        }
        ReleaseTradeKey();
        tradeBinding = OverlayShortcuts.TradeKey(settings.TradeArmKey);
        if (tradeLink != null) return;
        tradeLink = new TradeLink();
        try { tradeLink.Start(); }
        catch (SocketException ex)
        {
            CloseTradeLink();
            DebugLog.Error("Trade", "Loopback unavailable.", ex);
            SetTradeStatus("Could not open the local port. Turn the link off and on to retry.");
            return;
        }
        tradeHud = new TradeHud();
        tradeHud.ToggleArm += delegate { SendTradeCommand(true); };
        tradeHud.ToggleLive += delegate { SendTradeCommand(false); };
        tradeHud.HideRequested += ToggleTradeBar;
        SetTradeStatus("Waiting for a trade tab. Choose Link this tab in the browser.");
    }

    private void ToggleTradeBar()
    {
        Rectangle client;
        if (tradeLink == null || tradeDisplayed == null || filters.Visible || GameWindows.Foreground != game ||
            !GameWindows.TryGetGameArea(game, out client)) return;
        var state = tradeLink.Current;
        if (state != null && state.Id == tradeDisplayed.Id)
        {
            settings.TradeBarCollapsed = !settings.TradeBarCollapsed;
            if (!SaveSettings()) settings.TradeBarCollapsed = !settings.TradeBarCollapsed;
        }
        RefreshOverlayControls(client);
    }

    private void CloseTradeLink()
    {
        ReleaseTradeKey();
        if (tradeLink != null) tradeLink.Dispose();
        tradeLink = null;
        if (tradeHud != null) tradeHud.Dispose();
        tradeHud = null;
        tradeDisplayed = null;
        tradeCommands.Refresh(null, false, false, Environment.TickCount);
    }

    private bool TradeSellerConflict()
    {
        return TradeCommands.SellerOwns(desk.Seller.IsActive, settings.SellerPauseKey, tradeBinding);
    }

    private void ReleaseTradeKey()
    {
        tradeGeneration++;
        tradeInput.Stop();
        if (tradeRegistered) desk.RemoveShortcut(TradeArmHotkey);
        tradeRegistered = false;
        tradeTarget = IntPtr.Zero;
        retryTradeKey = DateTime.MinValue;
    }

    private Keys TradeKeyCode()
    {
        return tradeBinding.EndsWith("+Space", StringComparison.Ordinal) ? Keys.Space :
            OverlayShortcuts.FunctionKey(tradeBinding.Substring(tradeBinding.LastIndexOf('+') + 1));
    }

    private void BindTradeKey()
    {
        if (tradeTarget == game && (tradeRegistered || tradeInput.Listening || DateTime.UtcNow < retryTradeKey)) return;
        ReleaseTradeKey();
        int generation = tradeGeneration;
        tradeTarget = game;
        tradeArmedAt = Environment.TickCount;
        Keys key = TradeKeyCode();
        bool controlSpace = tradeBinding == "Ctrl+Space";
        if (controlSpace)
        {
            tradeInput.Start(game, key, time => desk.BeginInvoke((Action)delegate
            {
                if (generation == tradeGeneration && tradeInput.Listening && !TradeSellerConflict())
                    SendTradeCommand(true);
            }), control: true);
        }
        if (!tradeInput.Listening)
            tradeRegistered = desk.AddShortcut(TradeArmHotkey, key, controlSpace ? 2u : 6u);
        if (tradeInput.Listening || tradeRegistered)
            DebugLog.Write("Trade", tradeBinding + " ready while PoE2 has focus.");
        else
            retryTradeKey = DateTime.UtcNow.AddSeconds(5);
    }

    private void TradeShortcut(Keys key, int time)
    {
        if (tradeRegistered && game == tradeTarget && key == TradeKeyCode() &&
            unchecked(time - tradeArmedAt) >= 0 && !TradeSellerConflict())
            SendTradeCommand(true);
    }

    private void SendTradeCommand(bool armControl)
    {
        Rectangle client;
        if (tradeLink == null || tradeDisplayed == null || tradeCommands.Waiting ||
            !(tradeHud.Visible || (armControl && settings.TradeBarCollapsed && overlayWheel.Visible)) ||
            desk.IsDisposed || game == IntPtr.Zero || GameWindows.Foreground != game || filters.Visible ||
            !GameWindows.TryGetGameArea(game, out client)) return;
        var state = tradeLink.Current;
        // Ignore a change that hasn't reached the last HUD refresh yet.
        if (state == null || state.Id != tradeDisplayed.Id ||
            (armControl ? state.Armed != tradeDisplayed.Armed : state.Live != tradeDisplayed.Live)) return;
        string command = TradeCommands.Request(armControl, state.Armed, state.Live, state.Mode);
        if (command == null || !tradeLink.TrySend(state, command)) return;
        tradeCommands.Sent(state.Id, command, Environment.TickCount);
        DebugLog.Write("Trade", "Sent " + command + " to the linked tab.");
        RefreshOverlayControls(client);
    }

    private void HideTradeControls()
    {
        if (tradeTarget != IntPtr.Zero) ReleaseTradeKey();
        if (tradeHud.Visible) tradeHud.Hide();
        tradeDisplayed = null;
    }

    private void RefreshOverlayControls(Rectangle client)
    {
        if (overlayWheel == null) return;
        var state = tradeLink == null ? null : tradeLink.Current;
        bool inGame = !pickingLoot && game != IntPtr.Zero && TradeHud.Fits(client) && !filters.Visible && GameWindows.Foreground == game;
        // Loot filters stay available even with the browser link off or waiting for a tab.
        try
        {
            if (inGame)
                overlayWheel.Present(game, client, state == null ? null : state.Id, settings.TradeBarCollapsed);
            else if (overlayWheel.Visible) overlayWheel.Hide();
        }
        catch (Win32Exception) { overlayWheel.Hide(); }
        if (tradeLink == null) return;
        if (!tradeCommands.Refresh(state == null ? null : state.Id, state != null && state.Armed,
            state != null && state.Live, Environment.TickCount))
            DebugLog.Write("Trade", "No change confirmed by the tab. Check the trade page.");
        if (state == null || !inGame || !overlayWheel.Visible)
        {
            HideTradeControls();
            SetTradeStatus(state == null ? "Waiting for a trade tab. Choose Link this tab in the browser." :
                !inGame ? "Tab linked. Focus PoE2 to show the controls." :
                "Game panel unavailable. Check your display settings.");
            return;
        }
        if (tradeDisplayed != null && tradeDisplayed.Id != state.Id)
        {
            HideTradeControls(); // Cancel any press that began on the previous tab.
        }
        bool blocked = TradeSellerConflict();
        if (!blocked && !elevatedGame && tradeBinding != "Off") BindTradeKey();
        else if (tradeTarget != IntPtr.Zero) ReleaseTradeKey();
        bool keyReady = tradeRegistered || tradeInput.Listening;
        SetTradeStatus(blocked ? "Chat Seller has priority. Use the panel or change the trade shortcut." :
            !keyReady && tradeBinding != "Off" ? "Shortcut unavailable. Use the panel or choose a different key." :
            settings.TradeBarCollapsed ? "Tab linked. Show Trade from the wheel above your flasks." :
            "Tab linked. In-game controls active.");
        tradeDisplayed = state;
        string mode = tradeCommands.Waiting ? "pending" : state.Mode;
        string keyLabel = blocked ? "Chat Seller key" : keyReady ? tradeBinding : "";
        try
        {
            if (!settings.TradeBarCollapsed)
                tradeHud.Present(game, client, state.Armed, state.Live, mode, state.LeftMs, keyLabel);
            else if (tradeHud.Visible) tradeHud.Hide();
        }
        catch (Win32Exception)
        {
            HideTradeControls();
            SetTradeStatus("Game panel unavailable. Check your display settings.");
        }
    }
}
