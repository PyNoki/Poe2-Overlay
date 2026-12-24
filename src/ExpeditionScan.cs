using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class OverlayApp
{
    private const int ExpeditionHotkey = 9;
    private const int AlternateExpeditionHotkey = 10;
    private const int VerifySlotHotkey = 11;
    private Keys scanFunction, verifyFunction;
    private IntPtr scanTarget;
    private bool verifyRegistered;
    private readonly RuneshapeMarket runeshapeMarket = new RuneshapeMarket();
    private string runeshapeProgress;
    private readonly ExpeditionOverlay expeditionOverlay = new ExpeditionOverlay();
    private bool expeditionRegistered;
    private bool alternateExpeditionRegistered;
    private bool rewardScanPending;
    private bool warnedAboutExpeditionKey;
    private CancellationTokenSource expeditionRequest;
    private ExpeditionResult[] expeditionRows;
    private Rectangle expeditionArea;
    private RitualGrid ritualGrid;
    private RitualVisibility ritualVisibility;
    private int ritualMisses;
    private StashGrid stashGrid;
    private GroundLoot groundLoot;
    private int groundMisses;
    private StashVisibility stashVisibility;
    private RuneshapeVisibility runeshapeVisibility;
    private int pageMisses;
    private int stashMisses;
    private bool checkStash;
    private RitualReroll ritualReroll;
    private bool refreshingReroll;
    private string rewardLeague;
    private int verificationRevision;
    private readonly SlotCopyWatch copyWatch = new SlotCopyWatch();

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    private void SetExpeditionShortcut(bool enabled)
    {
        SetScanTarget(IntPtr.Zero);
        if (expeditionRegistered) desk.RemoveShortcut(ExpeditionHotkey);
        if (alternateExpeditionRegistered) desk.RemoveShortcut(AlternateExpeditionHotkey);
        expeditionRegistered = alternateExpeditionRegistered = false;
        scanFunction = OverlayShortcuts.FunctionKey(settings.ScanKey);
        verifyFunction = OverlayShortcuts.FunctionKey(settings.VerifyKey);
        if (!enabled)
            return;

        // Other overlays can consume a function key even after Windows registers it.
        string primary = settings.ScanKey;
        string alternate = "Ctrl+Alt+" + primary;
        expeditionRegistered = settings.ExpeditionF6 && desk.AddShortcut(ExpeditionHotkey, scanFunction, 0);
        alternateExpeditionRegistered = desk.AddShortcut(AlternateExpeditionHotkey, scanFunction);
        if (settings.ExpeditionF6) CapturePlainKey(scanInput, ExpeditionHotkey, scanFunction);
        bool plain = expeditionRegistered || scanInput.Listening;
        DebugLog.Write("Shortcuts", "Stash and rewards. " + primary +
            (!settings.ExpeditionF6 ? " disabled in Hotkeys" : expeditionRegistered ? " registered" :
                scanInput.Listening ? " using direct capture" : " unavailable") +
            ", " + alternate + (alternateExpeditionRegistered ? " registered." : " unavailable."));
        SetScanTarget(game);
        desk.Expedition.SetShortcut(plain ?
            (alternateExpeditionRegistered ? primary + " or " + alternate : primary) :
            alternateExpeditionRegistered ? alternate : "Unavailable");
        if (!warnedAboutExpeditionKey && !plain && (settings.ExpeditionF6 || !alternateExpeditionRegistered))
        {
            warnedAboutExpeditionKey = true;
            Notify(alternateExpeditionRegistered
                ? primary + " is in use. Press " + alternate + " for vendors, loot, rewards and stash value."
                : "No scan shortcut available. Choose another key in Hotkeys.");
        }
    }

    private void SetScanTarget(IntPtr target)
    {
        if (scanTarget == target) return;
        scanTarget = target;
        scanDiagnostics.Reset(target == IntPtr.Zero ? Keys.None : scanFunction);
        if (target == IntPtr.Zero || !settings.ExpeditionF6 || !expeditionRegistered)
        {
            desk.ScanInput.Stop();
            return;
        }
        bool listening = desk.ScanInput.Start(desk.Handle, target, scanFunction);
        DebugLog.Write("Shortcuts", scanFunction + (listening
            ? " keyboard and key-state backups active while PoE2 has focus."
            : " key-state backup active while PoE2 has focus."));
    }

    // The extra key is reserved only while the game has a verifiable grid open.
    private void SetVerifyShortcut(bool enabled)
    {
        if (!enabled)
        {
            verifyInput.Stop();
            if (verifyRegistered) desk.RemoveShortcut(VerifySlotHotkey);
            verifyRegistered = false;
        }
        if (enabled && !verifyRegistered && !verifyInput.Listening && verifyFunction != Keys.None)
        {
            verifyRegistered = desk.AddShortcut(VerifySlotHotkey, verifyFunction, 0);
            CapturePlainKey(verifyInput, VerifySlotHotkey, verifyFunction);
            DebugLog.Write("Verify", settings.VerifyKey +
                (verifyInput.Listening ? " active for the visible grid." :
                verifyRegistered ? " registered for the visible grid." : " unavailable. Use Ctrl+C."));
        }
        expeditionOverlay.VerifyKey = verifyRegistered || verifyInput.Listening ? settings.VerifyKey : OverlayShortcuts.DefaultVerify;
        if (enabled) desk.Expedition.VerifyKey = expeditionOverlay.VerifyKey;
    }

    private void SyncExpeditionLeague(string league)
    {
        if (expeditionRows != null && !String.Equals(league, rewardLeague, StringComparison.OrdinalIgnoreCase))
            DismissVendor();
        desk.Expedition.SetLeague(league);
    }

    private void RefreshExpeditionAge()
    {
        if (ritualVisibility != null)
        {
            ritualMisses = RitualStillVisible() ? 0 : ritualMisses + 1;
            if (ritualMisses >= 2)
            {
                DismissChangedRitual();
                return;
            }
        }
        if (runeshapeVisibility != null)
        {
            pageMisses = RuneshapesStillVisible() ? 0 : pageMisses + 1;
            if (pageMisses >= 2)
            {
                DebugLog.Write("Rewards", "Runeshapes scrolled, closed or obscured. Clearing prices.");
                DismissVendor();
                return;
            }
        }
        // The input hooks can miss a tab change. Check the same slots twice
        // before hiding the overlay so a transient animation can pass.
        if (stashVisibility != null)
        {
            checkStash = !checkStash;
            if (checkStash)
            {
                stashMisses = StashStillVisible() ? 0 : stashMisses + 1;
                if (stashMisses >= 2) DismissChangedStash();
            }
        }
        if (groundLoot != null && expeditionOverlay.Visible)
        {
            groundMisses = GroundStillVisible() ? 0 : groundMisses + 1;
            if (groundMisses >= 2) DismissVendor();
        }
        if (desk.Expedition.RefreshAge() && expeditionRows != null && expeditionOverlay.Visible)
            expeditionOverlay.Present(expeditionArea, expeditionRows, ritualGrid, settings.RitualHighlightEx, stashGrid, groundLoot, runeshapeProgress);
    }

    private void DismissChangedStash()
    {
        DebugLog.Write("Rewards", "Stash changed, closed or obscured. Clearing prices.");
        DismissVendor();
    }

    private bool StashStillVisible()
    {
        return stashVisibility == null || MatchesPanel(stashVisibility.Bounds, stashVisibility.Matches);
    }

    private void DismissChangedRitual()
    {
        DebugLog.Write("Rewards", "Ritual rewards changed, closed or obscured. Clearing prices.");
        DismissVendor();
    }

    private bool RitualStillVisible()
    {
        return ritualVisibility == null || MatchesPanel(ritualVisibility.Bounds, ritualVisibility.Matches);
    }

    // Check the live grid before accepting a copy or publishing delayed prices.
    // A tooltip may obscure the header, so reuse the original grid coordinates.
    private bool EnsureGridVisible()
    {
        Rectangle unused;
        return EnsureGridVisible(null, out unused);
    }

    private bool EnsureGridVisible(Point? pointer, out Rectangle hover)
    {
        hover = Rectangle.Empty;
        if (!StashStillVisible())
        {
            DismissChangedStash();
            return false;
        }
        if (ritualVisibility == null) return true;
        Rectangle highlight = Rectangle.Empty;
        var watch = ritualVisibility;
        bool visible = MatchesPanel(watch.Bounds, patch =>
        {
            if (!watch.Matches(patch)) return false;
            if (pointer.HasValue)
                highlight = RitualGrid.HoveredItem(patch, watch.Bounds, pointer.Value);
            return true;
        });
        if (!visible) DismissChangedRitual();
        hover = highlight;
        return visible;
    }

    private bool RuneshapesStillVisible()
    {
        return runeshapeVisibility == null || MatchesPanel(runeshapeVisibility.Bounds, runeshapeVisibility.Matches);
    }

    private bool MatchesPanel(Rectangle area, Func<Bitmap, bool> matches)
    {
        area.Offset(vendorClient.Location);
        try
        {
            using (var patch = VendorScreenCapture.Capture(area))
                return matches(patch);
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (ExternalException) { return false; }
    }

    private bool GroundStillVisible()
    {
        var label = groundLoot.Anchor;
        label.Offset(expeditionArea.Location);
        try
        {
            using (var patch = VendorScreenCapture.Capture(label))
                return groundLoot.StillVisible(patch);
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (ExternalException) { return false; }
    }

    private void DismissExpedition()
    {
        copyWatch.Stop();
        desk.RitualCopyPressed = null;
        ritualVisibility = null;
        ritualMisses = 0;
        if (stashGrid != null || ritualGrid != null || runeshapeVisibility != null)
            HideClipboardNotice();
        runeshapeVisibility = null;
        pageMisses = 0;
        SetVerifyShortcut(false);
        stashVisibility = null;
        checkStash = false;
        stashMisses = 0;
        if (rewardScanPending && !desk.IsDisposed)
            desk.Expedition.ShowScanState("Scan cancelled");
        rewardScanPending = false;
        runeshapeProgress = null;
        expeditionRows = null;
        ritualGrid = null;
        stashGrid = null;
        groundLoot = null;
        groundMisses = 0;
        ritualReroll = null;
        refreshingReroll = false;
        rewardLeague = null;
        verificationRevision++;
        if (expeditionRequest != null)
        {
            expeditionRequest.Cancel();
            expeditionRequest = null;
            HideClipboardNotice();
        }
        if (expeditionOverlay.Visible)
            expeditionOverlay.Hide();
    }

    private static bool CopyChordDown()
    {
        return VendorDismissal.IsKeyDown(Keys.ControlKey) && VendorDismissal.IsKeyDown(Keys.C);
    }

    private Point GridPointer()
    {
        Point point = Cursor.Position;
        point.Offset(-expeditionArea.Left, -expeditionArea.Top);
        return point;
    }

    private Rectangle SlotAt(Point pointer)
    {
        if (stashGrid != null)
        {
            foreach (var cell in stashGrid.Cells)
                if (cell.Contains(pointer)) return cell;
        }
        else if (ritualGrid != null)
        {
            foreach (var row in expeditionRows)
                if (row.Row.Bounds.Contains(pointer)) return row.Row.Bounds;
            return RitualItem.CellAt(ritualGrid.Bounds, pointer, ritualGrid.RowCount);
        }
        return Rectangle.Empty;
    }

    // Only sample the copy chord and sequence number over an active game grid.
    // When the keyboard hook misses Ctrl+C, the game may have already copied.
    private void PollSlotCopy(bool copyPressed = false)
    {
        if (rewardScanPending || !expeditionOverlay.Visible || expeditionRows == null ||
            game != vendorWindow || (stashGrid == null && ritualGrid == null))
            return;
        uint current = GetClipboardSequenceNumber();
        Point pointer = GridPointer();
        bool chord = copyPressed || CopyChordDown();
        if (!copyWatch.Active) copyWatch.Arm(current, chord);
        bool alt = VendorDismissal.IsKeyDown(Keys.Menu);
        var owner = copyWatch.Changed(current) ? GameWindows.ClipboardSource(vendorWindow) : CopySource.Unknown;
        var signal = copyWatch.Poll(current, SlotAt(pointer), chord, alt, owner);
        switch (signal)
        {
            case CopySignal.Chord:
            case CopySignal.GameCopy:
            case CopySignal.Unattributed:
                BeginSlotCopy(false, pointer, current, signal);
                break;
            case CopySignal.Moved:
                DebugLog.Write("Verify", "Pointer changed slots during copy. Hold it over one item and retry.");
                if (chord || owner == CopySource.Game)
                    ExpeditionNotice(vendorWindow, expeditionArea, "Hold the pointer over one item and press Ctrl+C again.");
                break;
            case CopySignal.Foreign:
                DebugLog.Write("Verify", "Ignored clipboard change from another application.");
                break;
        }
    }

    private bool TryConfirmSlot(bool sendCopy)
    {
        if (GameWindows.Foreground != vendorWindow || (!sendCopy && !VendorDismissal.IsKeyDown(Keys.ControlKey)))
            return false;
        if (!rewardScanPending && ritualGrid == null && stashGrid == null)
            return false;
        BeginSlotCopy(sendCopy, GridPointer(), GetClipboardSequenceNumber(), CopySignal.None);
        return true;
    }

    private void BeginSlotCopy(bool sendCopy, Point pointer, uint sequence, CopySignal signal)
    {
        IntPtr source = vendorWindow;
        Rectangle client = vendorClient;
        int revision = vendorRevision;
        string key = sendCopy ? settings.VerifyKey : "Ctrl+C";
        bool ready = !rewardScanPending && expeditionRows != null && expeditionOverlay.Visible;
        var slot = ready ? SlotAt(pointer) : Rectangle.Empty;
        string expected = null;
        if (signal == CopySignal.Unattributed)
        {
            if (ritualVisibility == null)
            {
                expected = StashReader.ExpectedCopyName(stashGrid, expeditionRows, slot);
                if (expected == null)
                {
                    DebugLog.Write("Verify", "Clipboard owner unknown. No uncertain stack with a known item here. Try a Verify slot key in Hotkeys.");
                    return;
                }
            }
            if (expeditionRequest != null)
            {
                DebugLog.Write("Verify", "Skipped clipboard change while refreshing prices. Retry when prices appear.");
                return;
            }
        }
        string hint = VerificationHint(ready, VendorDismissal.IsKeyDown(Keys.Menu), !slot.IsEmpty);
        if (hint != null)
        {
            desk.BeginInvoke((Action)delegate
            {
                if (!StillInExpedition(revision, source, client)) return;
                DebugLog.Write("Verify", key + " received. " + hint);
                if (!rewardScanPending) RestartVendorLifetime();
                ExpeditionNotice(source, client, hint);
            });
            return;
        }
        // Reserve the copy before yielding back to Windows. The shortcut and
        // the game clipboard update are two observations of the same action.
        copyWatch.Claim();
        int id = ++verificationRevision;
        desk.BeginInvoke((Action)(async delegate
        {
            try
            {
                if (id != verificationRevision || !StillInExpedition(revision, source, client)) return;
                Rectangle hover = Rectangle.Empty;
                if (signal == CopySignal.Unattributed)
                {
                    if (!EnsureGridVisible(pointer, out hover)) return;
                    if (ritualVisibility != null)
                    {
                        if (!RitualItem.UncertainHover(ritualGrid.Bounds, expeditionRows, pointer, hover))
                        {
                            DebugLog.Write("Verify", "Clipboard owner unknown. Hover one highlighted Ritual reward marked for verification or use a Verify slot key.");
                            return;
                        }
                        DebugLog.Write("Verify", "Clipboard owner unknown. Checking the highlighted Ritual reward.");
                    }
                    else
                    {
                        DebugLog.Write("Verify", "Clipboard owner unknown. Checking for an exact match to the uncertain stack.");
                    }
                }
                else
                {
                    DebugLog.Write("Verify", signal == CopySignal.GameCopy ? "Fresh item copy detected over a slot without a keyboard callback." :
                        signal == CopySignal.Chord ? "Ctrl+C detected by the backup check." : key + " received over a scanned slot.");
                    RestartVendorLifetime();
                }
                if (sequence == 0)
                {
                    DebugLog.Write("Verify", "Could not establish clipboard state.");
                    ExpeditionNotice(source, client, "Clipboard unavailable. Try Ctrl+C again.");
                    return;
                }
                if (sendCopy)
                {
                    if (!EnsureGridVisible()) return;
                    bool copied = await SellerChatSubmit.CopyItemAsync(source, () => id == verificationRevision &&
                        StillInExpedition(revision, source, client) && expeditionOverlay.Visible &&
                        slot.Contains(GridPointer()), sequence);
                    if (!copied)
                    {
                        DebugLog.Write("Verify", "Copy interrupted. Check focus, modifiers and pointer position.");
                        if (id == verificationRevision && StillInExpedition(revision, source, client))
                            ExpeditionNotice(source, client, "Keep the pointer still and try Ctrl+C.");
                        return;
                    }
                }
                await ConfirmSlotCopy(pointer, slot, sequence, signal, expected, hover, id, revision);
            }
            finally
            {
                if (id == verificationRevision) copyWatch.Finish(GetClipboardSequenceNumber());
            }
        }));
    }

    internal static string VerificationHint(bool ready, bool altHeld, bool onSlot)
    {
        if (!ready) return "Wait for prices, then hover a slot and retry.";
        if (altHeld) return "Release Alt, then press Ctrl+C over the item.";
        return onSlot ? null : "Move the pointer over a scanned slot and retry.";
    }

    private async Task ConfirmSlotCopy(Point pointer, Rectangle slot, uint sequence, CopySignal signal,
        string expected, Rectangle hover, int id, int revision)
    {
        IntPtr source = vendorWindow;
        Rectangle client = vendorClient;
        bool alreadyCopied = SlotCopyWatch.AlreadyCopied(signal);
        Poe2ClipboardItem copy = null;
        string failure = "Clipboard unchanged. Hover an item and try Ctrl+C.";
        for (int i = 0; i < 24; i++)
        {
            if (!alreadyCopied || i != 0) await Task.Delay(42);
            if (id != verificationRevision || !StillInExpedition(revision, source, client))
                return;
            uint current = GetClipboardSequenceNumber();
            if (!SlotCopyWatch.Accepts(sequence, current, signal))
            {
                if (current == 0 || !alreadyCopied) continue;
                failure = "Clipboard changed during verification. Try Ctrl+C again.";
                break;
            }
            if (!slot.Contains(GridPointer()))
            {
                failure = "Slot changed. Hold the pointer still and retry.";
                break;
            }
            if (GameWindows.ClipboardSource(source) == CopySource.Other)
            {
                failure = "Another app changed the clipboard. Try Ctrl+C again.";
                break;
            }
            try
            {
                string text = Clipboard.GetText();
                if (!slot.Contains(GridPointer()))
                {
                    failure = "Slot changed. Hold the pointer still and retry.";
                    break;
                }
                if (GetClipboardSequenceNumber() != current) continue;
                if (Poe2ClipboardItem.TryParse(text, out copy))
                    break;
                failure = "No readable English item text. Try Ctrl+C again.";
                if (alreadyCopied) break;
            }
            catch (ExternalException) { failure = "Clipboard busy. Try Ctrl+C again."; }
        }
        if (id != verificationRevision || !StillInExpedition(revision, source, client)) return;
        // If the writer replaced a partial copy during the read, leave the
        // newer revision for the next poll with its own slot and owner checks.
        copyWatch.Finish(alreadyCopied ? sequence : GetClipboardSequenceNumber());
        Rectangle liveHover;
        if (!EnsureGridVisible(copy == null ? (Point?)null : GridPointer(), out liveHover)) return;
        if (signal == CopySignal.Unattributed)
        {
            string problem = copy == null ? failure :
                !slot.Contains(GridPointer()) || GetClipboardSequenceNumber() != sequence ?
                    "Slot or clipboard changed during verification." :
                ritualVisibility == null ? StashReader.StackCopyProblem(expected, copy) :
                hover != liveHover ? "Ritual highlight changed during verification." :
                RitualItem.CopyProblem(ritualGrid.Bounds, expeditionRows, pointer, hover, copy);
            if (problem != null)
            {
                DebugLog.Write("Verify", "Ignored clipboard change. " + problem + " Try a Verify slot key in Hotkeys.");
                return;
            }
            DebugLog.Write("Verify", ritualVisibility != null ? "Fresh copy accepted for the highlighted Ritual reward." :
                "Copied stack matches the uncertain slot and tier.");
            RestartVendorLifetime();
        }
        if (copy == null)
        {
            DebugLog.Write("Verify", failure);
            ExpeditionNotice(source, expeditionArea, failure);
            return;
        }
        var rows = stashGrid != null ? StashReader.ApplyCopy(stashGrid, expeditionRows, pointer, copy) :
            RitualItem.ApplyCopy(ritualGrid.Bounds, expeditionRows, pointer, copy, ritualGrid.RowCount, liveHover);
        if (rows == null)
        {
            DebugLog.Write("Verify", "Copied item not supported in this slot.");
            ExpeditionNotice(source, expeditionArea, "Hover a supported item and press Ctrl+C.");
            return;
        }
        var checkedItem = rows.First(r => r.Bounds.Contains(pointer)).Ritual;
        if (expeditionRequest != null)
            expeditionRequest.Cancel();
        var request = new CancellationTokenSource();
        expeditionRequest = request;
        try
        {
            DebugLog.Write("Rewards", "Checking prices after Ctrl+C verification.");
            var pricing = await ExpeditionPricing.LoadAsync(rewardLeague, rows,
                desk.Scout, desk.Exchange, request.Token);
            if (id != verificationRevision || !StillInExpedition(revision, source, client))
                return;
            if (!EnsureGridVisible()) return;
            ShowRewardPrices(pricing);
            var result = expeditionRows.First(r => r.Row.Bounds.Contains(pointer));
            DebugLog.Write("Verify", ritualVisibility != null && !result.Total.HasValue ?
                "Ritual item verified. No market estimate available." : "Item verified and prices refreshed.");
            ExpeditionNotice(source, expeditionArea, "Checked " + checkedItem.Slot + "   " + checkedItem.Name);
        }
        catch (OperationCanceledException) { DebugLog.Write("Rewards", "Verification cancelled."); }
        catch (IOException ex) { VerificationFailed(id, ex); }
        catch (ExternalException ex) { VerificationFailed(id, ex); }
        catch (InvalidOperationException ex) { VerificationFailed(id, ex); }
        finally
        {
            if (expeditionRequest == request) expeditionRequest = null;
            request.Dispose();
        }
    }

    private void VerificationFailed(int id, Exception ex)
    {
        DebugLog.Error("Rewards", "Could not display verified prices.", ex);
        if (id == verificationRevision) DismissVendor();
    }

    private static void LogRewardPrices(ExpeditionResult[] rows)
    {
        int priced = rows.Count(r => !r.Stale && (r.Total.HasValue || (r.UnitOnly && r.UnitPrice.HasValue)));
        int stale = rows.Count(r => r.Stale);
        int verify = rows.Count(r => r.Row.Ritual != null && r.Row.Ritual.Verify);
        DebugLog.Write("Rewards", "Displayed " + rows.Length + " rows. " + priced + " priced, " + stale +
            " stale, " + (rows.Length - priced - stale - verify) + " unpriced, " + verify + " for Ctrl+C verification.");
    }

    private static void LogStashRead(StashGrid stash, ExpeditionRow[] rows)
    {
        string kind = stash.Kind == "Currency" || stash.Kind == "Essence" || stash.Kind == "Gem" ||
            stash.Kind == "Runes" || SpecialStashCatalog.Supports(stash.Kind) ? stash.Kind : "Other";
        var slot = stash.Cells.FirstOrDefault();
        int uncertain = rows.Count(r => r.Ritual.Verify);
        int unreadable = rows.Count(r => r.Ritual.Quantity <= 0);
        DebugLog.Write("Rewards", kind + " stash detected. " + stash.Cells.Length + " slots" +
            (slot.IsEmpty ? "" : ", first slot " + slot.Width + "x" + slot.Height + " px") +
            ". " + rows.Length + " stacks, " + uncertain + " uncertain, " + unreadable + " with unreadable quantity.");
        if (unreadable > 0)
            DebugLog.Write("Rewards", "Move tooltips away or increase UI scale and rescan. Hover a stack and press Ctrl+C to verify it.");
    }

    private void ShowRewardPrices(ExpeditionPricing prices)
    {
        HideClipboardNotice();
        rewardLeague = prices.League;
        expeditionRows = prices.Evaluate();
        SetVerifyShortcut(stashGrid != null || ritualGrid != null);
        desk.Expedition.SetResults(rewardLeague, expeditionRows, stashGrid, groundLoot,
            ritualGrid != null && ritualGrid.IsVendor);
        expeditionOverlay.Present(expeditionArea, expeditionRows, ritualGrid, settings.RitualHighlightEx, stashGrid, groundLoot);
        if (!copyWatch.Active && (stashGrid != null || ritualGrid != null))
        {
            copyWatch.Arm(GetClipboardSequenceNumber(), CopyChordDown());
            if (ritualVisibility != null) desk.RitualCopyPressed = () => PollSlotCopy(true);
            DebugLog.Write("Verify", "Ready for Ctrl+C over a slot. Backup copy detection active.");
        }
        LogRewardPrices(expeditionRows);
        RestartVendorLifetime();
    }

    private bool StillInExpedition(int revision, IntPtr source, Rectangle original)
    {
        Rectangle current;
        return !desk.IsDisposed && revision == vendorRevision && GameWindows.Foreground == source &&
            GameWindows.TryGetGameArea(source, out current) && current == original;
    }

    private void ExpeditionNotice(IntPtr source, Rectangle area, string message)
    {
        var anchor = new Point(area.Left + Math.Min(area.Width / 2, (int)(area.Height * .56)), area.Top + 94);
        if (clipboardNotice.ShowNear(anchor, area, message))
        {
            clipboardNoticeWindow = source;
            copiedTimer.Stop();
            copiedTimer.Start();
        }
    }

    // Only observe the player's own click. Return from the mouse callback
    // before dismissing the old prices or capturing a new frame.
    private bool TryRefreshRitual(Point pointer)
    {
        if (ritualReroll == null || !expeditionOverlay.Visible || GameWindows.Foreground != vendorWindow)
            return false;
        pointer.Offset(-expeditionArea.Left, -expeditionArea.Top);
        if (!RitualReroll.OnButton(ritualGrid, pointer))
            return false;
        int revision = vendorRevision;
        IntPtr source = vendorWindow;
        Rectangle client = vendorClient;
        var reroll = ritualReroll;
        desk.BeginInvoke((Action)(async delegate
        {
            if (StillInExpedition(revision, source, client) && reroll == ritualReroll)
                await ScanExpedition(source, client, reroll);
        }));
        return true;
    }

    private async Task ScanExpedition(IntPtr source, Rectangle client, RitualReroll reroll = null)
    {
        // A manual scan can take over while waiting for a clicked reroll.
        bool closing = reroll == null && !refreshingReroll && (expeditionRequest != null || expeditionOverlay.Visible);
        bool cancelling = closing && rewardScanPending;
        DismissVendor();
        if (closing)
        {
            DebugLog.Write("Rewards", cancelling ? "Shortcut cancelled the scan." : "Shortcut closed the results.");
            if (cancelling)
                ExpeditionNotice(source, client, "Scan cancelled");
            return;
        }

        int revision = BeginVendor(source, client);
        // The visible result gets the full display period. A slow network
        // must not use up the dismissal timer while the scan is still running.
        vendorLifetime.Stop();
        rewardScanPending = true;
        desk.Expedition.ShowScanState("Reading items…");
        var request = new CancellationTokenSource();
        expeditionRequest = request;
        refreshingReroll = reroll != null;
        var visible = Rectangle.Intersect(client, Screen.FromHandle(source).Bounds);
        var elapsed = Stopwatch.StartNew();
        string stage = "screen capture";
        bool completed = false;
        Exception error = null;
        string failure = null;
        try
        {
            if (visible.Location != client.Location || visible.Height != client.Height)
                throw new ArgumentOutOfRangeException("client");
            if (!StillInExpedition(revision, source, client))
                return;
            ExpeditionRow[] rows = null;
            RitualGrid board = null;
            RitualVisibility boardVisibility = null;
            StashGrid stash = null;
            GroundLoot ground = null;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                if (reroll != null)
                    await Task.Delay(attempt == 0 ? 375 : 180, request.Token);
                if (!StillInExpedition(revision, source, client))
                    return;
                // The Tribute header and the last grid columns can extend past
                // the left panel crop. Rerolls need the same coordinates as F6.
                stage = "screen capture";
                using (Bitmap screen = VendorScreenCapture.Capture(visible))
                {
                    if (attempt == 0)
                        DebugLog.Write("Rewards", (reroll == null ? "Captured " : "Ritual refresh captured ") +
                            screen.Width + "x" + screen.Height + ".");
                    if (!StillInExpedition(revision, source, client))
                        return;
                    if (reroll == null)
                        ExpeditionNotice(source, visible, "Reading items…");
                    stage = "Ritual detection";
                    board = await Task.Run(() => RitualGrid.Find(screen));
                    if (!StillInExpedition(revision, source, client))
                        return;
                    if (board == null && reroll == null)
                    {
                        // Only the left-anchored stash and Runeshapes readers use this crop.
                        var region = new Rectangle(visible.Location, new Size(
                            Math.Min(visible.Width, visible.Height * 11 / 10 + 20), visible.Height));
                        using (Bitmap frame = screen.Clone(new Rectangle(Point.Empty, region.Size),screen.PixelFormat))
                        {
                            stage = "stash detection and gem OCR";
                            stash = await StashGrid.FindAnyAsync(frame);
                            if (!StillInExpedition(revision, source, client)) return;
                            if (stash == null)
                            {
                                DebugLog.Write("Rewards", "No supported stash detected. Checking other panels.");
                                stage = "vendor detection";
                                board = await RitualGrid.FindVendorAsync(screen);
                                if (!StillInExpedition(revision, source, client)) return;
                            }
                            if (stash != null)
                            {
                                stashVisibility = StashVisibility.Create(frame, stash);
                                stage = "stash stack recognition";
                                rows = await Task.Run(() => StashReader.Read(frame, stash));
                                LogStashRead(stash, rows);
                            }
                            else if (board == null)
                            {
                                stage = "Runeshape OCR";
                                bool rechecking = false;
                                rows = await ExpeditionReader.ReadPageAsync(frame, async delegate
                                {
                                    rechecking = true;
                                    if (!StillInExpedition(revision, source, client)) throw new OperationCanceledException();
                                    DebugLog.Write("Rewards", "Unclear reward text. Retrying OCR.");
                                    ExpeditionNotice(source, visible, "Rechecking reward text…");
                                    await Task.Delay(260, request.Token);
                                    if (!StillInExpedition(revision, source, client)) throw new OperationCanceledException();
                                    HideClipboardNotice();
                                    await Task.Delay(55, request.Token);
                                    if (!StillInExpedition(revision, source, client)) throw new OperationCanceledException();
                                    return VendorScreenCapture.Capture(region);
                                }, request.Token, (page, choices) =>
                                {
                                    runeshapeVisibility = RuneshapeVisibility.Create(page, choices);
                                });
                                if (rechecking && rows.Length == 0)
                                {
                                    failure = "The Runeshape list moved or closed.";
                                    return;
                                }
                            }
                        }
                        if (board == null && stash == null && rows.Length == 0 && StillInExpedition(revision, source, client))
                        {
                            HideClipboardNotice();
                            stage = "ground loot OCR";
                            ground = await GroundLoot.ReadAsync(screen, request.Token);
                            if (ground != null) rows = ground.Items;
                        }
                    }
                    if (board != null)
                    {
                        stage = board.IsVendor ? "vendor item recognition" : "Ritual item recognition";
                        boardVisibility = board.IsVendor ? null : RitualVisibility.Create(screen, board);
                        rows = await Task.Run(() => RitualItem.Read(screen, board));
                    }
                }
                if (reroll == null || reroll.Ready(rows))
                    break;
                rows = null;
            }
            if (!StillInExpedition(revision, source, client))
                return;
            if (rows == null)
            {
                failure = "Couldn’t confirm new rewards. Move off the grid and scan again.";
                return;
            }
            if (rows.Length == 0 && board == null && stash == null && ground == null)
            {
                failure = "Show Buy or Sell, Ritual, Runeshapes, a supported stash tab or ground loot.";
                return;
            }
            // Accept a reroll even while the first set of quotes is loading.
            ritualGrid = board;
            ritualVisibility = boardVisibility;
            ritualReroll = board != null && !board.IsVendor && board.RerollAvailable ? new RitualReroll(rows) : null;
            expeditionArea = visible;
            if (board != null)
            {
                HideClipboardNotice();
                if (!board.IsVendor && (ritualVisibility == null || !RitualStillVisible()))
                {
                    failure = "Ritual changed or closed. Show the whole grid and scan again.";
                    return;
                }
                desk.Expedition.ShowScanState((board.IsVendor ? "Vendor" : "Ritual") +
                    " found · checking " + rows.Length + " items…");
                if (rows.Length > 0)
                {
                    var preview = rows.Select(ExpeditionPricing.Parse).ToArray();
                    foreach (var item in preview)
                        if (!item.Row.Ritual.Verify && !item.Row.Ritual.Unpriced) item.Lookup = "Checking";
                    expeditionOverlay.Present(visible, preview, board);
                }
            }
            else if (stash == null && ground == null)
                ExpeditionNotice(source, visible, "Checking market prices…");
            bool empty = rows.Length == 0 ||
                ((board != null || stash != null) && rows.All(r => r.Ritual.Verify || r.Ritual.Unpriced)) ||
                (board == null && stash == null && ground == null && rows.All(r => r.Text.Length == 0));
            DebugLog.Write("Rewards", "Finished " + stage + " after " + elapsed.ElapsedMilliseconds + " ms." +
                (stash == null ? " " + rows.Length + " rows." : "") +
                (empty ? " No items to price." : " Checking market prices."));
            stage = "market pricing";
            var prices = empty ? new ExpeditionPricing(desk.Expedition.League, rows) :
                await ExpeditionPricing.LoadAsync(desk.Expedition.League, rows,
                    desk.Scout, desk.Exchange, request.Token);
            if (!StillInExpedition(revision, source, client))
                return;
            stage = "displaying prices";
            stashGrid = stash;
            groundLoot = ground;
            if (!RitualStillVisible())
            {
                failure = "Ritual changed or closed. Show the whole grid and scan again.";
                return;
            }
            if (!StashStillVisible())
            {
                failure = "Stash changed or closed. Open the tab and scan again.";
                return;
            }
            if (ground != null && !GroundStillVisible())
            {
                failure = "The drops moved. Scan again with the loot labels visible.";
                return;
            }
            if (board == null && stash == null && ground == null)
            {
                HideClipboardNotice();
                if (!RuneshapesStillVisible())
                {
                    failure = "The Runeshape list moved or closed.";
                    return;
                }
                var results = prices.Evaluate();
                if (results.Any(r => r.NeedsListings))
                {
                    // Keep checking the original page throughout the trade queue.
                    vendorLifetime.Stop();
                    rewardLeague = prices.League;
                    expeditionRows = results;
                    stage = "gem trade lookup";
                    DebugLog.Write("Rewards", settings.ExpeditionTradeGems ? "Checking gem listings." : "Gem trade checks disabled.");
                    try
                    {
                        await runeshapeMarket.CheckAsync(prices, results, delegate(string progress)
                        {
                            if (!StillInExpedition(revision, source, client))
                            {
                                request.Cancel();
                                return;
                            }
                            runeshapeProgress = progress;
                            if (progress == null)
                                desk.Expedition.SetResults(rewardLeague, results);
                            expeditionOverlay.Present(expeditionArea, results, null, 0, null, null, progress);
                            if (progress == null)
                            {
                                LogRewardPrices(results);
                                completed = true;
                            }
                        }, request.Token, settings.ExpeditionTradeGems);
                    }
                    finally
                    {
                        if (revision == vendorRevision && !desk.IsDisposed) RestartVendorLifetime();
                    }
                    return;
                }
            }
            ShowRewardPrices(prices);
            completed = true;
        }
        catch (OperationCanceledException) { }
        catch (IOException ex) { error = ex; failure = "League data unavailable. Check your league and try again."; }
        catch (ArgumentException ex) { error = ex; failure = "Keep the rewards panel fully visible on one monitor."; }
        catch (InvalidOperationException ex) { error = ex; failure = "Reward scan unavailable. Check windowed mode and English OCR."; }
        catch (ExternalException ex) { error = ex; failure = "Windows could not display reward prices."; }
        finally
        {
            string duration = " after " + elapsed.ElapsedMilliseconds + " ms.";
            if (error != null)
                DebugLog.Error("Rewards", "Failed during " + stage + duration + " " + failure, error);
            else if (failure != null)
                DebugLog.Write("Rewards", "Scan stopped" + duration + " " + failure);
            else if (completed)
                DebugLog.Write("Rewards", "Scan completed" + duration);
            else if (request.IsCancellationRequested)
                DebugLog.Write("Rewards", "Cancelled during " + stage + duration);
            else
                DebugLog.Write("Rewards", "Interrupted during " + stage + duration +
                    " Keep PoE2 focused and its window stationary.");
            if (revision == vendorRevision && !desk.IsDisposed)
            {
                expeditionRequest = null;
                refreshingReroll = false;
                HideClipboardNotice();
                if (failure != null)
                    desk.Expedition.ShowScanState(failure);
                else if (!expeditionOverlay.Visible || expeditionRows == null)
                    desk.Expedition.ShowScanState("Scan interrupted · keep PoE2 focused");
                rewardScanPending = false;
                if (failure != null || !expeditionOverlay.Visible || expeditionRows == null)
                    DismissVendor();
                if (failure != null && GameWindows.Foreground == source)
                    ExpeditionNotice(source, visible, failure);
            }
            request.Dispose();
        }
    }
}
