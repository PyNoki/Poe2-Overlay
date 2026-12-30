using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class OverlayApp
{
    private readonly GameKeyInput scanInput = new GameKeyInput();
    private readonly GameKeyInput vendorInput = new GameKeyInput();
    private readonly GameKeyInput verifyInput = new GameKeyInput();
    private readonly SellerShortcut stepShortcut = new SellerShortcut(SellerStepHotkey);
    private readonly SellerShortcut pauseShortcut = new SellerShortcut(SellerPauseHotkey);
    private Keys vendorFunction;
    private IntPtr lastForeground;
    private int shortcutGeneration;
    private bool elevatedGame, warnedAboutElevation, sellerReceived;
    private string sellerBlockReason;

    // The pause key stays armed when the step key is released to PoE2.
    // Each key has its own lifetime so a queued step cannot survive a pause.
    private sealed class SellerShortcut
    {
        internal readonly int Command;
        internal readonly GameKeyInput Input = new GameKeyInput();
        internal IntPtr Target;
        internal int Generation, ArmedAt;
        internal bool Registered, Queued;
        internal DateTime RetryAt;

        internal SellerShortcut(int command) { Command = command; }
        internal bool Armed { get { return Registered || Input.Listening; } }
    }

    private void UpdateShortcutFocus()
    {
        Rectangle client;
        UpdateShortcutFocus(GameWindows.Foreground, out client);
    }

    // All features share one foreground decision. A different verified game
    // window is still a different destination for a prepared chat draft.
    private bool UpdateShortcutFocus(IntPtr active, out Rectangle client)
    {
        lastForeground = active;
        string reason;
        bool inGame = GameWindows.TryGetGameArea(active, out client, out reason);
        IntPtr target = inGame ? active : IntPtr.Zero;
        if (game != target)
        {
            if (tradeTarget != IntPtr.Zero) ReleaseTradeKey();
            SetSellerTarget(IntPtr.Zero);
            SetGameHotkeys(false);
            if (vendorWindow != IntPtr.Zero && (copyWatch.Active || rewardScanPending ||
                ritualGrid != null || stashGrid != null || runeshapeVisibility != null))
                DismissVendor();
            game = target;
            elevatedGame = false;
            if (inGame)
            {
                // The overlay can start before a nonstandard game install is discoverable.
                if (settings.ChatSeller != null && settings.ChatSeller.WhisperAlertsEnabled && !whisperWatcher.HasLog)
                    ConfigureWhisperSound();
                bool? higher = GameInputAccess.IsGameElevatedAboveOverlay(target);
                elevatedGame = higher == true;
                DebugLog.Write("Focus", "Verified PoE2 window and process. " +
                    (!higher.HasValue ? "Could not compare app permissions." : elevatedGame ?
                    "Only PoE2 is running as administrator. Windows may block shortcuts and chat input. Restart PoE2 normally." :
                    "No higher game elevation detected."));
                if (elevatedGame && !warnedAboutElevation)
                {
                    warnedAboutElevation = true;
                    Notify("PoE2 is running as administrator. Restart the game normally so the overlay can send chat input.");
                }
            }
        }
        SetGameHotkeys(inGame);
        bool rotating = desk.Seller.IsActive;
        string reasonBlocked = !rotating ? null : filters.Visible ? "Vendor presets are open." :
            !inGame ? reason : elevatedGame ? "Restart PoE2 without administrator privileges to enable chat input." : null;
        if (reasonBlocked != sellerBlockReason && reasonBlocked != null)
        {
            DebugLog.Write("Seller", "Chat input paused. " + reasonBlocked);
            if (inGame && elevatedGame) desk.Seller.ShowStatus(reasonBlocked);
        }
        sellerBlockReason = reasonBlocked;
        // Release a shared chord before the seller tries to claim it.
        if (tradeTarget != IntPtr.Zero && (TradeSellerConflict() || !inGame || filters.Visible))
            ReleaseTradeKey();
        SetSellerTarget(rotating && reasonBlocked == null ? target : IntPtr.Zero);
        RefreshOverlayControls(inGame ? client : Rectangle.Empty);
        return inGame;
    }

    // Enqueue UI work only. Never capture the screen, use the clipboard or
    // send chat input from the keyboard callback itself.
    private void CapturePlainKey(GameKeyInput input, int command, Keys key)
    {
        int generation = shortcutGeneration, grid = vendorRevision;
        IntPtr target = game;
        bool armed = input.Start(target, key, time =>
        {
            desk.BeginInvoke((Action)delegate
            {
                if (generation != shortcutGeneration || desk.IsDisposed || game != target ||
                    GameWindows.Foreground != target || !keysRequested) return;
                if (command == VerifySlotHotkey && grid != vendorRevision) return;
                OnShortcut(command, key, time, false, true);
            });
        });
        DebugLog.Write("Shortcuts", key + (armed ? " direct capture active for PoE2." :
            " direct capture unavailable."));
    }

    private bool SellerWindowStillFocused(IntPtr window, int generation)
    {
        Rectangle client;
        return window != IntPtr.Zero && window == stepShortcut.Target && generation == stepShortcut.Generation &&
            !desk.IsDisposed && desk.Seller.IsActive && !desk.Seller.IsPaused && !pauseShortcut.Queued &&
            desk.Seller.UseSpaceInGame && !filters.Visible &&
            window == GameWindows.Foreground && GameWindows.TryGetGameArea(window, out client);
    }

    private void SetSellerTarget(IntPtr target)
    {
        bool running = target != IntPtr.Zero && !desk.Seller.IsPaused;
        SetSellerHotkeys(running);
        SetSellerBinding(pauseShortcut, target, settings.SellerPauseKey);
        SetSellerBinding(stepShortcut, running && desk.Seller.UseSpaceInGame ? target : IntPtr.Zero, settings.SellerKey);
    }

    private void SetSellerBinding(SellerShortcut shortcut, IntPtr target, string binding)
    {
        if (shortcut.Target == target && (target == IntPtr.Zero || shortcut.Armed ||
            DateTime.UtcNow < shortcut.RetryAt)) return;

        bool step = shortcut == stepShortcut;
        if (shortcut.Target != IntPtr.Zero)
        {
            if (step && !sellerReceived && shortcut.Armed && !desk.Seller.IsPaused &&
                unchecked(Environment.TickCount - shortcut.ArmedAt) >= 2500)
                DebugLog.Write("Seller", "No Chat Seller press reached the overlay during this period of game focus.");
            shortcut.Input.Stop();
            if (shortcut.Registered) desk.RemoveShortcut(shortcut.Command);
            if (step && !desk.IsDisposed) desk.Seller.ClearPreparedLine();
        }
        shortcut.Target = target;
        shortcut.Registered = shortcut.Queued = false;
        if (step) sellerReceived = false;
        int generation = ++shortcut.Generation;
        if (target == IntPtr.Zero) return;

        Keys key = OverlayShortcuts.Key(binding);
        uint modifiers = OverlayShortcuts.Modifiers(binding);
        shortcut.ArmedAt = Environment.TickCount;
        // Use one path per press. A second delivery of the paste shortcut
        // must never become permission to submit the draft.
        if (modifiers == 0 || modifiers == 2)
        {
            shortcut.Input.Start(target, key, time =>
            {
                if (shortcut.Queued || (step && (desk.Seller.IsSubmitting || pauseShortcut.Queued))) return;
                shortcut.Queued = true;
                desk.BeginInvoke((Action)delegate
                {
                    if (generation != shortcut.Generation) return;
                    shortcut.Queued = false;
                    if (!desk.IsDisposed && game == target && !filters.Visible)
                        OnShortcut(shortcut.Command, key, time, false, true);
                });
            }, control: modifiers == 2);
        }
        if (!shortcut.Input.Listening)
            shortcut.Registered = desk.AddShortcut(shortcut.Command, key, modifiers);
        if (!shortcut.Armed)
        {
            shortcut.RetryAt = DateTime.UtcNow.AddSeconds(5);
            string warning = binding + " unavailable. Retrying in 5 seconds. Choose a free key in Hotkeys.";
            DebugLog.Write("Seller", warning);
            desk.Seller.ShowStatus(warning);
            return;
        }
        DebugLog.Write("Seller", binding + (shortcut.Input.Listening ? " armed for direct capture." : " registered with Windows.") +
            (step ? " PoE2 has focus. One press pastes, a separate press sends." : " Press to pause or resume Chat Seller."));
    }
}
