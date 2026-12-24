using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// All registrations and callbacks run on the desk's message loop. Share one
// hook and queue actions so scans and chat work never run inside the callback.
internal sealed class GameKeyInput : IDisposable
{
    private const int WhKeyboardLowLevel = 13;
    private static readonly HookProc Callback = Keyboard;
    private static readonly Dictionary<Keys, PressFilter> Active = new Dictionary<Keys, PressFilter>();
    private static IntPtr hook;
    private PressFilter filter;
    private bool withControl;
    private bool disposed;
    internal bool Listening { get { return filter != null; } }

    internal bool Duplicate(int time)
    {
        return filter != null && filter.Captured(time);
    }

    internal static bool Supports(Keys key)
    {
        return key == Keys.Space || (key >= Keys.F1 && key <= Keys.F11);
    }

    internal bool Start(IntPtr target, Keys key, Action<int> onPress, bool control = false)
    {
        Stop();
        Rectangle bounds;
        if (disposed || !Supports(key) || onPress == null || target == IntPtr.Zero ||
            GameWindows.Foreground != target || !GameWindows.TryGetGameArea(target, out bounds))
            return false;

        PressFilter current;
        if (!Active.TryGetValue(key, out current))
            current = new PressFilter(target, key, VendorDismissal.IsKeyDown);
        if (!current.TryBind(target, control, onPress))
        {
            DebugLog.Write("Shortcuts", key + " is already assigned to another game shortcut.");
            return false;
        }
        if (hook == IntPtr.Zero)
        {
            hook = SetWindowsHookEx(WhKeyboardLowLevel, Callback, GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero)
            {
                int error = Marshal.GetLastWin32Error();
                DebugLog.Write("Shortcuts", "Could not capture " + key + ". Windows error " + error + ".");
                return false;
            }
        }
        withControl = control;
        filter = current;
        Active[key] = current;
        return true;
    }

    internal void Stop()
    {
        if (filter == null) return;
        filter.Unbind(withControl);
        if (!filter.HasBindings) Active.Remove(filter.Key);
        filter = null;
        if (Active.Count != 0) return;
        UnhookWindowsHookEx(hook);
        hook = IntPtr.Zero;
    }

    public void Dispose()
    {
        disposed = true;
        Stop();
    }

    private static IntPtr Keyboard(int code, IntPtr message, IntPtr data)
    {
        PressFilter current;
        if (code == 0 && Active.TryGetValue((Keys)Marshal.ReadInt32(data), out current) &&
            current.Handle(message.ToInt32(), Marshal.ReadInt32(data, 8), GameWindows.Foreground, Marshal.ReadInt32(data, 12)))
            return new IntPtr(1);
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    // Decide once, on the initial physical down. A repeat must never submit
    // a draft, even if a modifier was released while the key stayed down.
    internal sealed class PressFilter
    {
        private const int KeyDown = 0x100, KeyUp = 0x101, SysKeyDown = 0x104, SysKeyUp = 0x105;
        private const int Injected = 0x12, AltDown = 0x20;
        internal readonly Keys Key;
        private readonly IntPtr target;
        private readonly Func<Keys, bool> down;
        private Action<int> plainPress, controlPress;
        private bool held, consumed;
        private int? captured;

        internal bool Captured(int time)
        {
            // Some input paths can deliver both events for the same down.
            return captured.HasValue && unchecked(time - captured.Value) == 0;
        }

        internal PressFilter(IntPtr target, Keys key, Func<Keys, bool> down, Action<int> onPress = null)
        {
            this.target = target;
            Key = key;
            this.down = down;
            plainPress = onPress;
            held = down(key);
        }

        // Space and Ctrl+Space share one physical down/up cycle. Keep it
        // intact as pausing or resuming removes or restores the plain action.
        internal bool HasBindings { get { return plainPress != null || controlPress != null; } }

        internal bool TryBind(IntPtr window, bool control, Action<int> action)
        {
            if (window != target || action == null || (control ? controlPress : plainPress) != null) return false;
            if (control) controlPress = action;
            else plainPress = action;
            return true;
        }

        internal void Unbind(bool control)
        {
            if (control) controlPress = null;
            else plainPress = null;
        }

        internal bool Handle(int message, int flags, IntPtr foreground, int time = 0)
        {
            if ((flags & Injected) != 0) return false;
            bool released = message == KeyUp || message == SysKeyUp;
            if (!released && message != KeyDown && message != SysKeyDown) return false;

            if (released || foreground != target)
            {
                bool suppress = released && consumed && foreground == target;
                held = !released;
                consumed = false;
                return suppress;
            }
            if (held) return consumed;
            held = true;
            // F10 can produce WM_SYSKEYDOWN without Alt.
            if ((flags & AltDown) != 0 || down(Keys.Menu) ||
                down(Keys.ShiftKey) || down(Keys.LWin) || down(Keys.RWin)) return false;
            Action<int> onPress = down(Keys.ControlKey) ? controlPress : plainPress;
            if (onPress == null) return false;
            try { onPress(time); }
            catch (InvalidOperationException) { return false; } // Desk closed before BeginInvoke.
            captured = time;
            consumed = true;
            return true;
        }
    }

    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string name);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int kind, HookProc procedure, IntPtr module, uint thread);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr handle, int code, IntPtr message, IntPtr data);
}
