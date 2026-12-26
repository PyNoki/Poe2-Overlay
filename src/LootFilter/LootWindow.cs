using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class OverlayApp
{
    private LootEditor lootEditor;
    private IntPtr lootGame;
    private bool reloadingLoot;
    private bool pickingLoot;
    private LootPicker lootPicker;
    private Rectangle pickerClient;

    private void EnsureLootEditor()
    {
        if (lootEditor != null) return;
        lootEditor = new LootEditor(FilterStore.Local()) { Icon = desk.Icon };
        lootEditor.EnableAlertPreviews();
        lootEditor.LeaveEditor += CloseLootEditor;
        lootEditor.PickRequested += delegate { PickLoot(true); };
    }

    private void OpenLootEditor()
    {
        if (desk.IsDisposed || reloadingLoot || pickingLoot) return;
        try
        {
            EnsureLootEditor();
            Rectangle client = Rectangle.Empty;
            IntPtr active = GameWindows.Foreground;
            bool inGame = active != IntPtr.Zero && active == game && GameWindows.TryGetGameArea(active, out client);
            ShowLootEditor(inGame ? active : IntPtr.Zero, client);
        }
        catch (Exception ex)
        {
            DebugLog.Error("Loot", "Could not open the loot editor.", ex);
            Notify("Could not open loot filter. " + ex.Message);
        }
    }

    private void ShowLootEditor(IntPtr target, Rectangle client)
    {
        lootGame = target;
        bool inGame = target != IntPtr.Zero;
        var work = inGame ? Screen.FromHandle(target).WorkingArea : Screen.FromPoint(Cursor.Position).WorkingArea;
        if (inGame)
        {
            var visible = Rectangle.Intersect(work, client);
            if (visible.Width >= 860 && visible.Height >= 550) work = visible;
        }
        lootEditor.Open(work, inGame, inGame && !desk.Seller.IsActive &&
            GameInputAccess.IsGameElevatedAboveOverlay(target) == false);
    }

    private bool PickerTargetValid()
    {
        Rectangle client;
        return !desk.IsDisposed && lootGame != IntPtr.Zero &&
            GameWindows.TryGetGameArea(lootGame, out client) && client == pickerClient;
    }

    private void CheckLootPicker()
    {
        if (lootPicker != null && lootPicker.Visible && !PickerTargetValid())
            lootPicker.DialogResult = DialogResult.Abort;
    }

    // Start only from the verified game wheel or its editor. Capture one frame
    // after our own HUD is gone. No polling, clipboard access or game input.
    private async void PickLoot(bool fromEditor)
    {
        if (desk.IsDisposed || pickingLoot || reloadingLoot || filters.Visible) return;
        IntPtr target = fromEditor ? lootGame : game;
        if (target == IntPtr.Zero || GameWindows.Foreground != (fromEditor ? lootEditor.Handle : target) ||
            !GameWindows.TryGetGameArea(target, out pickerClient)) return;
        pickingLoot = true;
        try
        {
            EnsureLootEditor();
            if (GameWindows.Foreground != (fromEditor ? lootEditor.Handle : target)) return;
            lootGame = target;
            if (fromEditor) lootEditor.Hide();
            DismissVendor();
            HideClipboardNotice();
            infusions.ClearRings();
            button.Hide();
            RefreshOverlayControls(Rectangle.Empty);
            do
            {
                if (GameWindows.Foreground != target) SetForegroundWindow(target);
                // Give the compositor a frame to remove the wheel, editor or previous snapshot.
                await Task.Delay(65);
                if (!PickerTargetValid() || GameWindows.Foreground != target) return;
                Rectangle visible = Rectangle.Intersect(pickerClient, Screen.FromHandle(target).Bounds);
                if (visible.Width < 600 || visible.Height < 320)
                    throw new InvalidOperationException("Keep PoE2 visible on one monitor to pick loot.");
                using (var frame = VendorScreenCapture.Capture(visible))
                {
                    if (!PickerTargetValid() || GameWindows.Foreground != target) return;
                    using (var picker = new LootPicker(frame, visible.Location, lootEditor.Catalog))
                    {
                        lootPicker = picker;
                        var result = picker.Pick();
                        lootPicker = null;
                        if (result == DialogResult.Abort || !PickerTargetValid()) return;
                        if (result == DialogResult.Retry) continue;
                        if (result == DialogResult.OK || fromEditor)
                        {
                            ShowLootEditor(target, pickerClient);
                            if (picker.Picked != null)
                                lootEditor.ShowPicked(picker.Picked, picker.Hits.Select(h => h.Entry));
                        }
                        else if (GameWindows.Foreground != target) SetForegroundWindow(target);
                        return;
                    }
                }
            } while (true);
        }
        catch (Exception ex)
        {
            if (desk.IsDisposed) return;
            DebugLog.Error("Loot", "Could not start the screen picker.", ex);
            Notify("Could not pick loot. " + ex.Message);
        }
        finally
        {
            lootPicker = null;
            pickingLoot = false;
            if (lootEditor == null || !lootEditor.Visible) lootGame = IntPtr.Zero;
        }
    }

    private void UpdateLootEditorFocus(bool inGame)
    {
        if (lootEditor == null || !lootEditor.Visible || !lootEditor.Enabled || lootEditor.ContainsFocus) return;
        // Clicking back into the game dismisses the panel but never applies edits.
        if (inGame && lootGame != IntPtr.Zero)
        {
            if (!lootEditor.SaveDraft()) Notify("Loot filter draft could not be saved. Reopen the editor to retry.");
            lootEditor.Hide();
            lootGame = IntPtr.Zero;
        }
        else if (lootEditor.TopMost) lootEditor.TopMost = false;
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    private async void CloseLootEditor(bool reload)
    {
        var target = lootGame;
        lootGame = IntPtr.Zero;
        Rectangle area;
        bool verified = target != IntPtr.Zero && GameWindows.Foreground == lootEditor.Handle &&
            GameWindows.TryGetGameArea(target, out area);
        lootEditor.Hide();
        if (verified && GameWindows.Foreground != target) SetForegroundWindow(target);
        if (!reload) return;

        reloadingLoot = true;
        try
        {
            bool selectionChanged = false;
            string fail = !verified || GameInputAccess.IsGameElevatedAboveOverlay(target) != false
                ? "Check game focus and permissions, then reload in PoE2."
                : await LootReload.SendAsync(target, delegate {
                    if (desk.IsDisposed || lootEditor.IsDisposed || lootEditor.Visible ||
                        desk.Seller.IsActive || filters.Visible || scanning) return false;
                    if (!lootEditor.CanReloadSelection()) selectionChanged = true;
                    return !selectionChanged;
                });
            if (desk.IsDisposed) return;
            if (selectionChanged) fail = "Reload stopped. Check chat and select Poe2 Overlay in PoE2.";
            string notice = fail == null ? "Filter saved. Reload command sent." : "Filter saved. " + fail;
            if (GameWindows.Foreground == target && GameWindows.TryGetGameArea(target, out area) &&
                clipboardNotice.ShowNear(new Point(area.Left + 24, area.Bottom - area.Height / 3), area, notice))
            {
                clipboardNoticeWindow = target;
                copiedTimer.Stop();
                copiedTimer.Start();
            }
            else if (fail != null) Notify(notice);
            DebugLog.Write("Loot", fail == null ? "Reload command sent to PoE2." : "Reload interrupted. Check PoE2.");
        }
        catch (Exception ex)
        {
            if (desk.IsDisposed) return;
            DebugLog.Error("Loot", "Reload interrupted.", ex);
            Notify("Filter saved. Check chat and refresh the filter in PoE2.");
        }
        finally { reloadingLoot = false; }
    }
}
