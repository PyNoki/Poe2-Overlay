using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal sealed class GroundTier
{
    internal Rectangle Bounds;
    internal string Name;
    internal int Tier;
}

internal sealed class GroundLoot
{
    internal Rectangle[] Labels;
    internal ExpeditionRow[] Items;
    internal GroundTier[] Inspect;
    internal long Gold;
    internal Rectangle Anchor;
    private Point[] ink;
    private int threshold;

    private sealed class Entry { public string Name, Category; }
    private static readonly Lazy<Dictionary<string,Entry>> Names = new Lazy<Dictionary<string,Entry>>(ReadNames);

    // Only labels for named commodities are eligible. No stored prices, unique
    // guesses from a base type, fuzzy matching or substitution between tiers.
    private static Dictionary<string,Entry> ReadNames()
    {
        var result = new Dictionary<string,Entry>();
        foreach (var parts in ItemCatalog.Read("GroundItems.tsv"))
        {
            if (parts.Length!=2) continue;
            string key=ExpeditionPricing.Key(parts[1]);
            result[key]=result.ContainsKey(key) ? null : new Entry { Category=parts[0], Name=parts[1] };
        }
        return result;
    }

    internal static ExpeditionRow Parse(string text, Rectangle bounds, int index)
    {
        string name = (text ?? "").Trim();
        int quantity = 1;
        Match count = Regex.Match(name, @"^([1-9][0-9]{0,3})\s*[xX×]\s*(.+)$");
        if (count.Success)
        {
            quantity = Int32.Parse(count.Groups[1].Value,CultureInfo.InvariantCulture);
            name = count.Groups[2].Value;
        }
        if (name.Length < 3 || !Char.IsLetter(name[0]) || Regex.IsMatch(name,@"[^\p{L}\d\s'’()\-.,:]"))
            return null;
        Entry known;
        if (!Names.Value.TryGetValue(ExpeditionPricing.Key(name),out known) || known==null)
            return null;
        if (known.Category == "uncutgems")
        {
            // Require all digits and an explicit level, and never price a
            // guessed stack of gems from a leading OCR fragment.
            var level = Regex.Match(name,@"\bLevel\s*([1-9][0-9]?)\s*\)?$",RegexOptions.IgnoreCase);
            if (!level.Success || quantity!=1 || !known.Name.EndsWith(" "+level.Groups[1].Value+")",StringComparison.Ordinal))
                return null;
        }
        var item = new RitualItem { Slot = index.ToString("00"), Quantity = quantity, Name = known.Name, Category = known.Category };
        return new ExpeditionRow(bounds,text,item);
    }

    internal static GroundLoot FromLabels(Bitmap frame, Rectangle[] labels, string[] texts)
    {
        var items = new List<ExpeditionRow>();
        var inspect = new List<GroundTier>();
        long gold = 0;
        Rectangle firstGold = Rectangle.Empty;
        for (int i=0; i<labels.Length; i++)
        {
            string text = (texts[i] ?? "").Trim();
            var amount = Regex.Match(text,@"^([1-9]\d{0,8}|[1-9]\d{0,2}(?:,\d{3}){1,2})\s*GOLD$",RegexOptions.IgnoreCase);
            if (amount.Success)
            {
                gold += Int64.Parse(amount.Groups[1].Value,NumberStyles.AllowThousands,CultureInfo.InvariantCulture);
                if (firstGold.IsEmpty) firstGold=labels[i];
                continue;
            }
            var tier = Regex.Match(text,@"^([A-Za-z][A-Za-z ’'\-]{2,45})\s*\(\s*TIER\s*([45])\s*\)$",RegexOptions.IgnoreCase);
            if (tier.Success)
            {
                string name=CultureInfo.InvariantCulture.TextInfo.ToTitleCase(tier.Groups[1].Value.Trim().ToLowerInvariant());
                inspect.Add(new GroundTier { Bounds=labels[i], Name=name, Tier=int.Parse(tier.Groups[2].Value) });
                continue;
            }
            var row = Parse(text,labels[i],items.Count+1);
            if (row != null) items.Add(row);
        }
        if (items.Count==0 && inspect.Count==0 && gold==0) return null;
        var loot = new GroundLoot { Labels=labels, Gold=gold, Items=items.ToArray(),
            Inspect=inspect.OrderByDescending(e=>e.Tier).ToArray() };
        loot.Anchor = items.Count>0 ? items.OrderByDescending(e=>e.Bounds.Width).First().Bounds :
            inspect.Count>0 ? inspect[0].Bounds : firstGold;
        loot.Remember(frame);
        return loot;
    }

    internal static async Task<GroundLoot> ReadAsync(Bitmap frame,CancellationToken token)
    {
        var labels = await Task.Run(()=>GroundLabels.Find(frame),token).ConfigureAwait(false);
        if (labels.Length==0) return null;
        token.ThrowIfCancellationRequested();
        var text = await GroundOcr.ReadAsync(frame,labels).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return FromLabels(frame,labels,text);
    }

    // Keep a small sample of bright glyphs from the original label, not a
    // screenshot. Dismiss misplaced prices when the player moves or hides loot.
    private void Remember(Bitmap frame)
    {
        int dx=Math.Max(1,Anchor.Width/110), dy=Math.Max(1,Anchor.Height/25);
        int inset=Math.Max(2,Anchor.Height/6);
        var candidates = new List<KeyValuePair<Point,int>>();
        for (int y=inset; y<Anchor.Height-inset; y+=dy)
        for (int x=inset; x<Anchor.Width-inset; x+=dx)
        {
            var c=frame.GetPixel(Anchor.X+x,Anchor.Y+y);
            int value=Math.Max(c.R, Math.Max(c.G,c.B));
            if (value>110) candidates.Add(new KeyValuePair<Point,int>(new Point(x,y),value));
        }
        var points=candidates.OrderByDescending(p=>p.Value).Take(80).ToArray();
        ink=points.Select(p=>p.Key).ToArray();
        threshold=points.Length==0 ? 100 : (int)(points.Last().Value*.72);
    }

    internal bool StillVisible(Bitmap patch)
    {
        if (ink.Length < 10 || patch.Size!=Anchor.Size) return false;
        int present=0;
        foreach (Point point in ink)
        {
            var c=patch.GetPixel(point.X,point.Y);
            if (Math.Max(c.R, Math.Max(c.G,c.B))>=threshold) present++;
        }
        return present >= ink.Length*.65;
    }
}
