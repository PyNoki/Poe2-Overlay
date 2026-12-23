using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

// Locate the 12 by 10 reward grid in the captured area. Matching the Tribute
// header as well as the grid avoids confusing Ritual with a vendor or the stash.
internal sealed class RitualGrid
{
    private const int Columns = 12, RitualRows = 10, VendorRows = 11;
    public Rectangle Bounds;
    public Rectangle[] Items;
    public bool RerollAvailable;
    public bool IsVendor;
    public int RowCount { get { return IsVendor ? VendorRows : RitualRows; } }

    public static Task<RitualGrid> FindVendorAsync(Bitmap capture)
    {
        if (capture == null) throw new ArgumentNullException("capture");
        return Task.Run(delegate
        {
            if (capture.Width < 240 || capture.Height < 260) return null;
            var frame = new Frame(capture, VendorRows);
            Rectangle bounds = frame.FindVendor();
            if (bounds.IsEmpty) return null;
            return new RitualGrid { IsVendor = true, Bounds = bounds, Items = frame.FindItems(bounds) };
        });
    }

    public static RitualGrid Find(Bitmap capture)
    {
        if (capture == null)
            throw new ArgumentNullException("capture");
        if (capture.Width < 240 || capture.Height < 232)
            return null;
        var frame = new Frame(capture);
        Rectangle bounds = frame.FindPanel();
        if (bounds.IsEmpty)
            return null;
        return new RitualGrid { Bounds = bounds, Items = frame.FindItems(bounds), RerollAvailable = frame.RerollAvailable };
    }

    // The tooltip can cover Tribute during a copy. Use the already located board
    // and accept only the green highlight under the cursor, in game coordinates.
    internal static Rectangle HoveredItem(Bitmap patch, Rectangle bounds, Point pointer)
    {
        if (patch == null || patch.Size != bounds.Size || !bounds.Contains(pointer) ||
            bounds.Width < 16 * Columns || bounds.Height < 16 * RitualRows)
            return Rectangle.Empty;
        Rectangle item = new Frame(patch).HoveredItem();
        if (item.IsEmpty) return Rectangle.Empty;
        item.Offset(bounds.Location);
        return item.Contains(pointer) ? item : Rectangle.Empty;
    }

    private sealed class Frame
    {
        private readonly byte[] rgb;
        public bool RerollAvailable { get; private set; }
        private readonly int width, height, stride, Rows;

