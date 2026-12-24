using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class OverlayApp
{
    private readonly GameKeyInput scanInput = new GameKeyInput();
    private readonly GameKeyInput vendorInput = new GameKeyInput();
    private readonly GameKeyInput verifyInput = new GameKeyInput();
    private readonly GameKeyInput sellerInput = new GameKeyInput();
    private Keys vendorFunction;
    private IntPtr lastForeground, sellerTarget;
    private int shortcutGeneration, sellerGeneration, sellerArmedAt;
    private bool sellerRegistered, sellerQueued, sellerCaptured, sellerReceived, elevatedGame, warnedAboutElevation;
    private DateTime retrySellerAt;
    private string sellerPause;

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
            SetSellerTarget(IntPtr.Zero);
            SetSellerHotkeys(false);
            SetGameHotkeys(false);
            if (vendorWindow != IntPtr.Zero && (copyWatch.Active || rewardScanPending ||
                ritualGrid != null || stashGrid != null || runeshapeVisibility != null))
                DismissVendor();
            game = target;
            elevatedGame = false;
            if (inGame)
            {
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
        bool enabled = rotating && desk.Seller.UseSpaceInGame;
        string pause = !enabled ? null : filters.Visible ? "Vendor presets are open." :
            !inGame ? reason : elevatedGame ? "Restart PoE2 without administrator privileges to enable chat input." : null;
        if (pause != sellerPause && pause != null)
        {
            DebugLog.Write("Seller", "Chat input paused. " + pause);
            if (inGame && elevatedGame) desk.Seller.ShowStatus(pause);
        }
        sellerPause = pause;
        SetSellerHotkeys(inGame && rotating && !filters.Visible);
        SetSellerTarget(enabled && pause == null ? target : IntPtr.Zero);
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
        return window != IntPtr.Zero && window == sellerTarget && generation == sellerGeneration &&
            !desk.IsDisposed && desk.Seller.IsActive && desk.Seller.UseSpaceInGame && !filters.Visible &&
            window == GameWindows.Foreground && GameWindows.TryGetGameArea(window, out client);
    }

    private void SetSellerTarget(IntPtr target)
    {
        if (sellerTarget == target && (target == IntPtr.Zero || sellerRegistered || sellerCaptured ||
            DateTime.UtcNow < retrySellerAt)) return;

        if (sellerTarget != IntPtr.Zero)
        {
            if (!sellerReceived && (sellerCaptured || sellerRegistered) &&
                unchecked(Environment.TickCount - sellerArmedAt) >= 2500)
                DebugLog.Write("Seller", "No Chat Seller press reached the overlay during this period of game focus.");
            sellerInput.Stop();
            if (sellerRegistered) desk.RemoveShortcut(SellerStepHotkey);
            if (!desk.IsDisposed) desk.Seller.ClearPreparedLine();
        }
        sellerTarget = target;
        sellerRegistered = sellerCaptured = sellerQueued = sellerReceived = false;
        int generation = ++sellerGeneration;
        if (target == IntPtr.Zero) return;

        string binding = settings.SellerKey;
        Keys key = OverlayShortcuts.Key(binding);
        bool modified = OverlayShortcuts.Modified(binding);
        sellerArmedAt = Environment.TickCount;
        // Use one path per press. A second delivery of the paste shortcut
        // must never become permission to submit the draft.
        if (!modified)
        {
            sellerCaptured = sellerInput.Start(target, key, time =>
            {
                if (sellerQueued || desk.Seller.IsSubmitting) return;
                sellerQueued = true;
                desk.BeginInvoke((Action)delegate
                {
                    if (generation != sellerGeneration) return;
                    sellerQueued = false;
                    if (SellerWindowStillFocused(target, generation))
                        OnShortcut(SellerStepHotkey, key, time, false, true);
                });
            });
        }
        if (!sellerCaptured)
            sellerRegistered = desk.AddShortcut(SellerStepHotkey, key, modified ? 3u : 0u);
        if (!sellerCaptured && !sellerRegistered)
        {
            retrySellerAt = DateTime.UtcNow.AddSeconds(5);
            string warning = binding + " unavailable. Retrying in 5 seconds. Choose a free key in Hotkeys.";
            DebugLog.Write("Seller", warning);
            desk.Seller.ShowStatus(warning);
            return;
        }
        DebugLog.Write("Seller", binding + (sellerCaptured ? " armed for direct capture." : " registered with Windows.") +
            " PoE2 has focus. One press pastes, a separate press sends.");
    }
}
