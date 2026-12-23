using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;

internal static class GroundOverlay
{
    private static readonly Color Aqua=Color.FromArgb(112,242,246);
    private static readonly Color Gold=Color.FromArgb(255,213,136);
    private static readonly Color Ivory=Color.FromArgb(239,242,248);
    private static readonly Color Quiet=Color.FromArgb(183,196,209);
    private static readonly Color Amber=Color.FromArgb(255,171,86);
    private static readonly Color Violet=Color.FromArgb(212,175,255);

    internal static Bitmap Render(Size client, GroundLoot loot, ExpeditionResult[] rows, out Rectangle frame)
    {
        var amount=new StashValue(rows);
        int h=164 + Math.Min(5,amount.Priced.Length)*31 + (loot.Inspect.Length>0 ? 38 : 0);
        float s=Math.Min(Math.Max(.71f,client.Height/1320f),Math.Min(client.Width/430f,client.Height/(h+48f)));
        int gap=(int)(38*s);
        Size size=new Size((int)(397*s),(int)(h*s));
        int right=client.Width-size.Width-gap, top=Math.Min(client.Height-size.Height-gap,(int)(70*s));
        int bottom=Math.Max(gap,client.Height-size.Height-(int)(157*s));
        var card=new[] { new Point(gap,top), new Point(right,top), new Point(gap,bottom), new Point(right,bottom) }
            .Select(p=>new Rectangle(p,size))
            .OrderBy(c=>c.IntersectsWith(loot.Anchor))
            .ThenBy(c=>loot.Labels.Count(b=>b.IntersectsWith(c))).First();
        var used=new List<Rectangle>(loot.Labels) {card};
        var clientRect=new Rectangle(Point.Empty,client);
        frame=card;
        foreach (var bounds in rows.Select(r=>r.Row.Bounds).Concat(loot.Inspect.Select(t=>t.Bounds)))
            frame=Rectangle.Union(frame, Rectangle.Inflate(bounds,(int)(108*s),(int)(42*s)));
        frame.Inflate(6,6);
        frame.Intersect(clientRect);
        var image=new Bitmap(frame.Width,frame.Height,PixelFormat.Format32bppPArgb);
        using (var g=Graphics.FromImage(image))
        {
            g.TranslateTransform(-frame.Left,-frame.Top);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            foreach(var r in rows.OrderByDescending(r=>r.Best).ThenByDescending(r=>r.Total))
            {
                string price=r.Stale?"STALE":!r.Total.HasValue?"No price":RitualOverlay.Format(r,true);
                Mark(g,clientRect,used,r.Row.Bounds,price,r.Stale?Amber:r.Best?Aqua:r.Total.HasValue?Gold:Quiet,r.Best,s);
            }
            foreach(var item in loot.Inspect)
                Mark(g,clientRect,used,item.Bounds,"T"+item.Tier+"  Inspect",Violet,false,s);
            g.TranslateTransform(card.X,card.Y);
            g.ScaleTransform(s,s);
            Card(g,loot,amount,h);
        }
        return image;
    }

    private static void Mark(Graphics g,Rectangle client,List<Rectangle> used,Rectangle label,string text,Color accent,bool best,float s)
    {
        var box=Rectangle.Inflate(label,1,1);
        if (best)
            using(var glow=new Pen(Color.FromArgb(70,accent),5*s)) g.DrawRectangle(glow,box);
        using (var pen =new Pen(Color.FromArgb(best?240:153,accent),s*1.25f))
            g.DrawRectangle(pen,box);
        RitualOverlay.Corners(g,box,accent,9*s,(best?3:2)*s);
        using (var font=new Font("Segoe UI",14*s,FontStyle.Bold,GraphicsUnit.Pixel))
        {
            int width=(int)Math.Ceiling(g.MeasureString(text,font).Width+17*s);
            int height=(int)Math.Ceiling(27*s), gutter=(int)Math.Ceiling(7*s);
            int y=label.Top+(label.Height-height)/2, x=label.Left+(label.Width-width)/2;
            var choices=new[] {new Point(label.Right+gutter,y),new Point(label.Left-width-gutter,y),
                new Point(x,label.Top-gutter-height),new Point(x,label.Bottom+gutter)};
            foreach(var p in choices)
            {
                var badge=new Rectangle(p,new Size(width,height));
                if(!client.Contains(badge)||used.Any(b=>Rectangle.Inflate(b,2,2).IntersectsWith(badge))) continue;
                used.Add(badge);
                using(var fill=new SolidBrush(best?Color.FromArgb(5,51,57):Color.FromArgb(250,12,16,24)))
                using(var pen=new Pen(accent,s))
                using(var ink=new SolidBrush(best?Color.White:accent))
                using(var centered=new StringFormat {Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,
                    FormatFlags=StringFormatFlags.NoWrap})
                {
                    g.FillRectangle(fill,badge);
                    g.DrawRectangle(pen,badge);
                    g.DrawString(text,font,ink,badge,centered);
                }
                break;
            }
        }
    }

