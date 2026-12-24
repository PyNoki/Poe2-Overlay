using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class SellerChatSubmit
{
    private const ushort Enter = 0x0D;
    private const ushort Backspace = 0x08;
    private const ushort LeftControl = 0xA2;
    private const ushort V = 0x56;
    private const ushort A = 0x41;
    private const ushort C = 0x43;
    private const int OpenChatMilliseconds = 70;
    private const int ControlLeadMilliseconds = 15;
    private const int ReleaseTimeoutMilliseconds = 1000;
    private static readonly int[] HeldKeys = { Enter, Backspace, A, V, 0x11, 0x10, 0x12, 0x1B, 0x5B, 0x5C };
    private static readonly int[] CopyConflicts = { C, (int)Keys.ShiftKey, (int)Keys.Menu,
        (int)Keys.LWin, (int)Keys.RWin, (int)Keys.RControlKey };
    private static readonly int InputSize = Marshal.SizeOf(typeof(Input));

    internal static async Task<string> PasteDraftAsync(string text, Func<bool> targetStillFocused)
    {
        if (!TradeChatSettings.IsSingleLine(text))
            return "Enter a single chat line before pasting.";

        IntPtr window = GetForegroundWindow();
        string releaseFailure = await WaitForReleaseAsync(window, targetStillFocused);
        if (releaseFailure != null)
            return releaseFailure;
        IntPtr layout = WindowKeyboardLayout(window);
        if (layout == IntPtr.Zero)
            return "Poe2 Overlay could not identify the PoE2 keyboard layout.";

        uint enter = MapVirtualKeyEx(Enter, 4, layout); // MAPVK_VK_TO_VSC_EX
        uint control = MapVirtualKeyEx(LeftControl, 4, layout);
        uint paste = MapVirtualKeyEx(V, 4, layout);
        uint select = MapVirtualKeyEx(A, 4, layout);
        uint clear = MapVirtualKeyEx(Backspace, 4, layout);
        if (enter == 0 || control == 0 || paste == 0 || select == 0 || clear == 0)
            return "Poe2 Overlay could not map the keys for PoE2 chat.";

        // Publish the entire line before opening chat, including the one
        // trade prefix for a listing. Never paste a previous clipboard value.
        if (!IsFocused(window, targetStillFocused))
            return "Focus PoE2, then retry.";
        uint sequence;
        try
        {
            Clipboard.SetDataObject(text, true, 3, 15);
            sequence = GetClipboardSequenceNumber();
            if (sequence == 0 || !String.Equals(Clipboard.GetText(TextDataFormat.UnicodeText), text,
                StringComparison.Ordinal) || GetClipboardSequenceNumber() != sequence)
                return "The clipboard changed. Try again.";
        }
        catch (ExternalException)
        {
            return "The clipboard is busy. Try again.";
        }

        if (AnyKeyHeld() || !IsFocused(window, targetStillFocused) || !TapKey(enter))
            return "Could not open chat. Check PoE2 focus and try again.";

        await Task.Delay(OpenChatMilliseconds);
        // Remove the prefilled '$' or an old draft even if the editor doesn't
        // replace selected text on paste. Keep Ctrl down across each shortcut.
        if (!await ControlShortcutAsync(window, targetStillFocused, control, select, sequence)
            || !IsFocused(window, targetStillFocused) || !TapKey(clear))
            return "Could not clear chat. Close chat with Esc and retry.";
        if (!await ControlShortcutAsync(window, targetStillFocused, control, paste, sequence))
            return "Paste interrupted. Close chat with Esc and retry.";
        return null;
    }

    internal static async Task<bool> CopyItemAsync(IntPtr window, Func<bool> targetStillFocused, uint sequence)
    {
        if (sequence == 0 || !IsFocused(window, targetStillFocused))
            return false;
        IntPtr layout = WindowKeyboardLayout(window);
        if (layout == IntPtr.Zero)
            return false;
        uint control = MapVirtualKeyEx(LeftControl, 4, layout);
        uint copy = MapVirtualKeyEx(C, 4, layout);
        return control != 0 && copy != 0 &&
            await ControlShortcutAsync(window, targetStillFocused, control, copy, sequence, copyItem: true);
    }

    private static async Task<bool> ControlShortcutAsync(IntPtr window, Func<bool> focused,
        uint control, uint key, uint sequence, bool copyItem = false)
    {
        if (!IsFocused(window, focused) || GetClipboardSequenceNumber() != sequence ||
            (copyItem && (AnyKeyHeld(CopyConflicts) || (GetAsyncKeyState(LeftControl) & 0x8000) != 0)) ||
            !SendKey(control, false))
            return false;
        bool released;
        try
        {
            // PoE2 needs to see Ctrl before the letter, even when chat is busy.
            await Task.Delay(ControlLeadMilliseconds);
            if (!IsFocused(window, focused) || GetClipboardSequenceNumber() != sequence ||
                (copyItem && (AnyKeyHeld(CopyConflicts) || (GetAsyncKeyState(LeftControl) & 0x8000) == 0)) ||
                !TapKey(key))
                return false;
            await Task.Delay(ControlLeadMilliseconds);
        }
        finally
        {
            released = SendKey(control, true);
        }
        // Copy expects a fresh clipboard value. The slot reader checks it after the shortcut.
        return released && IsFocused(window, focused) && (copyItem || GetClipboardSequenceNumber() == sequence);
    }

    internal static async Task<string> PressEnterAsync(Func<bool> targetStillFocused)
    {
        IntPtr window = GetForegroundWindow();
        string releaseFailure = await WaitForReleaseAsync(window, targetStillFocused);
        if (releaseFailure != null)
            return releaseFailure;
        IntPtr layout = WindowKeyboardLayout(window);
        uint enter = layout == IntPtr.Zero ? 0 : MapVirtualKeyEx(Enter, 4, layout);
        if (enter == 0)
            return "Poe2 Overlay could not map Enter for PoE2.";
        return IsFocused(window, targetStillFocused) && !AnyKeyHeld() && TapKey(enter)
            ? null
            : "Windows could not press Enter. Check PoE2 chat before trying again.";
    }

    private static IntPtr WindowKeyboardLayout(IntPtr window)
    {
        uint thread = GetWindowThreadProcessId(window, IntPtr.Zero);
        return thread == 0 ? IntPtr.Zero : GetKeyboardLayout(thread);
    }

    private static async Task<string> WaitForReleaseAsync(IntPtr window, Func<bool> targetStillFocused)
    {
        var release = Stopwatch.StartNew();
        while (IsFocused(window, targetStillFocused))
        {
            // A plain trigger is already consumed. A modified shortcut must
            // release Ctrl and Alt before we send chat input.
            if (!AnyKeyHeld())
                return null;
            if (release.ElapsedMilliseconds >= ReleaseTimeoutMilliseconds)
                return "Release any held modifiers or editing keys, then try again.";
            await Task.Delay(8);
        }
        return "Focus PoE2, then retry.";
    }

    private static bool TapKey(uint scan)
    {
        var tap = new[] { ScanKey(scan, false), ScanKey(scan, true) };
        uint sent = Submit(tap);
        if (sent == 1)
            SendKey(scan, true);
        // Enter may submit on key-down. Never retry a queued key-down.
        return sent != 0;
    }

    private static bool SendKey(uint scan, bool released)
    {
        var input = new[] { ScanKey(scan, released) };
        return Submit(input) == 1 || (released && Submit(input) == 1);
    }

    private static uint Submit(Input[] inputs)
    {
        uint count = (uint)inputs.Length;
        uint sent = SendInput(count, inputs, InputSize);
        if (sent != count)
        {
            int error = Marshal.GetLastWin32Error();
            DebugLog.Write("Input", "Windows accepted " + sent + " of " + count + " requested key events." +
                (sent == 0 && error != 0 ? " Windows error " + error + "." : "") +
                " Check the Focus log for a permissions mismatch.");
        }
        return sent;
    }

    private static bool IsFocused(IntPtr window, Func<bool> targetStillFocused)
    {
        return window != IntPtr.Zero && targetStillFocused() && GetForegroundWindow() == window;
    }

    private static bool AnyKeyHeld(int[] keys = null)
    {
        foreach (int key in keys ?? HeldKeys)
        {
            if ((GetAsyncKeyState(key) & 0x8000) != 0)
                return true;
        }
        return false;
    }

    private static Input ScanKey(uint mappedScanCode, bool released)
    {
        uint flags = 0x8u | ((mappedScanCode & 0xFF00) == 0xE000 ? 1u : 0u);
        return new Input
        {
            Type = 1, // INPUT_KEYBOARD
            Data = new InputData
            {
                Keyboard = new KeyboardInput
                {
                    ScanCode = (ushort)(mappedScanCode & 0xFF),
                    Flags = flags | (released ? 2u : 0u),
                },
            },
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputData Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        // INPUT's union also includes MOUSEINPUT, which is larger than KEYBDINPUT.
        [FieldOffset(0)] public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X;
        public int Y;
        public uint Data;
        public uint Flags;
        public uint Time;
        public UIntPtr Extra;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr processId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetKeyboardLayout(uint thread);

    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyExW")]
    private static extern uint MapVirtualKeyEx(uint code, uint mapType, IntPtr layout);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, [In] Input[] inputs, int size);
}
