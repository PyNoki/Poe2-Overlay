using System;
using System.Drawing;

// Glory belongs to a skill, not the player. Compare the selected visible
// hotbar slot to its own lit appearance instead of guessing a numeric total.
internal static class GloryReader
{
    private const int Grid = 6;
    private const int Channels = Grid * Grid * 3;

    // Keep only 36 average colours in user settings. Never store a screenshot.
    private static byte[] Signature(Bitmap icon)
    {
        var values = new byte[Channels];
        int offset = 0;
        for (int y = 0; y < Grid; y++)
        for (int x = 0; x < Grid; x++)
        {
            int r = 0, g = 0, b = 0;
            for (int j = 0; j < 3; j++)
            for (int i = 0; i < 3; i++)
            {
                Color sample = icon.GetPixel((6 * x + 2 * i + 1) * icon.Width / (6 * Grid),
                    (6 * y + 2 * j + 1) * icon.Height / (6 * Grid));
                r += sample.R;
                g += sample.G;
                b += sample.B;
            }
            values[offset++] = (byte)(r / 9);
            values[offset++] = (byte)(g / 9);
            values[offset++] = (byte)(b / 9);
        }
        return values;
    }

    internal static string Learn(Bitmap icon)
    {
        byte[] values = Signature(icon);
        int low = 255, high = 0, lit = 0;
        for (int i = 0; i < Channels; i += 3)
        {
            int peak = Math.Max(values[i], Math.Max(values[i + 1], values[i + 2]));
            low = Math.Min(low, peak);
            high = Math.Max(high, peak);
            if (peak >= 90) lit++;
        }
        if (lit < 4 || high - low < 45) return null;
        return Convert.ToBase64String(values);
    }

    // 1 = matches ready, 0 = a dimmed version of the same icon,
    // -1 = untrained, obscured, or a different skill/weapon set.
    internal static int Read(Bitmap icon, string reference)
    {
        if (reference == null || reference.Length != Channels * 4 / 3) return -1;
        byte[] expected;
        try { expected = Convert.FromBase64String(reference); }
        catch (FormatException) { return -1; }
        if (expected.Length != Channels) return -1;
        byte[] actual = Signature(icon);
        int light = 0, baseline = 0, error = 0;
        for (int i = 0; i < Channels; i++)
        {
            light += actual[i];
            baseline += expected[i];
            error += Math.Abs(actual[i] - expected[i]);
        }
        if (baseline == 0 || light < baseline * .15) return -1;
        if (error <= Channels * 14 && light >= baseline * .88) return 1;
        if (light >= baseline) return -1;
        double brightness = light / (double)baseline;
        double difference = 0;
        for (int i = 0; i < Channels; i++)
            difference += Math.Abs(actual[i] - expected[i] * brightness);
        return difference <= Channels * 12 ? 0 : -1;
    }
}
