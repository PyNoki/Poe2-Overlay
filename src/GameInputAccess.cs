using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// Diagnostic only. The caller must already have verified the PoE2 window.
internal static class GameInputAccess
{
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenQuery = 0x0008;
    private const int TokenElevation = 20;

    internal static bool? IsGameElevatedAboveOverlay(IntPtr verifiedWindow)
    {
        uint game;
        if (verifiedWindow == IntPtr.Zero || GetWindowThreadProcessId(verifiedWindow, out game) == 0 || game == 0)
            return null;
        bool? player = Elevated(game);
        bool? overlay = Elevated(GetCurrentProcessId());
        if (!player.HasValue || !overlay.HasValue) return null;
        return player.Value && !overlay.Value;
    }

    private static bool? Elevated(uint processId)
    {
        using (var process = OpenProcess(ProcessQueryLimitedInformation, false, processId))
        {
            if (process.IsInvalid) return null;
            SafeAccessTokenHandle token;
            bool opened = OpenProcessToken(process, TokenQuery, out token);
            using (token)
            {
                uint elevated, bytes;
                if (!opened || token.IsInvalid ||
                    !GetTokenInformation(token, TokenElevation, out elevated, sizeof(uint), out bytes) ||
                    bytes != sizeof(uint)) return null;
                return elevated != 0;
            }
        }
    }

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentProcessId();

    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inheritHandle, uint processId);

    [DllImport("advapi32.dll")]
    private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);

    [DllImport("advapi32.dll")]
    private static extern bool GetTokenInformation(SafeAccessTokenHandle token, int informationClass,
        out uint elevation, uint size, out uint returned);
}
