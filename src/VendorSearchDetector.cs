using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading.Tasks;

internal sealed class VendorPanel
{
    public readonly Rectangle SearchField;
    public readonly Rectangle ItemGrid;
    public readonly int GridRows;

    public VendorPanel(Rectangle searchField, Rectangle itemGrid, int gridRows)
    {
        SearchField = searchField;
        ItemGrid = itemGrid;
        GridRows = gridRows;
    }
}

internal static class VendorSearchDetector
{
    // At the reference UI size, the title is 115 px wide and the search field
    // is centered 675 px below it. Scale from the title, independently of aspect ratio.
    private const double ReferenceTitleWidth = 115;
    private const double ReferenceTitleSuffixWidth = 72;
    private const double SearchOffset = 675;
    private const double SearchHalfWidth = 141;

    public static async Task<VendorPanel> FindAsync(Bitmap frame)
    {
        if (frame.Width < 480 || frame.Height < 360)
            return null;

        var headingArea = new Rectangle(0, 0, frame.Width * 3 / 5, frame.Height / 3);
        VendorOcrLine[] headings = await ReadRegionAsync(frame, headingArea).ConfigureAwait(false);
        VendorPanel shop = await FindMerchantShopAsync(frame, headings).ConfigureAwait(false);
        if (shop != null)
            return shop;

        foreach (VendorOcrLine heading in headings)
        {
            Rectangle title;
            bool partial;
            if (!TryGetTitle(heading, out title, out partial))
                continue;

            int centerX = title.Left + title.Width / 2;
            int centerY = title.Top + title.Height / 2;
            double scale = title.Width / ReferenceTitleWidth;
            int targetY = centerY + Scale(SearchOffset, scale);
            int width = Scale(SearchHalfWidth * 2, scale);
            int halfHeight = Scale(91, scale);
            var searchArea = Rectangle.Intersect(new Rectangle(0, 0, frame.Width, frame.Height),
                new Rectangle(centerX - width / 2 - Scale(24, scale), targetY - halfHeight,
                    width + Scale(48, scale), halfHeight * 2));
            if (searchArea.Width < width || searchArea.Height < Scale(30, scale))
                continue;

            Rectangle? frameMatch = FindFrame(frame, searchArea, centerX, targetY, scale);
            if (frameMatch.HasValue)
                return BuyOrSellPanel(frameMatch.Value);
            if (partial)
                continue;

            VendorOcrLine[] searchLines = await ReadRegionAsync(frame, searchArea).ConfigureAwait(false);
            foreach (VendorOcrLine line in searchLines)
            {
                string text = Normalize(line.Text);
                if (text.Contains("keywordshere") || text.Contains("keywordhere") || text == "searchitems")
                {
                    int lineCenterX = line.Bounds.Left + line.Bounds.Width / 2;
                    if (Math.Abs(lineCenterX - centerX) <= Scale(88, scale))
                    {
                        int y = line.Bounds.Top + line.Bounds.Height / 2 - Scale(23, scale);
                        Rectangle field = Rectangle.Intersect(new Rectangle(0, 0, frame.Width, frame.Height),
                            new Rectangle(centerX - width / 2, y, width, Scale(46, scale)));
                        return BuyOrSellPanel(field);
                    }
                }
            }
        }
        // The lettering on the gold plaque is sometimes unreadable. The
        // confirmed 12x11 shop grid also gives the location of its search box.
        var vendor = await RitualGrid.FindVendorAsync(frame).ConfigureAwait(false);
        if (vendor == null) return null;
        var grid = vendor.Bounds;
        double pitch = grid.Width / 12.0;
        int half = (int)Math.Round(2.67 * pitch);
        int cx = grid.Left + grid.Width / 2;
        var fieldBounds = Rectangle.FromLTRB(cx - half, grid.Bottom + (int)Math.Round(.16 * pitch),
            cx + half, grid.Bottom + (int)Math.Round(.96 * pitch));
        if (!new Rectangle(Point.Empty, frame.Size).Contains(fieldBounds)) return null;
        return new VendorPanel(fieldBounds, grid, vendor.RowCount);
    }

