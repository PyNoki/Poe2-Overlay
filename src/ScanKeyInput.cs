using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// The desk receives keyboard packets only while game shortcuts are active.
// Leave normal keyboard delivery intact. Keep only modifiers and the C key latch.
internal sealed class ScanKeyInput
{
    private const uint InputSink = 0x100, Remove = 1, ReadInput = 0x10000003, Keyboard = 1;
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf(typeof(InputHeader));
    private static readonly uint PacketSize = (uint)Marshal.SizeOf(typeof(KeyboardPacket));
    private IntPtr game;
    private PacketFilter filter;
    private bool registered;

    internal bool Start(IntPtr receiver, IntPtr game, Keys scanFunction)
    {
        Stop();
        if (receiver == IntPtr.Zero || game == IntPtr.Zero || GameWindows.Foreground != game ||
            !OverlayShortcuts.FunctionKeys.Contains(scanFunction)) return false;
        if (!Register(receiver, InputSink)) return false;
        registered = true;
        this.game = game;
        filter = new PacketFilter(scanFunction);
        return true;
    }

    internal void Stop()
    {
        game = IntPtr.Zero;
        filter = null;
        if (registered && Register(IntPtr.Zero, Remove)) registered = false;
    }

    private static bool Register(IntPtr target, uint flags)
    {
        // Generic Desktop / Keyboard. Removal requires a null target.
        var device = new InputDevice { UsagePage = 1, Usage = 6, Flags = flags, Target = target };
        if (RegisterRawInputDevices(ref device, 1, (uint)Marshal.SizeOf(typeof(InputDevice)))) return true;
        int error = Marshal.GetLastWin32Error();
        DebugLog.Write("Shortcuts", (flags == Remove ? "Could not unregister scan key backup." :
            "Scan key backup unavailable.") + " Windows error " + error + ".");
        return false;
    }

    internal void Receive(IntPtr rawInput, int messageTime, Action<bool, Keys, int> onKey, Action onCopy = null)
    {
        if (filter == null || rawInput == IntPtr.Zero) return;
        if (GameWindows.Foreground != game)
        {
            filter.Reset();
            return;
        }
        uint size = PacketSize;
        KeyboardPacket packet;
        uint read = GetRawInputData(rawInput, ReadInput, out packet, ref size, HeaderSize);
        if (read < HeaderSize + 16 || read > PacketSize ||
            packet.Header.Type != Keyboard || packet.Header.Size != read) return;
        filter.Receive((Keys)packet.VirtualKey, packet.MakeCode, packet.Flags, messageTime, onKey, onCopy);
    }

    internal sealed class PacketFilter
    {
        // Two bits per modifier so releasing one side leaves the other held.
        private const int Control = 1, Alt = 4, Shift = 16, Win = 64;
        private readonly Keys function;
        private int held;
        private bool copyHeld;

        internal PacketFilter(Keys scanFunction)
        {
            function = OverlayShortcuts.FunctionKeys.Contains(scanFunction) ? scanFunction : Keys.None;
        }

        internal void Reset() { held = 0; copyHeld = false; }

        internal void Receive(Keys key, ushort makeCode, ushort flags, int messageTime,
            Action<bool, Keys, int> onKey, Action onCopy = null)
        {
            // Ignore keyboard overruns and E1 sequences such as Pause.
            if (makeCode == 0xff || (flags & 4) != 0) return;
            bool released = (flags & 1) != 0, extended = (flags & 2) != 0;
            if (key == Keys.C)
            {
                if (function == Keys.None || (flags & ~1) != 0) return;
                // Repeats cannot become a fresh copy when Ctrl or verification comes on mid-press.
                bool first = !released && !copyHeld;
                copyHeld = !released;
                if (first && onCopy != null && held != 0 && (held & ~(3 * Control)) == 0) onCopy();
                return;
            }
            if (key == function && function != Keys.None)
            {
                Keys modifiers = Keys.None;
                if ((held & (3 * Control)) != 0) modifiers |= Keys.Control;
                if ((held & (3 * Alt)) != 0) modifiers |= Keys.Alt;
                if ((held & (3 * Shift)) != 0) modifiers |= Keys.Shift;
                if ((held & (3 * Win)) != 0) modifiers |= Keys.LWin;
                onKey(released, modifiers, messageTime);
                return;
            }
            int bit;
            switch (key)
            {
                case Keys.ControlKey: bit = extended ? Control << 1 : Control; break;
                case Keys.LControlKey: bit = Control; break;
                case Keys.RControlKey: bit = Control << 1; break;
                case Keys.Menu: bit = extended ? Alt << 1 : Alt; break;
                case Keys.LMenu: bit = Alt; break;
                case Keys.RMenu: bit = Alt << 1; break;
                case Keys.ShiftKey: bit = makeCode == 0x36 ? Shift << 1 : Shift; break;
                case Keys.LShiftKey: bit = Shift; break;
                case Keys.RShiftKey: bit = Shift << 1; break;
                case Keys.LWin: bit = Win; break;
                case Keys.RWin: bit = Win << 1; break;
                default: return;
            }
            if (released) held &= ~bit;
            else held |= bit;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InputDevice
    {
        public ushort UsagePage, Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InputHeader
    {
        public uint Type, Size;
        public IntPtr Device, Parameter;
    }

    // The x64 RAWINPUT union may include padding beyond RAWKEYBOARD.
    [StructLayout(LayoutKind.Sequential, Size = 48)]
    private struct KeyboardPacket
    {
        public InputHeader Header;
        public ushort MakeCode, Flags, Reserved, VirtualKey;
        public uint Message, ExtraInformation;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(ref InputDevice device, uint count, uint size);

    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(IntPtr input, uint command, out KeyboardPacket data,
        ref uint size, uint headerSize);
}
