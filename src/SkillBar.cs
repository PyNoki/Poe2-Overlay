using System;
using System.Drawing;

internal static class SkillBar
{
    internal const int BottomFourth = 3, UpperMiddle = 6, UpperRight = 7;

    // Slots are physical positions, independent of key bindings. Stay inside
    // the frame and above the key legend on the default keyboard/mouse HUD.
    internal static Rectangle Area(Size client, int slot)
    {
        if (slot < 0 || slot > UpperRight) throw new ArgumentOutOfRangeException("slot");
        double scale = client.Height / 1360.0;
        bool bottom = slot < 5;
        int fromRight = bottom ? 586 - 64 * slot : 457 - 64 * (slot - 5);
        int fromBottom = bottom ? 50 : 132;
        int size = (int)Math.Round(44 * scale);
        return new Rectangle(client.Width - (int)Math.Round(fromRight * scale) - size / 2,
            client.Height - (int)Math.Round(fromBottom * scale) - size / 2, size, size);
    }
}