    private static VendorPanel BuyOrSellPanel(Rectangle searchField)
    {
        const int referenceSearchWidth = 282;
        const int referenceGridWidth = 635;
        const int referenceGridHeight = 582;
        double scale = (double)searchField.Width / referenceSearchWidth;
        int width = Scale(referenceGridWidth, scale);
        int height = Scale(referenceGridHeight, scale);
        int bottom = searchField.Top - Scale(6, scale);
        Rectangle grid = searchField.Width < 80 ? Rectangle.Empty :
            new Rectangle(searchField.Left + (searchField.Width - width) / 2, bottom - height, width, height);
        return new VendorPanel(searchField, grid, 11);
    }

    private static async Task<VendorPanel> FindMerchantShopAsync(Bitmap frame, VendorOcrLine[] headings)
    {
        MerchantTabs tabs = await FindMerchantTabsAsync(frame, headings).ConfigureAwait(false);
        if (tabs == null)
            return null;

        Rectangle shopTab = tabs.Shop;
        double tabScale = shopTab.Width / 51.0;
        var labelArea = Rectangle.Intersect(new Rectangle(Point.Empty, frame.Size),
            new Rectangle(shopTab.Left + Scale(45, tabScale), shopTab.Top + Scale(740, tabScale),
                Scale(335, tabScale), Scale(530, tabScale)));
        VendorPanel panel = await FindMerchantFooterAsync(frame, labelArea, tabs).ConfigureAwait(false);
        if (panel != null)
            return panel;

        int bottomBand = frame.Height * 3 / 5;
        var fallbackArea = new Rectangle(0, bottomBand, frame.Width * 3 / 5, frame.Height - bottomBand);
        return await FindMerchantFooterAsync(frame, fallbackArea, tabs).ConfigureAwait(false);
    }

    private static async Task<VendorPanel> FindMerchantFooterAsync(Bitmap frame, Rectangle area, MerchantTabs tabs)
    {
        if (area.Width <= 0 || area.Height <= 0)
            return null;
        VendorOcrLine[] footer = await ReadRegionAsync(frame, area).ConfigureAwait(false);
        foreach (Rectangle label in HighlightLabels(footer))
        {
            double tabScale = tabs.Shop.Width / 51.0;
            if (label.Left < tabs.Shop.Left - Scale(20, tabScale) ||
                label.Left > tabs.Shop.Left + Scale(280, tabScale))
                continue;
            Rectangle? search = FindMerchantSearchField(frame, label, tabs.IdentifiedRemoveOnly);
            if (!search.HasValue)
                continue;

            Rectangle field = search.Value;
            double scale = field.Width / 300.0;
            int size = Scale(795, scale);
            int bottom = field.Top - Scale(111, scale);
            var grid = new Rectangle(field.Right - size, bottom - size, size, size);
            return new VendorPanel(field, grid, 12);
        }
        return null;
    }

    private sealed class MerchantTabs
    {
        public readonly Rectangle Shop;
        public readonly bool IdentifiedRemoveOnly;

        public MerchantTabs(Rectangle shop, bool identifiedRemoveOnly)
        {
            Shop = shop;
            IdentifiedRemoveOnly = identifiedRemoveOnly;
        }
    }

