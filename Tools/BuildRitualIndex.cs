using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

// Optional development tool. Compiled with RitualIcons.cs. The app consumes
// Ritual.idx as a resource and never downloads icon files while playing.
internal static class BuildRitualIndex
{
    internal sealed class Item
    {
        public int ItemId { get; set; }
        public string IconUrl { get; set; }
        public string CategoryApiId { get; set; }
        public string Name { get; set; }
        public string Text { get; set; }
        public string Type { get; set; }
    }

    public static void Main(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("Supply Scout Items JSON, reference directory, output index.");
        var items = new JavaScriptSerializer { MaxJsonLength = 4000000 }.Deserialize<Item[]>(File.ReadAllText(args[0]));
        int count = 0, ambiguous = 0;
        using (var writer = new BinaryWriter(File.Create(args[2])))
        {
            writer.Write(RitualFeatures.Version);
            foreach (var group in items.Where(i => !String.IsNullOrEmpty(i.IconUrl)).GroupBy(i => i.IconUrl))
            {
                Item item = group.FirstOrDefault(i => File.Exists(Path.Combine(args[1], i.ItemId + ".png")));
                if (item == null) continue;
                using (var reference = new Bitmap(Path.Combine(args[1], item.ItemId + ".png")))
                {
                    int cell = reference.Width % 64 == 0 && reference.Height % 64 == 0 ? 64 : 47;
                    int w = (int)Math.Round((double)reference.Width / cell);
                    int h = (int)Math.Round((double)reference.Height / cell);
                    if (w < 1 || h < 1 || w > 3 || h > 4)
                        continue;
                    var code = RitualFeatures.Describe(reference, new Rectangle(Point.Empty, reference.Size), w, h, true);
                    if (code == null) continue;
                    string name = group.Count() != 1 ? "" : String.IsNullOrEmpty(item.Name) ? item.Text : item.Name;
                    if (name == "INCOMPLETE") name = "";
                    if (name.Length == 0) ambiguous++;
                    writer.Write(name);
                    writer.Write(item.Type ?? "");
                    writer.Write(item.CategoryApiId ?? "");
                    writer.Write(group.Count() < 2 ? "" : String.Join("\n",group.Select(i=>i.Text).Distinct()));
                    writer.Write((byte)w);
                    writer.Write((byte)h);
                    writer.Write(code);
                    if (w == 1 && h == 1)
                    {
                        var rect = new Rectangle(Point.Empty, reference.Size);
                        var detail = RitualFeatures.Describe(reference, rect, w, h, true, true);
                        var hue = RitualFeatures.Hue(reference, rect);
                        writer.Write(detail ?? new byte[RitualFeatures.Bytes]);
                        foreach (float component in hue ?? new float[3]) writer.Write(component);
                    }
                    count++;
                }
            }
        }
        Console.WriteLine("{0} fingerprints, {1} shared/unnamed references.", count, ambiguous);
    }
}
