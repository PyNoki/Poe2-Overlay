using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class VendorDismissal : IDisposable
{
    private const int WhKeyboardLowLevel = 13;
    private const int WhMouseLowLevel = 14;
    private const int KeyboardInjected = 0x12;
    private const int MouseInjected = 0x03;
    private const int WmKeyDown = 0x0100;
    private const int WmSystemKeyDown = 0x0104;
    private const int WmLeftButtonDown = 0x0201;
    private const int WmRightButtonDown = 0x0204;
    private const int WmMiddleButtonDown = 0x0207;
    private const int WmMouseWheel = 0x020a;
    private const int WmXButtonDown = 0x020b;
    private const int WmMouseHorizontalWheel = 0x020e;
    private readonly Action<Keys> keyDown;
    private readonly Action<Point, bool> pointerAction;
    private readonly HookProc keyboardCallback;
    private readonly HookProc mouseCallback;
    private IntPtr keyboardHook;
    private IntPtr mouseHook;
    private bool disposed;
    internal bool Listening { get { return keyboardHook != IntPtr.Zero && mouseHook != IntPtr.Zero; } }

    public VendorDismissal(Action<Keys> keyDown, Action<Point, bool> pointerAction)
    {
        if (keyDown == null)
            throw new ArgumentNullException("keyDown");
        if (pointerAction == null)
            throw new ArgumentNullException("pointerAction");
        this.keyDown = keyDown;
        this.pointerAction = pointerAction;
        keyboardCallback = ObserveKeyboard;
        mouseCallback = ObserveMouse;
    }

    public static bool IsScreenshotShortcut(Keys key)
    {
        return key == Keys.Snapshot || key == Keys.S &&
            IsKeyDown(Keys.ShiftKey) && (IsKeyDown(Keys.LWin) || IsKeyDown(Keys.RWin));
    }

    internal static bool IsKeyDown(Keys key)
    {
        return (GetAsyncKeyState((int)key) & 0x8000) != 0;
    }

    public void Start()
    {
        if (disposed)
            return;
        IntPtr module = GetModuleHandle(null);
        if (keyboardHook == IntPtr.Zero)
        {
            keyboardHook = SetWindowsHookEx(WhKeyboardLowLevel, keyboardCallback, module, 0);
            if (keyboardHook == IntPtr.Zero)
                DebugLog.Write("Input", "Ctrl+C observation unavailable. Windows error " + Marshal.GetLastWin32Error() + ".");
        }
        if (mouseHook == IntPtr.Zero)
        {
            mouseHook = SetWindowsHookEx(WhMouseLowLevel, mouseCallback, module, 0);
            if (mouseHook == IntPtr.Zero)
                DebugLog.Write("Input", "Click and scroll dismissal unavailable. Windows error " + Marshal.GetLastWin32Error() + ".");
        }
    }

    public void Stop()
    {
        if (keyboardHook != IntPtr.Zero)
            UnhookWindowsHookEx(keyboardHook);
        if (mouseHook != IntPtr.Zero)
            UnhookWindowsHookEx(mouseHook);
        keyboardHook = IntPtr.Zero;
        mouseHook = IntPtr.Zero;
    }

    public void Dispose()
    {
        disposed = true;
        Stop();
    }

    private IntPtr ObserveKeyboard(int code, IntPtr message, IntPtr data)
    {
        int kind = message.ToInt32();
        if (code == 0 && keyboardHook != IntPtr.Zero && (kind == WmKeyDown || kind == WmSystemKeyDown) &&
            (Marshal.ReadInt32(data, 8) & KeyboardInjected) == 0)
        {
            try { keyDown((Keys)Marshal.ReadInt32(data, 0)); }
            catch (InvalidOperationException) { }
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private IntPtr ObserveMouse(int code, IntPtr message, IntPtr data)
    {
        int kind = message.ToInt32();
        if (code == 0 && mouseHook != IntPtr.Zero &&
            (kind == WmLeftButtonDown || kind == WmRightButtonDown || kind == WmMiddleButtonDown ||
             kind == WmXButtonDown || kind == WmMouseWheel || kind == WmMouseHorizontalWheel) &&
            (Marshal.ReadInt32(data, 12) & MouseInjected) == 0)
        {
            try { pointerAction(new Point(Marshal.ReadInt32(data, 0), Marshal.ReadInt32(data, 4)), kind == WmLeftButtonDown); }
            catch (InvalidOperationException) { }
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string fileName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int kind, HookProc callback, IntPtr module, uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
}