    private static async Task<MerchantTabs> FindMerchantTabsAsync(Bitmap frame, VendorOcrLine[] headings)
    {
        VendorOcrWord[] words = headings.SelectMany(line => line.Words).ToArray();
        foreach (VendorOcrWord shop in words.Where(word => Normalize(word.Text) == "shop" && word.Bounds.Width >= 18).Take(4))
        {
            MerchantTabs pair = MatchMerchantTabs(headings, shop.Bounds);
            if (pair != null && pair.IdentifiedRemoveOnly)
                return pair;

            // Whole-window OCR can drop the Earnings tab when it shares a line
            // with the rest of the scene. Retry with both tabs isolated together.
            Rectangle text = shop.Bounds;
            double scale = text.Width / 51.0;
            var tabArea = Rectangle.Intersect(new Rectangle(Point.Empty, frame.Size),
                new Rectangle(text.Left - Scale(14, scale), text.Top - Scale(6, scale),
                    Scale(391, scale), Scale(43, scale)));
            if (tabArea.Width <= 0 || tabArea.Height <= 0)
                continue;
            VendorOcrLine[] nearTabs = await ReadRegionAsync(frame, tabArea).ConfigureAwait(false);
            MerchantTabs nearPair = MatchMerchantTabs(nearTabs, text);
            if (nearPair != null || pair != null)
                return nearPair ?? pair;
        }
        return null;
    }

    private static MerchantTabs MatchMerchantTabs(VendorOcrLine[] lines, Rectangle shop)
    {
        VendorOcrWord[] words = lines.SelectMany(line => line.Words).ToArray();
        foreach (VendorOcrWord word in words)
        {
            string text = Normalize(word.Text);
            if (text != "earnings" && !text.StartsWith("earningsremoveonl", StringComparison.Ordinal))
                continue;

            Rectangle earnings = word.Bounds;
            int gap = earnings.Left - shop.Right;
            if (gap < 0 || gap > shop.Width * 3 ||
                Math.Abs(earnings.Top - shop.Top) > shop.Height / 2)
                continue;

            bool removeOnly = text.StartsWith("earningsremoveonl", StringComparison.Ordinal) ||
                words.Any(other => Normalize(other.Text).StartsWith("removeonl", StringComparison.Ordinal) &&
                    other.Bounds.Left >= earnings.Right && other.Bounds.Left - earnings.Right <= shop.Width &&
                    Math.Abs(other.Bounds.Top - earnings.Top) <= shop.Height / 2);
            return new MerchantTabs(shop, removeOnly);
        }
        return null;
    }

    private static IEnumerable<Rectangle> HighlightLabels(VendorOcrLine[] lines)
    {
        VendorOcrWord[] words = lines.SelectMany(line => line.Words).ToArray();
        foreach (VendorOcrWord word in words)
        {
            string text = Normalize(word.Text);
            if (text == "highlightitems" && word.Bounds.Width >= 50)
                yield return word.Bounds;
            if (text != "highlight")
                continue;

            foreach (VendorOcrWord other in words)
            {
                if (Normalize(other.Text) != "items" || other.Bounds.Left < word.Bounds.Right ||
                    other.Bounds.Left - word.Bounds.Right > word.Bounds.Height ||
                    Math.Abs(other.Bounds.Top - word.Bounds.Top) > word.Bounds.Height / 2)
                    continue;

                Rectangle label = Rectangle.Union(word.Bounds, other.Bounds);
                if (label.Width >= 50)
                    yield return label;
            }
        }
    }

    private static Rectangle? FindMerchantSearchField(Bitmap frame, Rectangle label, bool allowEstimate)
    {
        // Manage Shop places a separate labeled input under a square 12-row item grid.
        // The caption remains visible when a filter fills the input.
        double scale = label.Width / 168.0;
        int left = label.Right + Scale(6, scale);
        int right = left + Scale(299, scale);
        int top = label.Top - Scale(8, scale);
        int bottom = top + Scale(36, scale);
        var estimate = Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
        if (!new Rectangle(Point.Empty, frame.Size).Contains(estimate))
            return null;

        int start = left + Scale(24, scale);
        int end = right - Scale(24, scale);
        int measuredTop = FindMerchantRule(frame, top, Scale(8, scale), start, end, true);
        int measuredBottom = FindMerchantRule(frame, bottom, Scale(8, scale), start, end, true);
        if (measuredTop < 0 || measuredBottom - measuredTop < Scale(25, scale) ||
            measuredBottom - measuredTop > Scale(48, scale))
            return allowEstimate ? (Rectangle?)estimate : null;

        start = measuredTop + Scale(5, scale);
        end = measuredBottom - Scale(5, scale);
        int measuredLeft = FindMerchantRule(frame, left, Scale(15, scale), start, end, false);
        int measuredRight = FindMerchantRule(frame, right, Scale(30, scale), start, end, false);
        if (measuredLeft >= 0 && measuredRight - measuredLeft >= Scale(255, scale))
            return Rectangle.FromLTRB(measuredLeft, measuredTop, measuredRight + 1, measuredBottom + 1);
        return allowEstimate ? Rectangle.FromLTRB(left, measuredTop, right + 1, measuredBottom + 1) : (Rectangle?)null;
    }

