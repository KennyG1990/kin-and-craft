using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VillageSample
{
    // How the land looks on paper, for the map and for the list beside it.
    internal static class LandInk
    {
        internal const int Ink=0x36291f, Paper=0xfaf0d7, Rust=0x8e3f2a, Night=0x1c1812;
        internal static readonly Dictionary<string,int> Kinds=new()
        {
            [Zones.Homes]=0x4f9a45, [Zones.Crafts]=0x3f79b8, [Zones.Industry]=0xe0a528, [Zones.Stores]=0x8a5f3c, [Zones.Fields]=0xb5c24a, [Zones.Animals]=0xd98872, [Zones.Middle]=0x8d63b5, [Zones.Defence]=0xb53d33, [Zones.Free]=0xe9e4d4
        };
        // By GroundLook. Paler than in the game, so that everything else stands out.
        internal static readonly int[] Ground={0x2a251d,0x93a669,0x9c8462,0xd8c793,0x9d9688,0x86837c,0xeef0ee,0x5f7a4a,0x6f9ab3,0x4f7d9b,0xa8894f,0xc2a878,0xa57f52,0x8f8a82,0xa9804c,0xbcd4de,0x8d8a72};

        internal static void Colour(Context pen,int rgb,double alpha=1) => pen.SetSourceRGBA((rgb>>16)/255d,(rgb>>8&255)/255d,(rgb&255)/255d,alpha);
        internal static void Box(Context pen,double x,double y,double w,double h,int rgb,double alpha=1) { Colour(pen,rgb,alpha); pen.Rectangle(x,y,w,h); pen.Fill(); }
        internal static double Text(Context pen,string text,double x,double y,double size,int rgb,double wide=1e6,bool bold=false,bool middle=false,int halo=-1)
        {
            pen.SelectFontFace(GuiStyle.StandardFontName,FontSlant.Normal,bold ? FontWeight.Bold : FontWeight.Normal);
            pen.SetFontSize(size);
            while (text.Length>1 && pen.TextExtents(text).XAdvance>wide) text=text.TrimEnd('…')[..^1]+"…";
            double long_=pen.TextExtents(text).XAdvance; if (middle) x-=long_/2;
            if (halo>=0) { pen.MoveTo(x,y); pen.TextPath(text); Colour(pen,halo,.85); pen.LineWidth=3; pen.LineJoin=LineJoin.Round; pen.Stroke(); }
            Colour(pen,rgb); pen.MoveTo(x,y); pen.ShowText(text);
            return long_;
        }
    }

    // What somebody can hold while they are on the map: a hand, a frame, each kind of zone and a rubber.
    internal sealed class LandTools : GuiElement
    {
        internal const int Row=20;
        readonly LandPage page; LoadedTexture picture; string drawn="";
        internal LandTools(ICoreClientAPI api,ElementBounds bounds,LandPage page) : base(api,bounds) { this.page=page; picture=new(api); }
        public override void ComposeElements(Context ctx,ImageSurface surface) { Bounds.CalcWorldBounds(); drawn=""; }

        public override void RenderInteractiveElements(float dt)
        {
            string now=page.Tool+page.View.Draws;
            if (now!=drawn)
            {
                drawn=now;
                int wide=(int)Bounds.InnerWidth, high=(int)Bounds.InnerHeight;
                using var paper=new ImageSurface(Format.Argb32,wide,high); using var pen=new Context(paper);
                pen.Scale(wide/Bounds.fixedWidth,high/Bounds.fixedHeight);
                for (int n=0;n<LandPage.Tools.Length;n++)
                {
                    string tool=LandPage.Tools[n]; double y=n*Row; bool may=page.May(tool), on=tool==page.Tool, kind=LandInk.Kinds.TryGetValue(tool,out int colour);
                    if (!may && !kind) continue;
                    if (on) LandInk.Box(pen,0,y,Bounds.fixedWidth,Row-1,LandInk.Rust,.2);
                    LandInk.Box(pen,4,y+3,14,13,LandInk.Ink,.8);
                    LandInk.Box(pen,5,y+4,12,11,kind ? colour : LandInk.Paper);
                    LandInk.Colour(pen,LandInk.Ink); pen.LineWidth=1.4;
                    if (tool==LandPage.Look) { pen.MoveTo(7,y+9.5); pen.LineTo(15,y+9.5); pen.MoveTo(11,y+5.5); pen.LineTo(11,y+13.5); pen.Stroke(); }
                    if (tool==LandPage.Mark) { pen.SetDash(new[] {2d,1.6},0); pen.Rectangle(7,y+6,8,7); pen.Stroke(); pen.SetDash(Array.Empty<double>(),0); }
                    if (tool==LandPage.Rub) { LandInk.Colour(pen,LandInk.Rust); pen.LineWidth=2; pen.MoveTo(7,y+6); pen.LineTo(15,y+13); pen.MoveTo(15,y+6); pen.LineTo(7,y+13); pen.Stroke(); }
                    LandInk.Text(pen,kind ? LandPage.Kind(tool) : LandPage.Say(tool),25,y+14,13,LandInk.Ink,Bounds.fixedWidth-28,on);
                }
                generateTexture(paper,ref picture);
            }
            if (picture.TextureId>0) api.Render.Render2DTexturePremultipliedAlpha(picture.TextureId,Bounds);
        }
        public override void OnMouseDownOnElement(ICoreClientAPI api,MouseEvent args)
        {
            args.Handled=true;
            int n=(int)((args.Y-Bounds.absY)*Bounds.fixedHeight/Bounds.InnerHeight/Row);
            if (n>=0 && n<LandPage.Tools.Length) page.Take(LandPage.Tools[n]);
        }
        public override void Dispose() { base.Dispose(); picture?.Dispose(); }
    }

    // The paper itself. The wheel makes it larger, and dragging moves it or draws a zone. The right button says what something is for.
    internal sealed class LandPaper : GuiElement
    {
        const double Foot=20, Line=17, MenuWide=150;
        readonly LandPage page; LoadedTexture picture; string drawn=""; float wait;
        ImageSurface ground; int groundTurn=-1, west, north; // One dot for each block.
        List<(LandPlace P,List<(int X,int Z,int ToX,int ToZ)> Rim,(double X,double Z) At)> places; int placesTurn=-1;
        List<(Zone Z,List<(int X,int Z,int ToX,int ToZ)> Rim,(double X,double Z) At)> zones; List<(int X,int Z,int ToX,int ToZ)> border; int zonesTurn=-1;
        (double X,double Z)? grabbed; bool moved; (int X,int Z)? from; (int X,int Z) to; // Dragging: what is held below the mouse, or where a box begins.
        (double X,double Y)? menu; int[] menuBox; int menuZone; // What the right button opened, and for what.
        LandView View => page.View;
        double W => Bounds.fixedWidth; double H => Bounds.fixedHeight-Foot;

        internal LandPaper(ICoreClientAPI api,ElementBounds bounds,LandPage page) : base(api,bounds) { this.page=page; picture=new(api); }
        public override void ComposeElements(Context ctx,ImageSurface surface) { Bounds.CalcWorldBounds(); drawn=""; }

        (double X,double Y) In(double x,double y) => ((x-Bounds.absX)*Bounds.fixedWidth/Bounds.InnerWidth,(y-Bounds.absY)*Bounds.fixedHeight/Bounds.InnerHeight);
        (int X,int Z) Block(double x,double y) { var (a,b)=View.Block(x,y,W,H); return ((int)Math.Floor(a),(int)Math.Floor(b)); }
        (int X,int Z)? Below { get { var (x,y)=In(api.Input.MouseX,api.Input.MouseY); return x>=0 && y>=0 && x<W && y<H ? Block(x,y) : null; } }

        public override void RenderInteractiveElements(float dt)
        {
            if (View.Estate==null) return;
            if (!View.Shown) View.Fit(W,H);
            var me=api.World.Player.Entity.Pos; var (mx,my)=In(api.Input.MouseX,api.Input.MouseY);
            string now=$"{View.Turn}|{page.Shapes.Length}{page.Shape}|{View.X:0.##},{View.Z:0.##},{View.Scale:0.##}|{Below}|{from}{(from==null ? "" : to)}|{(page.Box==null ? "" : string.Join(',',page.Box))}|{page.Tool}|{page.Plot}|{page.Chosen?.GetHashCode()}|{page.ZoneId}|{(int)me.X},{(int)me.Z},{(int)(me.Yaw*4)}|{menu}{(menu==null ? 0 : (int)(my/Line))}|"+string.Join(',',View.People.Select(p=>p.X*7919+p.Z));
            if ((wait-=dt)<0 && now!=drawn)
            {
                (drawn,wait)=(now,.03f);
                int wide=(int)Bounds.InnerWidth, high=(int)Bounds.InnerHeight;
                using var paper=new ImageSurface(Format.Argb32,wide,high); using var pen=new Context(paper);
                pen.Scale(wide/Bounds.fixedWidth,high/Bounds.fixedHeight);
                Draw(pen,mx,my);
                generateTexture(paper,ref picture);
            }
            if (picture.TextureId>0) api.Render.Render2DTexturePremultipliedAlpha(picture.TextureId,Bounds);
        }

        // The colours of the ground, darker where it falls to the south east and lighter where it rises.
        void Paint()
        {
            if (groundTurn==View.Turn) return;
            groundTurn=View.Turn; ground?.Dispose(); ground=null;
            if (View.Ground.Count==0) return;
            (west,north)=(View.Ground.Keys.Min(p=>p.X)*16,View.Ground.Keys.Min(p=>p.Z)*16);
            int wide=View.Ground.Keys.Max(p=>p.X)*16+16-west, high=View.Ground.Keys.Max(p=>p.Z)*16+16-north;
            var dots=new int[wide*high];
            foreach (var (p,_) in View.Ground) for (int b=0;b<16;b++) for (int a=0;a<16;a++)
            {
                int x=p.X*16+a, z=p.Z*16+b; if (View.At(x,z) is not { } at) continue;
                int slope=Math.Clamp(at.Y-(View.At(x-1,z-1)?.Y ?? at.Y),-3,3), rgb=LandInk.Ground[Math.Min((int)at.Look,LandInk.Ground.Length-1)];
                double light=1+.07*slope;
                int C(int shift) => Math.Clamp((int)((rgb>>shift&255)*light),0,255);
                dots[(z-north)*wide+x-west]=unchecked((int)0xff000000)|C(16)<<16|C(8)<<8|C(0);
            }
            ground=new ImageSurface(Format.Argb32,wide,high);
            ground.Flush();
            for (int row=0;row<high;row++) Marshal.Copy(dots,row*wide,ground.DataPtr+row*ground.Stride,wide);
            ground.MarkDirty();
        }
        static (double,double) Middle(IEnumerable<(int X,int Z)> cells) { var all=cells.ToArray(); return all.Length==0 ? (0,0) : (all.Average(c=>c.X)+.5,all.Average(c=>c.Z)+.5); }
        void Outline()
        {
            var shapes=page.Shapes;
            if (placesTurn!=page.Shape) { placesTurn=page.Shape; places=shapes.Select(p=>(p,LandView.Rim(p.Cells),Middle(p.Cells))).ToList(); }
            if (zonesTurn==View.Turn) return;
            zonesTurn=View.Turn;
            zones=View.Zones.All.Select(z=>(z,LandView.Rim(z.Cells),Middle(z.Cells))).ToList();
            border=LandView.Rim(View.Estate.Plots).Select(l=>(l.X*16,l.Z*16,l.ToX*16,l.ToZ*16)).ToList();
        }

        void Draw(Context pen,double mx,double my)
        {
            Paint(); Outline();
            double s=View.Scale;
            (double X,double Y) P(double x,double z) => View.Paper(x,z,W,H);
            void Trace(IEnumerable<(int X,int Z,int ToX,int ToZ)> rim) { foreach (var l in rim) { var (a,b)=P(l.X,l.Z); var (c,d)=P(l.ToX,l.ToZ); pen.MoveTo(a,b); pen.LineTo(c,d); } pen.Stroke(); }
            void Fill(int[] rows,int rgb,double alpha) { LandInk.Colour(pen,rgb,alpha); for (int n=0;n+2<rows.Length;n+=3) { var (x,y)=P(rows[n],rows[n+1]); if (x<W && y<H && x+rows[n+2]*s>0 && y+s>0) pen.Rectangle(x,y,rows[n+2]*s,s); } pen.Fill(); }
            LandInk.Box(pen,0,0,W,H+Foot,LandInk.Night);
            pen.Save(); pen.Rectangle(0,0,W,H); pen.Clip();
            if (ground!=null)
            {
                pen.Save(); var (x,y)=P(west,north); pen.Translate(x,y); pen.Scale(s,s);
                using (var dots=new SurfacePattern(ground) {Filter=Filter.Nearest}) { pen.SetSource(dots); pen.Paint(); }
                pen.Restore();
            }
            foreach (var (z,_,_) in zones) Fill(z.Rows,LandInk.Kinds[z.Kind],.42);
            // Every block when it is close, and otherwise every fourth and every sixteenth one.
            var (left,top)=View.Block(0,0,W,H); var (right,low)=View.Block(W,H,W,H);
            foreach (var (step,alpha,least) in new[] {(1,.13,6d),(4,.13,2.2),(16,.3,.9)})
            {
                if (s<least) continue;
                LandInk.Colour(pen,LandInk.Ink,alpha); pen.LineWidth=step==16 ? 1.2 : .8;
                for (int x=(int)Math.Floor(left/step)*step;x<=right;x+=step) { double a=P(x,0).X; pen.MoveTo(a,0); pen.LineTo(a,H); }
                for (int z=(int)Math.Floor(top/step)*step;z<=low;z+=step) { double b=P(0,z).Y; pen.MoveTo(0,b); pen.LineTo(W,b); }
                pen.Stroke();
            }
            foreach (var (z,rim,_) in zones) { LandInk.Colour(pen,LandInk.Kinds[z.Kind]); pen.LineWidth=z.Id==page.ZoneId ? 3.4 : 1.8; Trace(rim); }
            foreach (var (p,rim,_) in places)
            {
                int colour=LandInk.Kinds[LandPage.For(p)]; bool stands=p.State=="stands", planned=p.State=="planned";
                Fill(p.Rows,colour,planned ? .25 : stands ? .92 : .6);
                LandInk.Colour(pen,p.State=="razes" ? LandInk.Rust : LandInk.Ink,planned ? .75 : 1); pen.LineWidth=ReferenceEquals(p,page.Chosen) ? 3.2 : s>3 ? 1.5 : 1;
                if (!stands) pen.SetDash(new[] {4d,3},0);
                Trace(rim); pen.SetDash(Array.Empty<double>(),0);
            }
            // What is not theirs is dark, and the border is a line.
            LandInk.Colour(pen,LandInk.Night,.56); pen.FillRule=FillRule.EvenOdd; pen.Rectangle(0,0,W,H);
            foreach (var (x,z) in View.Estate.Plots) { var (a,b)=P(x*16,z*16); pen.Rectangle(a,b,16*s,16*s); }
            pen.Fill(); pen.FillRule=FillRule.Winding;
            LandInk.Colour(pen,LandInk.Paper,.9); pen.LineWidth=3; Trace(border); LandInk.Colour(pen,LandInk.Rust); pen.LineWidth=1.4; Trace(border);

            if (page.Plot is { } plot)
            {
                var (a,b)=P(plot.X*16,plot.Z*16); double w=16*s; bool beside=View.Estate.Touches(plot);
                LandInk.Colour(pen,LandInk.Paper,beside ? .3 : .12); pen.Rectangle(a,b,w,w); pen.FillPreserve(); LandInk.Colour(pen,LandInk.Paper); pen.LineWidth=2; if (!beside) pen.SetDash(new[] {4d,3},0); pen.Stroke(); pen.SetDash(Array.Empty<double>(),0);
                if (beside && w>34) LandInk.Text(pen,LandPage.Say("gears",View.Price),a+w/2,b+w/2+5,13,LandInk.Paper,Math.Max(60,w-4),true,true,LandInk.Night);
            }
            if ((from is { } f ? new[] {f.X,f.Z,to.X,to.Z} : page.Box) is { } box)
            {
                int colour=LandInk.Kinds.GetValueOrDefault(page.Tool,page.Tool==LandPage.Rub ? LandInk.Rust : 0xffffff);
                var (a,b)=P(Math.Min(box[0],box[2]),Math.Min(box[1],box[3])); double w=(Math.Abs(box[2]-box[0])+1)*s, h=(Math.Abs(box[3]-box[1])+1)*s;
                LandInk.Box(pen,a,b,w,h,colour,.5); LandInk.Colour(pen,LandInk.Ink); pen.LineWidth=2; pen.Rectangle(a,b,w,h); pen.Stroke();
                LandInk.Text(pen,$"{Math.Abs(box[2]-box[0])+1} x {Math.Abs(box[3]-box[1])+1}",a+w/2,b-5<12 ? b+15 : b-5,13,LandInk.Ink,1e6,true,true,LandInk.Paper);
            }
            foreach (var (z,_,at) in zones) if (z.Name!=null || s>1.6 && z.Size*s*s>1500) { var (a,b)=P(at.X,at.Z); LandInk.Text(pen,z.Name ?? LandPage.Kind(z.Kind),a,b,12.5,LandInk.Ink,Math.Max(70,Math.Sqrt(z.Size)*s*1.5),true,true,LandInk.Paper); }
            foreach (var (p,_,at) in places) if (s>=2.4 && !Ringwork.OfWall(p.Plan) || ReferenceEquals(p,page.Chosen)) { var (a,b)=P(at.X,at.Z); LandInk.Text(pen,page.Title(p),a,b+4,12,LandInk.Ink,170,false,true,LandInk.Paper); }
            foreach (var who in View.People)
            {
                var (a,b)=P(who.X+.5,who.Z+.5);
                pen.Arc(a,b,s>4 ? 4.6 : 3.4,0,2*Math.PI); LandInk.Colour(pen,LandInk.Paper); pen.FillPreserve(); LandInk.Colour(pen,LandInk.Ink); pen.LineWidth=1.3; pen.Stroke();
                if (s>=5) LandInk.Text(pen,who.Name,a,b-7,11,LandInk.Ink,120,false,true,LandInk.Paper);
            }
            // Where the player stands and looks.
            var me=api.World.Player.Entity.Pos; var (px,py)=P(me.X,me.Z);
            pen.Save(); pen.Translate(px,py); pen.Rotate(Math.PI-me.Yaw); pen.MoveTo(0,-8); pen.LineTo(5.5,6); pen.LineTo(0,3); pen.LineTo(-5.5,6); pen.ClosePath(); LandInk.Colour(pen,LandInk.Rust); pen.FillPreserve(); LandInk.Colour(pen,LandInk.Paper); pen.LineWidth=1.3; pen.Stroke(); pen.Restore();
            LandInk.Text(pen,LandPage.Say("north"),W-14,18,14,LandInk.Paper,20,true,true,LandInk.Night);
            if (menu==null && Below is { } under && s>=2) { var (a,b)=P(under.X,under.Z); LandInk.Colour(pen,LandInk.Paper); pen.LineWidth=1.6; pen.Rectangle(a,b,s,s); pen.Stroke(); }
            if (menu is { } open) Menu(pen,open,mx,my);
            pen.Restore();
            if (Below is { } here) LandInk.Text(pen,Told(here.X,here.Z),7,H+14.5,12.5,LandInk.Paper,W-14);
        }

        // What is below the mouse, in one line: where it is as the game says it, what the ground is, whose it is and what is there.
        string Told(int x,int z)
        {
            var map=api.World.BlockAccessor; var line=new List<string>();
            var at=View.At(x,z);
            line.Add($"{x-map.MapSizeX/2}, {(at is { } a ? a.Y.ToString() : "?")}, {z-map.MapSizeZ/2}");
            if (at is { } g) line.Add(LandPage.Say("ground-"+g.Look.ToString().ToLowerInvariant()));
            if (!View.Estate.Has(x,z)) line.Add(LandPage.Say("outside"));
            if (View.Zones.At(x,z) is { } zone) line.Add(LandPage.Say("zone",LandPage.Kind(zone.Kind))+(zone.Name==null ? "" : $" ({zone.Name})"));
            if (page.At(x,z) is { } p) line.Add(page.Title(p)+(p.State=="stands" ? "" : $" ({LandPage.Say(p.State).TrimEnd('.').ToLowerInvariant()})"));
            foreach (var who in View.People.Where(w=>w.X==x && w.Z==z).Take(2)) line.Add($"{who.Name}, {who.Trade}");
            return string.Join("   ",line);
        }

        // ---- What a zone or a marked box is for
        string[] Entries => Zones.Kinds.Append(LandPage.Rub).ToArray();
        (double X,double Y) Corner((double X,double Y) at) => (Math.Clamp(at.X,2,Math.Max(2,W-MenuWide-2)),Math.Clamp(at.Y,2,Math.Max(2,H-Line*(Entries.Length+1)-8)));
        void Menu(Context pen,(double X,double Y) at,double mx,double my)
        {
            var (x,y)=Corner(at); double high=Line*(Entries.Length+1)+6;
            LandInk.Box(pen,x-1,y-1,MenuWide+2,high+2,LandInk.Ink); LandInk.Box(pen,x,y,MenuWide,high,LandInk.Paper);
            LandInk.Text(pen,LandPage.Say("for"),x+6,y+13,12.5,LandInk.Rust,MenuWide-12,true);
            for (int n=0;n<Entries.Length;n++)
            {
                double row=y+Line*(n+1)+2; string e=Entries[n]; bool kind=LandInk.Kinds.TryGetValue(e,out int colour);
                if (mx>=x && mx<x+MenuWide && my>=row && my<row+Line) LandInk.Box(pen,x,row,MenuWide,Line,LandInk.Rust,.2);
                LandInk.Box(pen,x+6,row+2.5,12,12,LandInk.Ink); LandInk.Box(pen,x+7,row+3.5,10,10,kind ? colour : LandInk.Paper);
                LandInk.Text(pen,kind ? LandPage.Kind(e) : LandPage.Say("rub"),x+25,row+13,12.5,LandInk.Ink,MenuWide-30,View.Zones.All.FirstOrDefault(z=>z.Id==menuZone)?.Kind==e);
            }
        }
        // True when the click was for the menu, or closed it.
        bool Pressed(double x,double y)
        {
            if (menu is not { } at) return false;
            var (a,b)=Corner(at); menu=null;
            int n=(int)Math.Floor((y-b-Line-2)/Line);
            if (x<a || x>=a+MenuWide || n<0 || n>=Entries.Length) return true;
            string e=Entries[n]; bool rub=e==LandPage.Rub;
            if (menuBox!=null) page.Zone(rub ? "" : e,menuBox); else if (rub) page.Drop(menuZone); else page.Turn(menuZone,e);
            return true;
        }

        public override void OnMouseDownOnElement(ICoreClientAPI api,MouseEvent args)
        {
            args.Handled=true;
            if (View.Estate==null || !View.Shown) return;
            var (x,y)=In(args.X,args.Y);
            if (Pressed(x,y) || y>=H) return;
            var at=Block(x,y);
            if (args.Button==EnumMouseButton.Right && View.Draws)
            {
                bool marked=page.Box is { } b && at.X>=Math.Min(b[0],b[2]) && at.X<=Math.Max(b[0],b[2]) && at.Z>=Math.Min(b[1],b[3]) && at.Z<=Math.Max(b[1],b[3]);
                if (marked || View.Zones.At(at.X,at.Z)!=null) { (menu,menuBox,menuZone)=((x,y),marked ? page.Box : null,marked ? 0 : View.Zones.At(at.X,at.Z).Id); return; }
            }
            moved=false;
            if (args.Button==EnumMouseButton.Left && page.Tool!=LandPage.Look) { from=to=at; return; }
            grabbed=View.Block(x,y,W,H);
        }
        public override void OnMouseMove(ICoreClientAPI api,MouseEvent args)
        {
            var (x,y)=In(args.X,args.Y);
            if (from!=null) { to=Block(Math.Clamp(x,0,W-1),Math.Clamp(y,0,H-1)); args.Handled=true; }
            if (grabbed is not { } held) return;
            var (a,b)=View.Paper(held.X,held.Z,W,H);
            if (!moved && Math.Abs(a-x)+Math.Abs(b-y)<4) return; // A hand is never quite still.
            moved=true; View.Grab(held.X,held.Z,x,y,W,H); args.Handled=true;
        }
        public override void OnMouseUp(ICoreClientAPI api,MouseEvent args)
        {
            if (from is { } start) { from=null; page.Draw(new[] {start.X,start.Z,to.X,to.Z}); args.Handled=true; return; }
            if (grabbed is not { } held) return;
            grabbed=null; args.Handled=true;
            if (!moved && args.Button==EnumMouseButton.Left) page.Choose((int)Math.Floor(held.X),(int)Math.Floor(held.Z));
        }
        public override void OnMouseWheel(ICoreClientAPI api,MouseWheelEventArgs args)
        {
            var (x,y)=In(api.Input.MouseX,api.Input.MouseY);
            if (View.Estate==null || x<0 || y<0 || x>=W || y>=H) return;
            menu=null; View.Zoom(Math.Pow(1.25,Math.Sign(args.deltaPrecise)),x,y,W,H);
            args.SetHandled();
        }

        public override void Dispose() { base.Dispose(); picture?.Dispose(); ground?.Dispose(); ground=null; }
    }
}
