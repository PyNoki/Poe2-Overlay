using System;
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
    private StashGrid stashGrid;
    private GroundLoot groundLoot;
    private int groundMisses;
    private RitualReroll ritualReroll;
    private bool refreshingReroll;
    private string rewardLeague;
    private int verificationRevision;

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    private void SetExpeditionShortcut(bool enabled)
    {
        if (expeditionRegistered)
        {
            desk.RemoveShortcut(ExpeditionHotkey);
            expeditionRegistered = false;
        }
        if (alternateExpeditionRegistered)
        {
            desk.RemoveShortcut(AlternateExpeditionHotkey);
            alternateExpeditionRegistered = false;
        }
        if (!enabled)
            return;

        // An overlay may consume plain F6 even after Windows registers it.
        // Keep a separately registered shortcut available while PoE2 has focus.
        expeditionRegistered = settings.ExpeditionF6 && desk.AddShortcut(ExpeditionHotkey, Keys.F6, 0);
        alternateExpeditionRegistered = desk.AddShortcut(AlternateExpeditionHotkey, Keys.F6);
        desk.Expedition.SetShortcut(expeditionRegistered ?
            (alternateExpeditionRegistered ? "F6 or Ctrl+Alt+F6" : "F6") :
            alternateExpeditionRegistered ? "Ctrl+Alt+F6" : "Unavailable");
        if (!warnedAboutExpeditionKey && !expeditionRegistered && (settings.ExpeditionF6 || !alternateExpeditionRegistered))
        {
            warnedAboutExpeditionKey = true;
            Notify(alternateExpeditionRegistered
                ? "F6 is in use. Press Ctrl+Alt+F6 for vendors, loot, rewards and stash value."
                : "Rewards need F6 or Ctrl+Alt+F6. Free a shortcut and refocus PoE2.");
        }
    }

    private void SyncExpeditionLeague(string league)
    {
        if (expeditionRows != null && !String.Equals(league, rewardLeague, StringComparison.OrdinalIgnoreCase))
            DismissVendor();
        desk.Expedition.SetLeague(league);
    }

    private void RefreshExpeditionAge()
    {
        if (groundLoot != null && expeditionOverlay.Visible)
        {
            groundMisses = GroundStillVisible() ? 0 : groundMisses + 1;
            if (groundMisses >= 2) DismissVendor();
        }
        if (desk.Expedition.RefreshAge() && expeditionRows != null && expeditionOverlay.Visible)
            expeditionOverlay.Present(expeditionArea, expeditionRows, ritualGrid, settings.RitualHighlightEx, stashGrid, groundLoot, runeshapeProgress);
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

    // Observe an explicit player copy. No keys are sent, and an existing
    // clipboard item must never be associated with a newly hovered slot.
    private bool TryConfirmSlot()
    {
        if ((ritualGrid == null && stashGrid == null) || expeditionRows == null || !expeditionOverlay.Visible ||
            GameWindows.Foreground != vendorWindow || !VendorDismissal.IsKeyDown(Keys.ControlKey) ||
            VendorDismissal.IsKeyDown(Keys.Menu))
            return false;
        Point pointer = Cursor.Position;
        pointer.Offset(-expeditionArea.Left, -expeditionArea.Top);
        if (stashGrid != null ? !stashGrid.Cells.Any(cell => cell.Contains(pointer)) : !ritualGrid.Bounds.Contains(pointer))
            return false;
        uint sequence = GetClipboardSequenceNumber();
        int id = ++verificationRevision;
        int revision = vendorRevision;
        desk.BeginInvoke((Action)(async delegate { await ConfirmSlotCopy(pointer, sequence, id, revision); }));
        return true;
    }

    private async Task ConfirmSlotCopy(Point pointer, uint sequence, int id, int revision)
    {
        IntPtr source = vendorWindow;
        Rectangle client = vendorClient;
        if (id != verificationRevision || !StillInExpedition(revision, source, client))
            return;
        RestartVendorLifetime();
        Poe2ClipboardItem copy = null;
        for (int i = 0; i < 14; i++)
        {
            await Task.Delay(42);
            if (id != verificationRevision || !StillInExpedition(revision, source, client))
                return;
            if (GetClipboardSequenceNumber() == sequence)
                continue;
            try
            {
                if (Poe2ClipboardItem.TryParse(Clipboard.GetText(), out copy))
                    break;
            }
            catch (ExternalException) { }
        }
        if (copy == null)
        {
            ExpeditionNotice(source, expeditionArea, "No new item text. Hover the item and press Ctrl+C.");
            return;
        }
        var rows = stashGrid != null ? StashReader.ApplyCopy(stashGrid, expeditionRows, pointer, copy) :
            RitualItem.ApplyCopy(ritualGrid.Bounds, expeditionRows, pointer, copy, ritualGrid.RowCount);
        if (rows == null)
        {
            if (stashGrid != null) ExpeditionNotice(source, expeditionArea, "Hover a stored item and press Ctrl+C.");
            return;
        }
        var checkedItem = rows.First(r => r.Bounds.Contains(pointer)).Ritual;
        if (expeditionRequest != null)
            expeditionRequest.Cancel();
        var request = new CancellationTokenSource();
        expeditionRequest = request;
        try
        {
            var pricing = await ExpeditionPricing.LoadAsync(rewardLeague, rows,
                desk.Scout, desk.Exchange, request.Token);
            if (id != verificationRevision || !StillInExpedition(revision, source, client))
                return;
            ShowRewardPrices(pricing);
            ExpeditionNotice(source, expeditionArea, "Checked " + checkedItem.Slot + "   " + checkedItem.Name);
        }
        catch (OperationCanceledException) { }
        catch (IOException) { if (id == verificationRevision) DismissVendor(); }
        catch (ExternalException) { if (id == verificationRevision) DismissVendor(); }
        catch (InvalidOperationException) { if (id == verificationRevision) DismissVendor(); }
        finally
        {
            if (expeditionRequest == request) expeditionRequest = null;
            request.Dispose();
        }
    }

    private void ShowRewardPrices(ExpeditionPricing prices)
    {
        HideClipboardNotice();
        rewardLeague = prices.League;
        expeditionRows = prices.Evaluate();
        desk.Expedition.SetResults(rewardLeague, expeditionRows, stashGrid, groundLoot,
            ritualGrid != null && ritualGrid.IsVendor);
        expeditionOverlay.Present(expeditionArea, expeditionRows, ritualGrid, settings.RitualHighlightEx, stashGrid, groundLoot);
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
        string failure = null;
        try
        {
            if (visible.Location != client.Location || visible.Height != client.Height)
                throw new ArgumentOutOfRangeException("client");
            if (!StillInExpedition(revision, source, client))
                return;
            ExpeditionRow[] rows = null;
            RitualGrid board = null;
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
                using (Bitmap screen = VendorScreenCapture.Capture(visible))
                {
                    if (!StillInExpedition(revision, source, client))
                        return;
                    if (reroll == null)
                        ExpeditionNotice(source, visible, "Reading items…");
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
                            stash = await StashGrid.FindAnyAsync(frame);
                            if (!StillInExpedition(revision, source, client)) return;
                            if (stash == null)
                            {
                                board = await RitualGrid.FindVendorAsync(screen);
                                if (!StillInExpedition(revision, source, client)) return;
                            }
                            if (stash != null)
                                rows = await Task.Run(() => StashReader.Read(frame, stash));
                            else if (board == null)
                            {
                                bool rechecking = false;
                                rows = await ExpeditionReader.ReadPageAsync(frame, async delegate
                                {
                                    rechecking = true;
                                    if (!StillInExpedition(revision, source, client)) throw new OperationCanceledException();
                                    ExpeditionNotice(source, visible, "Rechecking reward text…");
                                    await Task.Delay(260, request.Token);
                                    if (!StillInExpedition(revision, source, client)) throw new OperationCanceledException();
                                    HideClipboardNotice();
                                    await Task.Delay(55, request.Token);
                                    if (!StillInExpedition(revision, source, client)) throw new OperationCanceledException();
                                    return VendorScreenCapture.Capture(region);
                                }, request.Token);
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
                            ground = await GroundLoot.ReadAsync(screen, request.Token);
                            if (ground != null) rows = ground.Items;
                        }
                    }
                    if (board != null)
                        rows = await Task.Run(() => RitualItem.Read(screen, board));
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
            ritualReroll = board != null && !board.IsVendor && board.RerollAvailable ? new RitualReroll(rows) : null;
            expeditionArea = visible;
            if (board != null)
            {
                HideClipboardNotice();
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
                (board != null && rows.All(r => r.Ritual.Verify || r.Ritual.Unpriced)) ||
                (board == null && stash == null && ground == null && rows.All(r => r.Text.Length == 0));
            var prices = empty ? new ExpeditionPricing(desk.Expedition.League, rows) :
                await ExpeditionPricing.LoadAsync(desk.Expedition.League, rows,
                    desk.Scout, desk.Exchange, request.Token);
            if (!StillInExpedition(revision, source, client))
                return;
            stashGrid = stash;
            groundLoot = ground;
            if (ground != null && !GroundStillVisible())
            {
                failure = "The drops moved. Scan again with the loot labels visible.";
                return;
            }
            if (board == null && stash == null && ground == null)
            {
                var results = prices.Evaluate();
                if (results.Any(r => r.NeedsListings))
                {
                    // Leave the exact same capture on screen while the queue
                    // is active. Escape, scroll, F6 or focus loss cancels it.
                    HideClipboardNotice();
                    vendorLifetime.Stop();
                    rewardLeague = prices.League;
                    expeditionRows = results;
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
        }
        catch (OperationCanceledException) { }
        catch (IOException) { failure = "League data unavailable. Check your league and try again."; }
        catch (ArgumentException) { failure = "Keep the rewards panel fully visible on one monitor."; }
        catch (InvalidOperationException) { failure = "Reward scan unavailable. Check windowed mode and English OCR."; }
        catch (ExternalException) { failure = "Windows could not display reward prices."; }
        finally
        {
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