    private static int FindMerchantRule(Bitmap frame, int expected, int radius, int start, int end, bool horizontal)
    {
        int limit = horizontal ? frame.Height : frame.Width;
        int best = -1;
        int bestCount = 10;
        for (int position = Math.Max(0, expected - radius); position <= Math.Min(limit - 1, expected + radius); position++)
        {
            int count = 0;
            for (int sample = 0; sample < 17; sample++)
            {
                int along = start + (end - start) * sample / 16;
                Color pixel = horizontal ? frame.GetPixel(along, position) : frame.GetPixel(position, along);
                if (pixel.R >= 64 && pixel.G >= 44 && pixel.R - pixel.G >= 13 && pixel.G - pixel.B >= 12)
                    count++;
            }
            if (count > bestCount ||
                count == bestCount && best >= 0 && Math.Abs(position - expected) < Math.Abs(best - expected))
            {
                best = position;
                bestCount = count;
            }
        }
        return best;
    }

    private static bool TryGetTitle(VendorOcrLine heading, out Rectangle title, out bool partial)
    {
        title = heading.Bounds;
        string text = Normalize(heading.Text);
        partial = text != "buyorsell";
        if (!partial)
            return title.Width >= 36;

        // At smaller sizes the plaque decoration can be read as part of the
        // first word, or the first word can be missed. The last two words are
        // enough to locate the frame, which is required for these matches.
        if (text != "orsell" && (text.Length > 12 || !text.EndsWith("buyorsell", StringComparison.Ordinal)))
            return false;

        int end = heading.Words.Length - 1;
        if (end < 0)
            return false;
        Rectangle suffix = heading.Words[end].Bounds;
        if (Normalize(heading.Words[end].Text) != "orsell")
        {
            if (end < 1 || Normalize(heading.Words[end].Text) != "sell" ||
                Normalize(heading.Words[end - 1].Text) != "or")
                return false;
            suffix = Rectangle.Union(suffix, heading.Words[end - 1].Bounds);
        }
        int width = Scale(ReferenceTitleWidth, suffix.Width / ReferenceTitleSuffixWidth);
        title = new Rectangle(suffix.Right - width, suffix.Top, width, suffix.Height);
        return width >= 36;
    }

