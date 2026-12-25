using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;

namespace VillageSample
{
    // #217. The rooms of a building sorted by floors, and where everything on a floor is.
    internal sealed class FloorPlan
    {
        internal readonly MapBuilding Building;
        internal readonly (int Level,MapRoom[] Rooms)[] Floors;
        internal FloorPlan(MapBuilding b)
        {
            Building=b;
            var floors=new List<(int Level,List<MapRoom> Rooms)>();
            foreach (var r in b.Rooms.OrderBy(Level).ThenBy(r=>r.Id))
                if (floors.Count>0 && Level(r)-floors[^1].Level<2) floors[^1].Rooms.Add(r); else floors.Add((Level(r),new() {r}));
            Floors=floors.Select(f=>(f.Level,f.Rooms.ToArray())).ToArray();
        }
        // The height that most of its floor has. A step or a pit does not make another floor.
        static int Level(MapRoom r) => r.Rows.Where((_,n)=>n%4==1).Select((y,n)=>(Y:y,Long:r.Rows[n*4+3])).GroupBy(p=>p.Y).OrderByDescending(g=>g.Sum(p=>p.Long)).ThenBy(g=>g.Key).First().Key;
        internal static IEnumerable<Cell> Cells(MapRoom r) { for (int n=0;n+3<r.Rows.Length;n+=4) for (int x=0;x<r.Rows[n+3];x++) yield return new(r.Rows[n]+x,r.Rows[n+1],r.Rows[n+2]); }
        // The floor where most people come in.
        internal int Entry
        {
            get
            {
                var out_=Building.Ways.Where(w=>w.What=="door").Select(w=>w.Y).GroupBy(y=>y).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key).FirstOrDefault()?.Key;
                int at=out_ is { } y ? Array.FindIndex(Floors,f=>Math.Abs(f.Level-y)<2) : 0;
                return Math.Max(at,0);
            }
        }
        internal bool On(int floor,int y) => y>=Floors[floor].Level-1 && (floor+1>=Floors.Length || y<Floors[floor+1].Level-1);
    }

    // Draws one floor from above, north up. A click chooses a room.
    internal sealed class PlanDrawing : GuiElement
    {
        // Living, food, work, storage, community and farm.
        internal static readonly Dictionary<string,(double R,double G,double B)> Colours=new()
        {
            ["living"]=(.80,.64,.36), ["food"]=(.76,.42,.27), ["work"]=(.42,.53,.62), ["storage"]=(.55,.43,.31), ["community"]=(.55,.45,.66), ["farm"]=(.47,.60,.31), ["none"]=(.55,.53,.48)
        };
        readonly FloorPlan plan; readonly int floor; readonly int chosen; readonly Action<MapRoom> choose; readonly System.Func<string,string> group; readonly Cell? me;
        readonly Dictionary<(int X,int Z),MapRoom> cells=new();
        LoadedTexture picture; double unit, left, top; int west, north;

        internal PlanDrawing(ICoreClientAPI api,ElementBounds bounds,FloorPlan plan,int floor,int chosen,System.Func<string,string> group,Cell? me,Action<MapRoom> choose) : base(api,bounds)
        {
            (this.plan,this.floor,this.chosen,this.group,this.me,this.choose)=(plan,floor,chosen,group,me,choose);
            picture=new(api);
            foreach (var r in plan.Floors[floor].Rooms) foreach (var c in FloorPlan.Cells(r)) cells.TryAdd((c.X,c.Z),r);
        }

        public override void ComposeElements(Context ctx,ImageSurface surface)
        {
            Bounds.CalcWorldBounds();
            EmbossRoundRectangleElement(ctx,Bounds,true);
            int wide=(int)Bounds.InnerWidth, high=(int)Bounds.InnerHeight;
            using var paper=new ImageSurface(Format.Argb32,wide,high);
            using var pen=new Context(paper);
            Draw(pen,wide,high);
            generateTexture(paper,ref picture);
        }

        void Draw(Context ctx,int wide,int high)
        {
            // The front door has an arrow outside.
            var front=plan.Building.Doors.Take(1).FirstOrDefault(d=>plan.On(floor,d.Y) && d.Side!="open");
            west=cells.Keys.Min(c=>c.X)-1; north=cells.Keys.Min(c=>c.Z)-1;
            int east=cells.Keys.Max(c=>c.X)+1, south=cells.Keys.Max(c=>c.Z)+1;
            if (front!=null) (west,north,east,south)=(Math.Min(west,front.OutX),Math.Min(north,front.OutZ),Math.Max(east,front.OutX),Math.Max(south,front.OutZ));
            int across=east-west+1, down=south-north+1;
            unit=Math.Min(Math.Min((wide-scaled(16))/across,(high-scaled(16))/down),scaled(34));
            left=(wide-unit*across)/2; top=(high-unit*down)/2;
            double X(double x) => left+(x-west)*unit;
            double Z(double z) => top+(z-north)*unit;
            void Box(double x,double z,double w,double d) => ctx.Rectangle(X(x),Z(z),w*unit,d*unit);

            // Walls and fences go around the floors.
            var ways=plan.Building.Ways.Where(w=>plan.On(floor,w.Y)).ToLookup(w=>(w.X,w.Z),w=>w.What);
            var edge=new Dictionary<(int X,int Z),string>();
            foreach (var ((x,z),r) in cells)
                for (int dx=-1;dx<2;dx++) for (int dz=-1;dz<2;dz++)
                    if (!cells.ContainsKey((x+dx,z+dz)) && r.Cover!="shelter" && (!edge.TryGetValue((x+dx,z+dz),out var known) || known=="yard")) edge[(x+dx,z+dz)]=r.Cover;
            foreach (var ((x,z),cover) in edge)
            {
                if (ways.Contains((x,z))) continue;
                if (cover=="yard") { ctx.SetSourceRGBA(.42,.32,.20,.9); Box(x+.3,z+.3,.4,.4); ctx.Fill(); continue; }
                ctx.SetSourceRGBA(.20,.15,.11,1); Box(x,z,1,1); ctx.Fill();
            }
            foreach (var ((x,z),r) in cells)
            {
                var (red,green,blue)=Colours[group(MapText.What(r))];
                double light=(x+z)%2==0 ? 1 : .94;
                ctx.SetSourceRGBA(red*light,green*light,blue*light,1); Box(x,z,1.02,1.02); ctx.Fill();
                if (r.Cover!="closed") // The sky or a wall is open here.
                {
                    ctx.SetSourceRGBA(1,1,1,.16); ctx.LineWidth=scaled(1); ctx.MoveTo(X(x),Z(z+1)); ctx.LineTo(X(x+1),Z(z)); ctx.Stroke();
                }
                if (r.Keep) { ctx.SetSourceRGBA(.55,.08,.05,.55); ctx.LineWidth=scaled(2); ctx.MoveTo(X(x),Z(z)); ctx.LineTo(X(x+1),Z(z+1)); ctx.Stroke(); }
            }
            foreach (var way in plan.Building.Ways.Where(w=>plan.On(floor,w.Y)))
            {
                if (way.What is "stairs" or "ladder")
                {
                    ctx.SetSourceRGBA(.24,.17,.11,.9);
                    for (int n=0;n<4;n++) { Box(way.X+.1,way.Z+.08+n*.24,.8,.13); ctx.Fill(); }
                    continue;
                }
                bool along=cells.ContainsKey((way.X-1,way.Z)) || cells.ContainsKey((way.X+1,way.Z)); // It leads east and west.
                ctx.SetSourceRGBA(.78,.68,.50,1); Box(way.X,way.Z,1,1); ctx.Fill();
                if (way.What!="door") continue;
                ctx.SetSourceRGBA(.40,.24,.12,1); if (along) Box(way.X+.36,way.Z,.28,1); else Box(way.X,way.Z+.36,1,.28); ctx.Fill();
            }
            if (front!=null)
            {
                double x=X(front.OutX+.5), z=Z(front.OutZ+.5), dx=(front.X-front.OutX)*unit*.38, dz=(front.Z-front.OutZ)*unit*.38;
                ctx.MoveTo(x+dx,z+dz); ctx.LineTo(x-dx-dz,z-dz+dx); ctx.LineTo(x-dx+dz,z-dz-dx); ctx.ClosePath();
                ctx.SetSourceRGBA(.96,.80,.36,1); ctx.FillPreserve(); ctx.SetSourceRGBA(.20,.15,.11,1); ctx.LineWidth=scaled(1.5); ctx.Stroke();
            }
            foreach (var r in plan.Floors[floor].Rooms) foreach (var t in r.Things) Thing(ctx,t.What,X(t.X),Z(t.Z));

            foreach (var gap in plan.Building.Gaps.Where(g=>g.Y>=plan.Floors[floor].Level && (floor+1>=plan.Floors.Length || g.Y<plan.Floors[floor+1].Level)))
            {
                ctx.SetSourceRGBA(.86,.12,.08,1); ctx.LineWidth=scaled(3);
                ctx.Arc(X(gap.X+.5),Z(gap.Z+.5),unit*.55,0,Math.PI*2); ctx.Stroke();
            }
            // The chosen room has a bright line around it.
            ctx.SetSourceRGBA(1,.95,.75,1); ctx.LineWidth=scaled(2.5);
            foreach (var ((x,z),r) in cells.Where(c=>c.Value.Id==chosen))
            {
                bool Other(int dx,int dz) => !cells.TryGetValue((x+dx,z+dz),out var next) || next.Id!=r.Id;
                if (Other(0,-1)) { ctx.MoveTo(X(x),Z(z)); ctx.LineTo(X(x+1),Z(z)); }
                if (Other(0,1)) { ctx.MoveTo(X(x),Z(z+1)); ctx.LineTo(X(x+1),Z(z+1)); }
                if (Other(-1,0)) { ctx.MoveTo(X(x),Z(z)); ctx.LineTo(X(x),Z(z+1)); }
                if (Other(1,0)) { ctx.MoveTo(X(x+1),Z(z)); ctx.LineTo(X(x+1),Z(z+1)); }
                ctx.Stroke();
            }
            foreach (var r in plan.Floors[floor].Rooms) Label(ctx,r,X,Z);
            if (me is { } m && plan.On(floor,m.Y) && m.X>=west && m.X<west+across && m.Z>=north && m.Z<north+down)
            {
                ctx.SetSourceRGBA(0,0,0,.8); ctx.Arc(X(m.X+.5),Z(m.Z+.5),unit*.3,0,Math.PI*2); ctx.Fill();
                ctx.SetSourceRGBA(1,1,1,1); ctx.Arc(X(m.X+.5),Z(m.Z+.5),unit*.2,0,Math.PI*2); ctx.Fill();
            }
        }

        // What stands in a room, as small signs that differ in colour and form.
        void Thing(Context ctx,string what,double x,double z)
        {
            void Fill(double r,double g,double b,double from,double size) { ctx.SetSourceRGBA(r,g,b,.95); RoundRectangle(ctx,x+unit*from,z+unit*from,unit*size,unit*size,unit*.12); ctx.Fill(); }
            void Disc(double r,double g,double b,double size) { ctx.SetSourceRGBA(r,g,b,.95); ctx.Arc(x+unit/2,z+unit/2,unit*size,0,Math.PI*2); ctx.Fill(); }
            switch (what)
            {
                case "bed": Fill(.93,.90,.82,.08,.84); ctx.SetSourceRGBA(.62,.20,.16,.95); RoundRectangle(ctx,x+unit*.08,z+unit*.42,unit*.84,unit*.5,unit*.1); ctx.Fill(); break;
                case "table": Fill(.66,.47,.27,.05,.9); break;
                case "chair": Disc(.70,.52,.31,.22); break;
                case "barrel" or "vessel": Disc(.36,.24,.14,.38); Disc(.58,.41,.25,.26); break;
                case "fire" or "forge" or "oven" or "bloomery" or "pit" or "kiln": Disc(.18,.16,.15,.44); Disc(.93,.48,.13,.26); break;
                case "anvil" or "quern" or "press" or "churn" or "boiler" or "condenser" or "altar": Fill(.17,.18,.20,.14,.72); break;
                case "soil": Fill(.29,.20,.13,.04,.92); break;
                case "planter" or "skep" or "trough" or "manger" or "henbox": Fill(.44,.36,.16,.16,.68); break;
                case "lamp" or "painting" or "tapestry" or "banner" or "antlers" or "plaque" or "shelf" or "rack": break; // They hang over other things.
                default: Fill(.34,.22,.12,.12,.76); ctx.SetSourceRGBA(.80,.66,.36,1); ctx.Rectangle(x+unit*.42,z+unit*.42,unit*.16,unit*.2); ctx.Fill(); break;
            }
        }

        void Label(Context ctx,MapRoom r,System.Func<double,double> X,System.Func<double,double> Z)
        {
            var here=FloorPlan.Cells(r).ToArray();
            double x0=X(here.Min(c=>c.X)), x1=X(here.Max(c=>c.X)+1), middle=Z((here.Min(c=>c.Z)+here.Max(c=>c.Z)+1)/2.0);
            string name=r.Name ?? MapText.Kind(MapText.What(r));
            ctx.SelectFontFace(GuiStyle.StandardFontName,FontSlant.Normal,FontWeight.Bold);
            for (double size=scaled(14);size>=scaled(9);size-=scaled(1))
            {
                ctx.SetFontSize(size);
                var words=name.Split(' '); var lines=new List<string> {words[0]};
                foreach (string w in words.Skip(1)) if (ctx.TextExtents(lines[^1]+" "+w).Width<=x1-x0-scaled(4)) lines[^1]+=" "+w; else lines.Add(w);
                if (size>scaled(9) && (lines.Any(l=>ctx.TextExtents(l).Width>x1-x0) || lines.Count*size*1.15>Z(here.Max(c=>c.Z)+1)-Z(here.Min(c=>c.Z)))) continue;
                for (int n=0;n<lines.Count;n++)
                {
                    double x=(x0+x1)/2-ctx.TextExtents(lines[n]).Width/2, y=middle+(n-(lines.Count-1)/2.0)*size*1.15+size*.35;
                    ctx.MoveTo(x,y); ctx.TextPath(lines[n]);
                    ctx.SetSourceRGBA(.07,.05,.03,.85); ctx.LineWidth=scaled(3); ctx.LineJoin=LineJoin.Round; ctx.StrokePreserve();
                    ctx.SetSourceRGBA(1,.97,.88,1); ctx.Fill();
                }
                return;
            }
        }

        public override void RenderInteractiveElements(float dt) => api.Render.Render2DTexturePremultipliedAlpha(picture.TextureId,Bounds.renderX,Bounds.renderY,Bounds.InnerWidth,Bounds.InnerHeight);

        public override void OnMouseDownOnElement(ICoreClientAPI api,MouseEvent args)
        {
            base.OnMouseDownOnElement(api,args);
            var at=((int)Math.Floor((args.X-Bounds.absX-left)/unit)+west,(int)Math.Floor((args.Y-Bounds.absY-top)/unit)+north);
            args.Handled=true;
            choose(cells.TryGetValue(at,out var room) ? room : null);
        }

        // Where a room is on the screen, for trials.
        internal (int X,int Y)? Spot(int room)
        {
            if (!cells.Any(c=>c.Value.Id==room)) return null;
            var c=cells.Where(c=>c.Value.Id==room).Select(c=>c.Key).OrderBy(c=>c).ElementAt(cells.Count(c=>c.Value.Id==room)/2);
            return ((int)(Bounds.absX+left+(c.X-west+.5)*unit),(int)(Bounds.absY+top+(c.Z-north+.5)*unit));
        }

        public override void Dispose() { base.Dispose(); picture?.Dispose(); }
    }
}