        public Frame(Bitmap image, int rows = RitualRows)
        {
            Rows = rows;
            width = image.Width;
            height = image.Height;
            Rectangle area = new Rectangle(0, 0, width, height);
            var bits = image.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                stride = Math.Abs(bits.Stride);
                rgb = new byte[stride * height];
                if (bits.Stride > 0)
                    Marshal.Copy(bits.Scan0, rgb, 0, rgb.Length);
                else
                    for (int y = 0; y < height; y++)
                        Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), rgb, y * stride, stride);
            }
            finally { image.UnlockBits(bits); }
        }

        // A centered gold title plate sits above the vendor, with a narrow
        // dark search field below it. Pair both anchors to estimate scale
        // before fitting all twelve columns and eleven rows of bronze seams.
        public Rectangle FindVendor()
        {
            int min = Math.Max(20, height / 32), gap = min / 2;
            // A floating vendor can be below the midpoint. Only stop when
            // there is no room for its eleven rows and search field.
            for (int y = 0; y < height - 12 * 19; y += Math.Max(2, min / 9))
            {
                int start = -1, last = -1, gold = 0;
                for (int x = 0, p = y * stride; x < width; x++, p += 3)
                {
                    if (rgb[p + 2] > 181 && rgb[p + 1] > 129 && rgb[p + 1] > rgb[p] + 23)
                    {
                        if (start < 0) start = x;
                        last = x;
                        gold++;
                    }
                    if (start < 0 || x - last < gap) continue;
                    int span = last - start + 1, center = (start + last) / 2;
                    if (span > min * 2 && span < width / 2 && gold > span * .62)
                    {
                        Rectangle grid = FromVendorTitle(center, y, span);
                        if (!grid.IsEmpty) return grid;
                    }
                    start = -1;
                    gold = 0;
                }
            }
            return Rectangle.Empty;
        }

        private Rectangle FromVendorTitle(int cx, int cy, int span)
        {
            int step = Math.Max(1, span / 70);
            for (int y = Math.Min(height - 1, cy + 5 * span); y > cy + span * 3; y -= step)
            {
                double pitch = (y - cy) / 12.85;
                if (pitch < 19 || cx < 5.8 * pitch || width - cx < 5.8 * pitch) continue;
                int p = y * stride + 3 * cx + 2;
                if (rgb[p] > 20) continue;
                int left = cx, right = cx;
                while (left > cx - 3.1 * pitch && rgb[p - 3 * (cx - left)] <= 20) left--;
                if (left > cx - 2.25 * pitch) continue;
                while (right < cx + 3.1 * pitch && rgb[p + 3 * (right - cx)] <= 20) right++;
                if (right < cx + 2.25 * pitch || right - left < 4.95 * pitch || right - left > 5.55 * pitch)
                    continue;
                int x0 = (int)Math.Round((left + right) / 2.0 - 6 * pitch);
                int y0 = (int)Math.Round(cy + 1.3 * pitch);
                Rectangle bounds = FitGrid(x0, y0, pitch, false);
                if (!bounds.IsEmpty && VendorFrame(bounds)) return bounds;
            }
            return Rectangle.Empty;
        }

        // An offset subset of a Ritual or stash grid can also fit the seam
        // profile. Require the plaque above the fitted board and the thin
        // bronze rule below the search box, away from any typed characters.
        private bool VendorFrame(Rectangle bounds)
        {
            int center = bounds.Left + bounds.Width / 2;
            double pitch = bounds.Width / 12.0;
            if (bounds.Top < pitch * 1.6 || height - bounds.Bottom < pitch * .85) return false;
            int gold = 0;
            for (int i = -13; i <= 13; i++)
            {
                int x = center + (int)Math.Round(i * pitch / 10);
                for (int j = 11; j <= 15; j++)
                {
                    int p = (bounds.Top - (int)Math.Round(pitch * j / 10)) * stride + x * 3;
                    if (rgb[p + 2] > 180 && rgb[p + 1] > 130 && rgb[p + 1] > rgb[p] + 20) gold++;
                }
            }
            if (gold < 55) return false;
            for (int y = bounds.Bottom + (int)(pitch * .74); y < height && y <= bounds.Bottom + pitch * .97; y++)
            {
                int rule = 0;
                for (int i = -23; i <= 23; i++)
                {
                    int p = y * stride + 3 * (center + (int)Math.Round(i * pitch / 10));
                    if (rgb[p + 2] > 24 && rgb[p + 2] > rgb[p] + 7) rule++;
                }
                if (rule >= 38) return true;
            }
            return false;
        }

        public Rectangle FindPanel()
        {
            // The amount is centered in a long black recess, with a dark run
            // either side of the symbol and lettering. Infer scale from this
            // recess before fitting the actual grid seams independently.
            int[] runs = new int[width / 12 + 1];
            int[] ends = new int[runs.Length];
            for (int y = 2; y < height - 200; y += 4)
            {
                int n = 0;
                int start = -1;
                for (int x = 0, p = y * stride; x < width; x++, p += 3)
                {
                    if (rgb[p + 2] <= 14 && rgb[p + 1] <= 14 && rgb[p] <= 14)
                    {
                        if (start < 0)
                            start = x;
                    }
                    else if (start >= 0)
                    {
                        if (x - start >= 12)
                        {
                            runs[n] = start;
                            ends[n++] = x;
                        }
                        start = -1;
                    }
                }
                for (int i = 0; i < n; i++)
                    for (int j = i + 1; j < n; j++)
                    {
                        int a = runs[i], b = ends[j];
                        double pitch = (b - a) / 6.6;
                        if (a < pitch * 2.45 || b + pitch * 2.45 > width ||
                            height - y < 10.1 * pitch || ends[i] - a < .65 * pitch)
                            break;
                        if (pitch < Math.Max(19, height / 31.0) || b - runs[j] < .65 * pitch)
                            continue;
                        int margin = (int)Math.Round(.38 * pitch);
                        int top = y, bottom = y;
                        while (top > 0 && y - top < pitch && SideDark(a + margin, b - margin, top - 1)) top--;
                        while (bottom < height - 1 && bottom - y < pitch && SideDark(a + margin, b - margin, bottom + 1)) bottom++;
                        bool clipped = top == 0 && bottom < pitch;
                        double inside = (clipped ? .07 : .15) * pitch;
                        if (bottom - top < (clipped ? .30 : .81) * pitch || bottom - top > 1.1 * pitch ||
                            y - top < inside || bottom - y < inside)
                            continue;
                        int x0 = (int)Math.Round((a + b) * .5 - 6 * pitch);
                        int y0 = (int)Math.Round(clipped ? bottom + .30 * pitch : (top + bottom) * .5 + .78 * pitch);
                        if ((!clipped && y0 < 1.3 * pitch) || x0 < -.2 * pitch || x0 + 11.8 * pitch >= width ||
                            y0 + 9.7 * pitch >= height || !TributeHeader(x0, y0, pitch))
                            continue;
                        Rectangle panel = FitGrid(x0, y0, pitch, clipped);
                        if (!panel.IsEmpty)
                            return panel;
                    }
            }
            return Rectangle.Empty;
        }

        private bool SideDark(int left, int right, int y)
        {
            return rgb[y * stride + left * 3 + 2] < 22 && rgb[y * stride + right * 3 + 2] < 22;
        }

        private Rectangle FitGrid(int x0, int y0, double pitch, bool clipped)
        {
            int[] vertical = new int[width], horizontal = new int[height];
            int left = Math.Max(3, x0), right = Math.Min(width - 3, x0 + (int)(12 * pitch));
            int bottom = Math.Min(height - 3, y0 + (int)(Rows * pitch));
            // The thin bronze seams are visible under both empty and filled cells.
            for (int y = y0; y < bottom; y++)
            {
                int p = y * stride + 3 * left + 2;
                for (int x = left; x < right; x++, p += 3)
                {
                    int red = rgb[p], green = rgb[p - 1];
                    if (red < 12 || red > 125 || green > red + 2 || green * 2 < red || rgb[p - 2] > green + 17)
                        continue;
                    if (rgb[p - 9] < red - 7 && rgb[p + 9] < red - 4)
                        vertical[x]++;
                    if (rgb[p - 3 * stride] < red - 7 && rgb[p + 3 * stride] < red - 4)
                        horizontal[y]++;
                }
            }
            int x1, y1, w, h;
            if (!BestRun(vertical, Columns, x0, pitch, clipped, out x1, out w) ||
                !BestRun(horizontal, Rows, y0, pitch, clipped, out y1, out h) || Math.Abs(w / 12.0 - h / (double)Rows) > 1.15)
                return Rectangle.Empty;
            return new Rectangle(x1, y1, w, h);
        }

        private bool BestRun(int[] profile, int count, int approx, double pitch, bool clipped, out int origin, out int extent)
        {
            double best = 0;
            origin = extent = 0;
            // The vertical offset follows the top and bottom edges of the
            // recess directly. Its width-derived horizontal offset has more drift.
            int margin = Rows == VendorRows ? (int)(.49 * pitch + 2) :
                count == Rows ? (int)(.03 * pitch + 1) : (int)(.10 * pitch + 2);
            int min = (int)(pitch * count) - 2 * margin;
            int max = (int)(pitch * count) + 2 * margin;
            for (int start = Math.Max(0, approx - margin); start <= approx + margin; start++)
                for (int length = min; length <= max && start + length <= profile.Length; length++)
                {
                    double strength = 0;
                    int hits = 0;
                    for (int i = 1; i < count; i++)
                    {
                        int c = start + (i * length + count / 2) / count - 1;
                        int peak = 2 * profile[c] + profile[c - 1] + profile[c + 1];
                        if (peak > 2.5 * pitch)
                            hits++;
                        strength += peak;
                    }
                    strength -= Math.Abs(length - pitch * count) * .5 * pitch;
                    if (hits >= (clipped ? count * 3 / 4 : count / 2) && strength > best)
                    {
                        best = strength;
                        origin = start;
                        extent = length;
                    }
                }
            return best >= pitch * count * (clipped ? 5 : 2.8);
        }

        private bool TributeHeader(int x, int y, double pitch)
        {
            // The dark, gold-lettered Tribute amount is flanked by two buttons.
            int visible = 0, colored = 0, dark = 0, letters = 0, left = 0, right = 0, frameRight = 0, frameLeft = 0;
            for (int j = 0; j < 16; j++)
            {
                int offset = (y - (int)((.38 + .052 * j) * pitch)) * stride;
                if (offset < 0) break;
                visible++;
                for (int i = 17; i <= 174; i++)
                {
                    int p = offset + 3 * (x + (int)((i + .5) * pitch / 16));
                    int b = rgb[p], g = rgb[p + 1], r = rgb[p + 2];
                    if (r > 30 && r > g && g > 14)
                    {
                        if (i >= 38 && i <= 42) frameLeft++;
                        if (i >= 150 && i <= 154) frameRight++;
                    }
                    bool gold = r > 90 && g > 65 && r >= g && g > b + 9;
                    // The reroll die loses its gold tint when there are no rolls left.
                    bool silver = r > 110 && Math.Abs(r - g) < 10 && Math.Abs(g - b) < 10;
                    if (i >= 48 && i < 144)
                    {
                        if (r < 30 && g < 25 && b < 25)
                            dark++;
                        if (gold)
                            letters++;
                    }
                    else
                    {
                        if (i >= 17 && i <= 30 && (gold || silver))
                        {
                            if (gold) colored++;
                            left++;
                        }
                        if (i >= 161 && i <= 174 && gold)
                            right++;
                    }
                }
            }
            // Only a clearly gold die can arm a reroll. The pale number and
            // frame next to a disabled die must not be counted as availability.
            RerollAvailable = colored >= 4 && 2 * colored > left;
            // Cropped captures can start inside the Tribute recess. Require the
            // remaining lettering and both button symbols, plus a denser grid.
            if (visible < 16)
                return visible >= 5 && dark >= 75 * visible && letters >= 9 &&
                    left >= 3 && right >= 4 && left + right >= 3 * visible;
            return dark >= 1000 && letters >= 17 && left + right >= 24 && left >= 3 && right >= 3 &&
                frameLeft + frameRight >= 35 && frameLeft >= 10 && frameRight >= 10;
        }

        private Rectangle Cell(Rectangle bounds, int x, int y, int w, int h)
        {
            return Rectangle.FromLTRB(
                bounds.Left + (bounds.Width * x + Columns / 2) / Columns,
                bounds.Top + (bounds.Height * y + Rows / 2) / Rows,
                bounds.Left + (bounds.Width * (x + w) + Columns / 2) / Columns,
                bounds.Top + (bounds.Height * (y + h) + Rows / 2) / Rows);
        }

        private struct Tile
        {
            public bool Filled, Start, End, Muted, MutedStart, MutedEnd, Red, Green;
        }

        private Tile ReadTile(Rectangle cell)
        {
            int tint = 0, red = 0, teal = 0, gray = 0, top = 0, bottom = 0, green = 0, greenEdge = 0;
            int bright = 0, center = 0, pale = 0, glow = 0;
            int corner = Math.Max(3, (int)Math.Round(cell.Width * .13));
            int edge = Math.Max(5, (int)Math.Round(cell.Width * .22));
            for (int y = 0; y < cell.Height; y++)
            {
                int p = (cell.Top + y) * stride + cell.Left * 3;
                for (int x = 0; x < cell.Width; x++, p += 3)
                {
                    int b = rgb[p], g = rgb[p + 1], r = rgb[p + 2];
                    // The slot tint persists around an item even when its artwork
                    // is dimmed. Ignore isolated flecks from the cursor and HUD.
                    if (b >= 16 && b <= 58 && r <= 18 && g <= 18 && b > Math.Max(r, g) + 12)
                        tint++;
                    if (r >= 20 && r <= 58 && b <= 16 && g <= 16 && r > Math.Max(b, g) + 14)
                        red++;
                    if (r <= 23 && g >= 28 && g <= 46 && b >= g + 14 && b >= 49 && b <= 80)
                        teal++;
                    if (g >= 18 && g <= 58 && r <= 20 && b <= 20 && g > Math.Max(r, b) + 12)
                    {
                        green++;
                        if (x < edge || x >= cell.Width - edge || y < edge || y >= cell.Height - edge)
                            greenEdge++;
                    }
                    // The desaturated upper ornament fades from bright to dark.
                    // Its opposite corner stays dim. Green measures both against
                    // either the red or the blue backing without a tint bias.
                    if (x < corner && y < corner)
                    {
                        if (g >= 22 && g <= 110 && r >= g - 5 && r < g + 14 && b >= g - 5 && b <= g + 9)
                            gray++;
                        bright += g;
                    }
                    if (x >= corner && y >= corner && x < 2 * corner && y < 2 * corner)
                        center += g;
                    if (x >= cell.Width - edge && y >= cell.Height - edge)
                    {
                        glow += g;
                        if (g >= 15 && g <= 53 && Math.Abs(g - r) <= 17 && Math.Abs(g - b) <= 10)
                            pale++;
                    }
                    if (r >= 76 && g >= 25 && r * 10 >= 15 * g && b * 10 <= 7 * g)
                    {
                        if (x < edge && y < edge) top++;
                        if (x >= cell.Width - edge && y >= cell.Height - edge) bottom++;
                    }
                }
            }
            int area = cell.Width * cell.Height;
            return new Tile
            {
                Filled = tint >= area / 18 || red >= area / 6 || teal >= area / 9,
                Green = green * 8 >= area && greenEdge * 16 >= area,
                Muted = gray * 5 >= 2 * corner * corner,
                MutedStart = gray * 5 >= 2 * corner * corner && bright >= 35 * corner * corner &&
                    bright - center >= 15 * corner * corner,
                MutedEnd = pale * 5 >= 2 * edge * edge && glow <= 33 * edge * edge,
                Red = red >= area / 6 && red > tint,
                Start = top * 3 >= edge * edge,
                End = bottom * 5 >= edge * edge
            };
        }

        private Tile[,] ReadTiles(Rectangle bounds)
        {
            Tile[,] cells = new Tile[Columns, Rows];
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < Columns; x++)
                    cells[x, y] = ReadTile(Cell(bounds, x, y, 1, 1));
            return cells;
        }

        // A single item is highlighted across all its cells, even if the
        // weapon is thin and its frame is hidden by badges or the pointer.
        // Reject disjoint, incomplete or oversize highlights rather than
        // guessing which neighboring rewards should be merged.
        private static Rectangle Highlight(Tile[,] cells)
        {
            int left = Columns, top = RitualRows, right = 0, bottom = 0, count = 0;
            for (int y = 0; y < RitualRows; y++)
                for (int x = 0; x < Columns; x++)
                    if (cells[x, y].Green)
                    {
                        count++;
                        left = Math.Min(left, x);
                        top = Math.Min(top, y);
                        right = Math.Max(right, x + 1);
                        bottom = Math.Max(bottom, y + 1);
                    }
            if (count == 0 || right - left > 2 || bottom - top > 4 || (right - left) * (bottom - top) != count)
                return Rectangle.Empty;
            return Rectangle.FromLTRB(left, top, right, bottom);
        }

        public Rectangle HoveredItem()
        {
            Rectangle board = new Rectangle(0, 0, width, height);
            Rectangle item = Highlight(ReadTiles(board));
            return item.IsEmpty ? Rectangle.Empty : Cell(board, item.X, item.Y, item.Width, item.Height);
        }

        public Rectangle[] FindItems(Rectangle bounds)
        {
            Tile[,] cells = ReadTiles(bounds);
            Rectangle hover = Rows == RitualRows ? Highlight(cells) : Rectangle.Empty;
            for (int y = hover.Top; y < hover.Bottom; y++)
                for (int x = hover.Left; x < hover.Right; x++)
                    cells[x, y].Filled = false;
            var items = new List<Rectangle>();
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < Columns; x++)
                {
                    if (!hover.IsEmpty && hover.X == x && hover.Y == y)
                        items.Add(Cell(bounds, x, y, hover.Width, hover.Height));
                    if (!cells[x, y].Filled)
                        continue;
                    // A framed item owns every slot up to its matching opposite corner.
                    int w = 1, h = 1;
                    if (cells[x, y].Muted && !cells[x, y].Start)
                    {
                        // On unavailable rewards the corner ornaments turn gray.
                        // Require the same desaturated artwork on both sides of a
                        // seam, so unrelated adjacent cells are not combined.
                        if (x + 1 < Columns && !cells[x + 1, y].MutedStart && MutedSlot(cells[x, y], cells[x + 1, y]) &&
                            Crosses(Cell(bounds, x, y, 1, 1), true))
                            w = 2;
                        while (h < 4 && y + h < Rows)
                        {
                            bool compatible = true, connected = false;
                            for (int i = x; i < x + w; i++)
                            {
                                compatible &= MutedSlot(cells[x, y], cells[i, y + h]);
                                connected |= Crosses(Cell(bounds, i, y + h - 1, 1, 1), false);
                            }
                            if (!compatible || !connected)
                                break;
                            h++;
                        }
                    }
                    // Thin weapon shafts can leave a seam almost entirely bare.
                    // Trace the two corner marks to recover their full footprint.
                    bool grayFrame = cells[x, y].MutedStart && !cells[x, y].Start;
                    if (cells[x, y].Start || (grayFrame && w == 1))
                    {
                        bool found = false;
                        // Gold weapon art can resemble a corner halfway down a
                        // shaft. Vendors search all rows for the full rectangle.
                        // In Ritual, stop on the first matching row to avoid
                        // absorbing the end of a different item below. On a
                        // tall shield the artwork can mimic the left end, so
                        // also check the right end on that same row.
                        bool full = Rows == VendorRows && !grayFrame;
                        for (int dy = grayFrame ? 1 : 0; (full || !found) && dy < 4 && dy + y < Rows; dy++)
                            for (int dx = 0; dx < 2 && dx + x < Columns; dx++)
                                if ((grayFrame ? cells[x + dx, y + dy].MutedEnd : cells[x + dx, y + dy].End) &&
                                    Fits(cells, x, y, dx, dy, grayFrame, full || found))
                                {
                                    w = dx + 1;
                                    h = dy + 1;
                                    found = true;
                                    if (!full && (grayFrame || dy == 0)) break;
                                }
                    }
                    items.Add(Cell(bounds, x, y, w, h));
                    for (int v = y; v < y + h; v++)
                        for (int u = x; u < x + w; u++)
                            cells[u, v].Filled = false;
                }
            return items.ToArray();
        }

        private static bool MutedSlot(Tile first, Tile next)
        {
            return next.Filled && !next.Start && first.Red == next.Red;
        }

        private bool Crosses(Rectangle cell, bool right)
        {
            int length = right ? cell.Height : cell.Width;
            int delta = Math.Max(2, (int)Math.Round(length * .06)) * (right ? 3 : stride);
            int edge = right ? cell.Top * stride + cell.Right * 3 : cell.Bottom * stride + cell.Left * 3;
            int matches = 0;
            for (int i = length / 12; i < length - length / 12; i++)
            {
                int p = edge + i * (right ? stride : 3);
                if (Neutral(p - delta) && Neutral(p + delta))
                    matches++;
            }
            return matches * 6 > length;
        }

        private bool Neutral(int p)
        {
            int b = rgb[p], g = rgb[p + 1], r = rgb[p + 2];
            return g >= 13 && Math.Abs(r - b) <= 25 &&
                g >= Math.Min(r, b) - 6 && g <= Math.Max(r, b) + 6;
        }

        private static bool Fits(Tile[,] cells, int x, int y, int dx, int dy, bool grayFrame, bool full)
        {
            for (int j = 0; j <= dy; j++)
                for (int i = 0; i <= dx; i++)
                {
                    Tile tile = cells[x + i, y + j];
                    bool anotherMutedCorner = grayFrame && (i == 0 || j == 0) && tile.MutedStart;
                    if (!tile.Filled || (grayFrame && tile.Red != cells[x, y].Red) ||
                        ((i != 0 || j != 0) && (tile.Start || anotherMutedCorner)) ||
                        (!full && (i != dx || j != dy) && tile.End))
                        return false;
                }
            return true;
        }
    }
}