    private static async Task<VendorOcrLine[]> ReadRegionAsync(Bitmap frame, Rectangle area)
    {
        // Make small UI text easier to read while keeping wide-monitor crops bounded.
        double scale = Math.Min(2500.0 / area.Width, Math.Max(1.0, 1100.0 / frame.Height));
        int width = Math.Max(1, Scale(area.Width, scale));
        int height = Math.Max(1, Scale(area.Height, scale));
        using (var copy = new Bitmap(width, height, PixelFormat.Format24bppRgb))
        {
            using (Graphics graphics = Graphics.FromImage(copy))
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(frame, new Rectangle(0, 0, width, height), area, GraphicsUnit.Pixel);
            }

            VendorOcrLine[] lines = await VendorOcr.ReadAsync(copy).ConfigureAwait(false);
            double xScale = (double)area.Width / width;
            double yScale = (double)area.Height / height;
            return lines.Select(line =>
                new VendorOcrLine(line.Text, Translate(line.Bounds, area.Location, xScale, yScale),
                    line.Words.Select(word => new VendorOcrWord(word.Text,
                        Translate(word.Bounds, area.Location, xScale, yScale))).ToArray())).ToArray();
        }
    }

    private static Rectangle Translate(Rectangle rect, Point offset, double xScale, double yScale)
    {
        return Rectangle.FromLTRB(offset.X + Scale(rect.Left, xScale), offset.Y + Scale(rect.Top, yScale),
            offset.X + Scale(rect.Right, xScale), offset.Y + Scale(rect.Bottom, yScale));
    }

    private static Rectangle? FindFrame(Bitmap frame, Rectangle area, int x, int expectedY, double scale)
    {
        // The inner horizontal rules and the magnifier/clear icons are still
        // visible when a filter replaces the placeholder text.
        int left = x - Scale(107, scale);
        int span = Scale(214, scale);
        int inset = Math.Max(2, Scale(4, scale));
        var brightness = new int[area.Height];
        var brightSamples = new int[area.Height];
        for (int row = 0; row < area.Height; row++)
        {
            int sum = 0;
            for (int sample = 0; sample < 15; sample++)
            {
                int light = Luminance(frame.GetPixel(left + span * sample / 14, area.Top + row));
                sum += light;
                if (light >= 23)
                    brightSamples[row]++;
            }
            brightness[row] = sum / 15;
        }

        int minGap = Math.Max(3, Scale(26, scale));
        int maxGap = Math.Max(minGap, Scale(38, scale));
        Rectangle? best = null;
        double bestScore = 0;
        for (int top = 0; top + minGap < area.Height; top++)
        {
            if (brightSamples[top] < 12 || brightness[top] < 27 || brightness[top + inset] > 39 ||
                brightness[top] - brightness[top + inset] < 14)
                continue;

            for (int bottom = top + minGap; bottom <= top + maxGap && bottom < area.Height; bottom++)
            {
                if (brightSamples[bottom] < 11 || brightness[bottom] < 24 || brightness[bottom - inset] > 39 ||
                    brightness[bottom] - brightness[bottom - inset] < 12)
                    continue;

                int y = area.Top + (top + bottom) / 2;
                double score = brightness[top] - brightness[top + inset] +
                    brightness[bottom] - brightness[bottom - inset] -
                    Math.Abs(bottom - top - 31 * scale) * 1.8 -
                    Math.Abs(y - expectedY) * 0.18;
                if (score <= bestScore || !HasSearchIcon(frame, x - Scale(124, scale), y, scale) ||
                    !HasSearchIcon(frame, x + Scale(116, scale), y, scale))
                    continue;

                bestScore = score;
                best = new Rectangle(x - Scale(SearchHalfWidth, scale), area.Top + top - Scale(7, scale),
                    Scale(SearchHalfWidth * 2, scale), bottom - top + Scale(15, scale));
            }
        }
        return best;
    }

    private static bool HasSearchIcon(Bitmap frame, int x, int y, double scale)
    {
        int bright = 0;
        int dark = 0;
        int radius = Math.Max(3, Scale(8, scale));
        int step = Math.Max(1, Scale(1.2, scale));
        for (int row = Math.Max(0, y - radius); row <= Math.Min(frame.Height - 1, y + radius); row += step)
        {
            for (int column = Math.Max(0, x - radius); column <= Math.Min(frame.Width - 1, x + radius); column += step)
            {
                int light = Luminance(frame.GetPixel(column, row));
                if (light >= 63)
                    bright++;
                else if (light <= 34)
                    dark++;
            }
        }
        return bright >= 6 && dark >= 6;
    }

    private static int Luminance(Color color)
    {
        return (color.R + color.G + color.B) / 3;
    }

    private static int Scale(double value, double scale)
    {
        return (int)Math.Round(value * scale);
    }

    private static string Normalize(string text)
    {
        return new string(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    }
}
