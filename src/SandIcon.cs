using System.Drawing;
using System.Drawing.Imaging;

internal static class SandIcon
{
    // Sample both the bright right edge and the gaps between curved streaks
    // on the left. The gold varies in brightness while the buff is active.
    // Coordinates use the same 1360px reference height as the infusion row.
    private static readonly int[,] Signature =
    {
        { 12, -5, 233, 228, 202 }, { -16,  0,  43,  36,  28 }, { 14,   0, 235, 228, 208 },
        { -6,-20, 178, 157, 119 }, { -15,  9,  20,  14,   2 }, { 15,  20,  51,  32,  19 },
        {  0,  0, 155, 121,  67 }, {  -8,-14,  62,  44,  22 }, {  2,   5, 211, 183, 126 },
        { 17,-18, 109,  90,  59 }, {  17,  6, 196, 175, 138 }, {-16,  -7,  24,  13,  12 },
        { 14, -9, 231, 229, 214 }, {  16, 11, 168, 140, 111 }, {-17,  21,  17,  15,   9 },
        {  9, -6, 230, 218, 169 }, {  -3,  9, 168, 142, 106 }, { -4,  16,  90,  68,  43 },
        { -2,-20, 192, 170, 126 }, {  -2,-12, 111,  83,  47 }
    };

    internal static Point Find(BitmapData pixels, double scale)
    {
        return InfusionReader.FindIcon(pixels, scale, Signature);
    }
}
