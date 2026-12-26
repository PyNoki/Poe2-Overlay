using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class OverlayApp
{
    private LootEditor lootEditor;
    private IntPtr lootGame;
    private bool reloadingLoot;

    private void OpenLootEditor()
    {
        if (desk.IsDisposed || reloadingLoot) return;
        try
        {
            if (lootEditor == null)
            {
                lootEditor = new LootEditor(FilterStore.Local()) { Icon = desk.Icon };
                lootEditor.LeaveEditor += CloseLootEditor;
            }
            Rectangle client = Rectangle.Empty;
            IntPtr active = GameWindows.Foreground;
            bool inGame = active != IntPtr.Zero && active == game && GameWindows.TryGetGameArea(active, out client);
            lootGame = inGame ? active : IntPtr.Zero;
            var work = inGame ? Screen.FromHandle(active).WorkingArea : Screen.FromPoint(Cursor.Position).WorkingArea;
            if (inGame)
            {
                var visible = Rectangle.Intersect(work, client);
                if (visible.Width >= 860 && visible.Height >= 550) work = visible;
            }
            lootEditor.Open(work, inGame, inGame && !elevatedGame && !desk.Seller.IsActive);
        }
        catch (Exception ex)
        {
            DebugLog.Error("Loot", "Could not open the loot editor.", ex);
            Notify("Could not open loot filter. " + ex.Message);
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
            string fail = !verified || GameInputAccess.IsGameElevatedAboveOverlay(target) != false
                ? "Check game focus and permissions, then reload in PoE2."
                : await LootReload.SendAsync(target, delegate {
                    return !desk.IsDisposed && !lootEditor.IsDisposed && !lootEditor.Visible &&
                        !desk.Seller.IsActive && !filters.Visible && !scanning;
                });
            if (desk.IsDisposed) return;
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
