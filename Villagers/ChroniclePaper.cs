using System;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;

namespace VillageSample
{
    // All measurements are book coordinates. The same transform is used for hit testing.
    internal sealed partial class ChronicleBook
    {
        const int Ink=0x36291f, Rust=0x8e3f2a, Pine=0x41442c, Gold=0xa37b46,
            Faint=0xc6ac7f, Ivory=0xfaf0d7, Shadow=0x755943;
        Context pen;
        void Colour(int rgb) => pen.SetSourceRGB((rgb>>16)/255.0,((rgb>>8)&255)/255.0,(rgb&255)/255.0);
        void Box(double x,double y,double w,double h,int rgb)
        {
            Colour(rgb); pen.Rectangle(x,y,w,h); pen.Fill();
        }
        void Disc(double x,double y,double r,int rgb)
        {
            Colour(rgb); pen.Arc(x,y,r,0,Math.PI*2); pen.Fill();
        }
        void Text(string text,double x,double y,double size,int colour=Ink,double width=300,bool centre=false,bool title=false)
        {
            if (string.IsNullOrEmpty(text)) return;
            pen.SelectFontFace(title ? GuiStyle.DecorativeFontName : GuiStyle.StandardFontName,FontSlant.Normal,title || size<=12 ? FontWeight.Bold : FontWeight.Normal);
            pen.SetFontSize(size);
            var extent=pen.TextExtents(text);
            if (extent.XAdvance>width)
            {
                int end=text.Length;
                while (end>0 && pen.TextExtents(text[..end]+"…").XAdvance>width) end--;
                if (end>0 && char.IsHighSurrogate(text[end-1])) end--;
                text=text[..end]+"…";
            }
            Colour(colour);
            pen.MoveTo(centre ? x-pen.TextExtents(text).XAdvance/2 : x,y);
            pen.ShowText(text);
        }
        void Link(double x,double y,double width,double height,Action action) => targets.Add((x,y,width,height,action));
        void Button(double x,double y,double width,string label,Action click,bool active=false)
        {
            Box(x,y,width,30,active ? Ink : 0xa38358);
            Box(x+1,y+1,width-2,27,active ? Pine : 0xdbc295);
            Box(x+2,y+1,width-4,1,active ? 0x78754b : Ivory);
            if (active) Box(x+3,y+4,3,21,0xd3a660);
            Text(label,x+width/2,y+20,14,active ? Ivory : Ink,width-10,true);
            Link(x,y,width,30,click);
        }

        // Rough paper fibres and pressure shadows on the binding.
        void Paper()
        {
            var random=new Random(49);
            for (int pass=0;pass<2;pass++)
            {
                pen.SetSourceRGBA(.31,.18,.08,pass==0 ? .042 : .024);
                for (int i=0;i<6800;i++)
                    pen.Rectangle(random.Next(20,754),random.Next(14,435),random.Next(1,6),random.Next(1,3));
                pen.Fill();
            }
            for (int i=0;i<8;i++)
            {
                pen.SetSourceRGBA(.26,.13,.03,.027);
                pen.Rectangle(20,13,740,1+i*2); pen.Rectangle(20,435-i*2,740,1+i*2);
                pen.Rectangle(20,13,1+i*2,423); pen.Rectangle(759-i*2,13,1+i*2,423);
                pen.Fill();
            }
        }

        void Draw(Context ctx,ImageSurface surface,ElementBounds bounds)
        {
            targets.Clear();
            pages=1;
            pen=ctx;
            ctx.Save();
            try
            {
                ctx.Translate(bounds.drawX,bounds.drawY);
                ctx.Scale(bounds.InnerWidth/W,bounds.InnerHeight/H);
                Box(0,0,W,H,Ink); Box(3,3,W-6,H-6,0x493224);
                Box(9,9,W-18,H-18,Gold); Box(11,11,W-22,H-22,0x503828);
                Box(16,20,W-32,H-36,0xa68054);
                Box(18,16,W-36,H-36,0xd8bc88);
                Box(20,13,370,H-37,0xe5d3ad); Box(390,13,370,H-37,0xefdebb);
                Paper();
                for (int i=0;i<10;i++)
                {
                    ctx.SetSourceRGBA(.26,.13,.03,.032);
                    ctx.Rectangle(390-i*2,13,2+i*4,H-37); ctx.Fill();
                }
                Box(390,14,1,H-38,0x977451);
                if (view==null) Text("VILLAGE   CHRONICLE",40,41,12,Rust);
                else
                {
                    Button(40,20,124,"5   Works",()=>Change(4),tab==4);
                    Button(172,20,196,"6   Since last reading",()=>Change(5),tab==5);
                    VillageArms.Paint(pen,view.Seal,409,16,.94);
                }
                Text(view?.Village ?? "Kin & Craft",446,42,16,Ink,153,false,true);
                Text(view==null ? "" : Date(view.Now),652,41,13,Shadow,94,true);

                for (int i=0;view!=null && i<4;i++)
                {
                    int n=i;
                    Button(40+(i/2)*370+i%2*168,57,160,$"{n+1}   {Chapters[n]}",()=>Change(n),tab==n);
                }
                if (view==null)
                {
                    Landscape(50,163);
                    Text("Village Chronicle",205,305,25,Ink,310,true,true);
                    Text("The village book",574,178,23,Pine,308,true,true);
                    var words=(notice ?? "No records available.").Split(' ');
                    int row=0;
                    string line="";
                    foreach (var word in words)
                    {
                        if (line.Length+word.Length>34) { Text(line,574,218+row++*24,16,Ink,315,true); line=""; }
                        line+=word+" ";
                    }
                    Text(line,574,218+row*24,16,Ink,315,true);
                }
                else if (tab==0) History();
                else if (tab==1) Families();
                else if (tab==2) Census();
                else if (tab==3) Memorials();
                else if (tab==4) WorksPage();
                else ReturnPage();
                if (view?.Limited==true) Text("Partial records",205,447,12,Ivory,315,true);
                Box(40,392,328,1,Faint); Box(410,392,328,1,Faint);
                if (tab==1 && almanacDay is long day)
                    Button(40,399,177,"‹  Back to almanac",()=>OpenDay(day,returnPage));
                else if (almanacDay==null) Text(view==null ? "Esc   Close" : "1–6   Chapters     •     Esc   Close",42,418,13,Shadow);
                if (pages>1)
                {
                    Button(410,399,85,"‹  Prev",()=>Turn(-1));
                    if (tab==0 && almanacDay is long picked) AlmanacFooter(picked);
                    else Text($"{page+1}  /  {pages}",574,419,14,Pine,140,true);
                    Button(652,399,85,"Next  ›",()=>Turn(1));
                }
                else if (tab==0 && almanacDay is long selected) AlmanacFooter(selected);
                else Text(view?.Limited==true ? "Partial village records" : "Kin & Craft",574,418,14,Shadow,310,true,true);
            }
            finally { ctx.Restore(); pen=null; }
        }
    }
}