    private static void Card(Graphics g, GroundLoot loot, StashValue value,int height)
    {
        var face=new Rectangle(0,0,397,height);
        using(var shadow=new SolidBrush(Color.FromArgb(142,0,0,0)))
        using(var field=new LinearGradientBrush(face,Color.FromArgb(249,15,33,41),Color.FromArgb(248,12,14,22),90))
        using(var edge=new Pen(Color.FromArgb(185,149,90)))
        using(var line=new Pen(Color.FromArgb(78,193,171,121)))
        {
            g.FillRectangle(shadow,-4,-3,405,height+8);
            g.FillRectangle(field,face);
            g.DrawRectangle(edge,face);
            g.DrawRectangle(line,4,4,389,height-8);
            RitualOverlay.Corners(g,face,Gold,13,2);
            foreach(int y in new[]{42,112,height-43}) g.DrawLine(line,18,y,379,y);
            g.DrawPolygon(edge,new[]{new Point(26,13),new Point(34,23),new Point(26,33),new Point(18,23)});
            using(var ink=new SolidBrush(Aqua))
                g.FillPolygon(ink,new[]{new Point(26,17),new Point(30,23),new Point(26,29),new Point(22,23)});
        }
        RitualOverlay.Text(g,"GROUND LOOT",43,9,175,28,14,true,Gold);
        string coverage=value.Stacks==0?"Inspect gear":value.Priced.Length+" / "+value.Stacks+" stacks priced";
        RitualOverlay.Text(g,coverage,185,9,193,28,13,false,value.Partial?Amber:Quiet,true);
        string total=value.Stacks==0?"No priced drops":value.Display;
        RitualOverlay.Text(g,total,16,45,245,43,total.Length>12?20:27,true,value.Total.HasValue && value.Stacks>0?Aqua:Amber);
        RitualOverlay.Text(g,"Fresh subtotal",19,82,190,22,13,false,Quiet);
        if(loot.Gold>0)
            RitualOverlay.Text(g,loot.Gold.ToString("N0")+" gold",220,53,158,34,16,true,Gold,true);
        int row=118;
        foreach(var r in value.Priced.Take(5))
        {
            string label=(r.Quantity>1?r.Quantity+"× ":"")+r.Name;
            RitualOverlay.Text(g,label,18,row,263,29,label.Length>30?12:14,false,r.Best?Aqua:Ivory);
            RitualOverlay.Text(g,RitualOverlay.Format(r,false),280,row,98,29,14,true,r.Best?Aqua:Gold,true);
            row+=31;
        }
        if(loot.Inspect.Length>0)
        {
            var t=loot.Inspect[0];
            using(var bg=new SolidBrush(Color.FromArgb(32,Violet)))
                g.FillRectangle(bg,15,row+3,366,30);
            RitualOverlay.Text(g,"INSPECT",22,row+3,78,30,12,true,Violet);
            RitualOverlay.Text(g,t.Name+"  ·  Tier "+t.Tier,104,row+3,268,30,14,true,Ivory,true);
        }
        string status=value.Stale>0 ? value.Stale+" STALE   ·   Excluded" : value.Partial ?
            value.Missing+" unpriced stacks" : "Visible labels only";
        RitualOverlay.Text(g,status,18,height-38,220,30,13,false,value.Partial?Amber:Quiet);
        RitualOverlay.Text(g,"Gear excluded",242,height-38,136,30,13,false,Quiet,true);
    }
}
