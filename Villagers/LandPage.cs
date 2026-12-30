using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // The page with the map of the land: what lies and stands there from above, the border, and the zones that a player draws.
    // On the left is the paper, on the right the list of zones and what somebody has clicked on.
    internal sealed class LandPage
    {
        internal const string Look="look", Mark="mark", Rub="rub"; // Move the paper, mark a box, take a zone away. Everything else that somebody can hold is a kind of zone.
        internal static readonly string[] Tools=new[] {Look,Mark}.Concat(Zones.Kinds).Append(Rub).ToArray();
        const int Side=214;
        readonly ICoreClientAPI api; readonly Action again; readonly Action<int> plan;
        internal string Tool=Look;
        internal int[] Box; // What is marked: x and z of two corners.
        internal LandPlace Chosen; internal int ZoneId; internal (int X,int Z)? Plot; // What they clicked on. A plot is land that is not theirs.
        int chest; float stale; (int X,int Z) clicked; // The chest that they look at, and when the server tells anew what lies there.
        string drawn="", typed; float wait; MapReply known; LandPlace[] shapes=Array.Empty<LandPlace>(); int turn=-1;
        internal int Shape { get; private set; } // Goes on with every change of what stands there.

        // Plan opens the floor plan of a building.
        internal LandPage(ICoreClientAPI api,Action again,Action<int> plan) { this.api=api; this.again=again; this.plan=plan; }

        internal int Wide => Math.Clamp((int)(api.Render.FrameWidth/RuntimeEnv.GUIScale)-110,640,940);
        internal int High => Math.Clamp((int)(api.Render.FrameHeight/RuntimeEnv.GUIScale)-216,336,600);
        int Paper => Wide-Side-12;
        MapChannel Channel => MapChannel.On(api.World.Player.Entity);
        internal LandView View => Channel.Land;
        internal static string Say(string key,params object[] with) => Lang.Get("kinandcraft:land-"+key,with);
        internal static string Kind(string kind) => Lang.Get("kinandcraft:zone-"+kind);

        internal void Open() { Channel.Survey(api); Channel.Ask(api); wait=.3f; Box=null; }

        // The buildings of the villagers, and those that a player has built, which only the map of the rooms knows.
        MapReply Rooms => Channel.Reply is { } r && View.Inside && r.Id==View.Id ? r : null;
        internal LandPlace[] Shapes
        {
            get
            {
                if (turn==View.Turn && ReferenceEquals(known,Rooms)) return shapes;
                (turn,known)=(View.Turn,Rooms); Shape++; said.Clear();
                var more=new List<LandPlace>();
                foreach (var b in known?.Buildings ?? Array.Empty<MapBuilding>())
                {
                    var cells=Ground(b); if (cells.Any(c=>View.Place(c.X,c.Z) is { State: not "planned" })) continue;
                    more.Add(new("found:"+b.Id,"stands",cells.GroupBy(c=>c.Z).SelectMany(g=>g.Select(c=>c.X).Distinct().OrderBy(x=>x).SelectMany(x=>new[] {x,g.Key,1})).ToArray()));
                }
                shapes=View.Places.Concat(more).ToArray();
                return shapes;
            }
        }
        // With its walls.
        static (int X,int Z)[] Ground(MapBuilding b) => b.Rooms.SelectMany(FloorPlan.Cells).SelectMany(c=>from x in Enumerable.Range(-1,3) from z in Enumerable.Range(-1,3) select (c.X+x,c.Z+z)).Distinct().ToArray();
        internal LandPlace At(int x,int z) => Shapes.Where(s=>s.Cells.Contains((x,z))).OrderBy(s=>s.State=="planned").ThenBy(s=>s.Rows.Length).FirstOrDefault();
        readonly Dictionary<LandPlace,(MapBuilding B,string Title)> said=new(ReferenceEqualityComparer.Instance); // Until something there changes.
        (MapBuilding B,string Title) Said(LandPlace p)
        {
            _=Shapes;
            if (said.TryGetValue(p,out var known)) return known;
            var b=Find(p);
            return said[p]=(b,b!=null ? MapText.Title(b) : Lang.HasTranslation("kinandcraft:land-is-"+Code(p.Plan)) ? Say("is-"+Code(p.Plan)) : Say("is-other"));
        }
        MapBuilding Building(LandPlace p) => Said(p).B;
        MapBuilding Find(LandPlace p)
        {
            if (Rooms is not { } r || p.State=="planned") return null;
            var cells=p.Cells.ToHashSet();
            return r.Buildings.Select(b=>(b,In:b.Rooms.SelectMany(FloorPlan.Cells).Count(c=>cells.Contains((c.X,c.Z))))).Where(b=>b.In>0).OrderByDescending(b=>b.In).FirstOrDefault().b;
        }
        internal string Title(LandPlace p) => Said(p).Title;
        static string Code(string plan) => (plan ?? "home").Replace(' ','-');
        // What it is mainly for. It has the colour of the zone where it belongs.
        internal static string For(LandPlace p) => Ringwork.OfWall(p.Plan) ? Zones.Defence : p.Plan==PondPlan.Name ? Zones.Fields : p.Plan.StartsWith("found:") ? Zones.Homes : Zones.For(p.Plan);

        internal void Whole() => View.Whole();
        internal bool May(string tool) => tool==Look || View.Draws;
        internal void Take(string tool) { if (!May(tool)) return; Tool=tool; if (tool!=Mark) Box=null; Later(); }
        // A box that somebody has drawn with what they hold.
        internal void Draw(int[] box)
        {
            if (Tool==Mark) { Box=box; (Chosen,ZoneId,Plot)=(null,0,null); Later(); }
            else if (Tool!=Look && View.Draws) Zone(Tool==Rub ? "" : Tool,box);
        }
        internal void Zone(string kind,int[] box) { Channel.Survey(api,"zone",kind,box); Box=null; wait=.2f; }
        internal void Turn(int id,string kind) { Channel.Survey(api,"turn",kind,null,id); wait=.2f; }
        internal void Drop(int id) { Channel.Survey(api,"drop",null,null,id); wait=.2f; }
        internal void Choose(int x,int z)
        {
            Plot=View.Estate.Has(x,z) ? null : Estate.Plot(x,z);
            Chosen=Plot==null ? At(x,z) : null; ZoneId=Chosen==null && Plot==null ? View.Zones.At(x,z)?.Id ?? 0 : 0; Box=null; typed=null; View.NoGoods(); chest=0; clicked=(x,z); stale=0; Later();
        }
        internal void Keeps(LandChest c,string kind) { Channel.Survey(api,"keeps",kind,new[] {c.X,c.Y,c.Z}); wait=.2f; }
        internal static string Goods(string kind) => Lang.Get("kinandcraft:goods-"+kind);
        internal void Buy((int X,int Z) plot) { Channel.Survey(api,"buy",null,new[] {plot.X,plot.Z}); wait=.2f; }
        int Money => Membership.Money(api.World.Player);
        bool Rich => api.World.Player.WorldData.CurrentGameMode==Vintagestory.API.Common.EnumGameMode.Creative || Money>=View.Price;
        internal bool Later() { KeepName(); again(); return true; }
        internal void KeepName()
        {
            if (typed==null || View.Zones.All.FirstOrDefault(z=>z.Id==ZoneId) is not { } z) { typed=null; return; }
            string now=typed.Trim(); typed=null;
            if (now!=(z.Name ?? "")) { Channel.Survey(api,"call",null,null,z.Id,now); wait=.2f; }
        }

        // Asks for what is new, and says whether the page has to be written anew. The paper draws itself.
        internal bool Changed(GuiComposer composer,float dt)
        {
            // What they clicked on is another one after each change, in the same place.
            if (Chosen!=null && !Shapes.Any(s=>ReferenceEquals(s,Chosen))) Chosen=Shapes.FirstOrDefault(s=>s.Rows.Length>1 && s.Rows[0]==Chosen.Rows[0] && s.Rows[1]==Chosen.Rows[1]);
            if (Plot is { } bought && View.Estate?.Plots.Contains(bought)==true) Plot=null;
            if (Chosen!=null && View.Inside && (stale-=dt)<0) { stale=3; Channel.Survey(api,"goods",null,new[] {clicked.X,clicked.Z}); }
            if ((wait-=dt)<0) { wait=View.More ? .3f : 1; Channel.Survey(api); if (Channel.Reply==null || !Channel.Waiting) Channel.Ask(api); }
            return Shown()!=drawn && composer?.GetElement("zonename") is not GuiElementTextInput { HasFocus: true };
        }
        string Shown()
        {
            var z=View.Zones.All.FirstOrDefault(o=>o.Id==ZoneId);
            return string.Join(";",View.Goods.Select(g=>$"{g.X}{g.Y}{g.Z}{g.Set}{g.Leads}{g.Empty}{string.Join(",",g.Kinds.OrderBy(k=>k.Key).Select(k=>k.Key+k.Value))}"))+$"{chest}{View.Sorts}{View.Id}|{View.Estate!=null}|{View.Draws}|{View.Inside}|{View.Problem}|{View.Estate?.Plots.Count}|{View.Due}|{View.Bought}{View.Buys}{View.Price}|{Plot}{(Plot==null ? 0 : Money)}|{z?.Kind}{z?.Name}{z?.Size}|{(Chosen==null ? "" : Title(Chosen)+Chosen.State+string.Join('/',About(Chosen)))}|{(Box==null ? "" : string.Join(',',Box))}|{Tool}";
        }
        internal void Composed(GuiComposer composer) { if (composer.GetElement("zonename") is GuiElementTextInput field) { field.SetValue(View.Zones.All.FirstOrDefault(z=>z.Id==ZoneId)?.Name ?? ""); typed=null; } }

        IEnumerable<string> About(LandPlace p)
        {
            yield return Say(p.State);
            if (Building(p) is not { } b) yield break;
            yield return b.Rooms.Length==1 ? Lang.Get("kinandcraft:map-rooms-one")+"." : Lang.Get("kinandcraft:map-rooms",b.Rooms.Length)+".";
            foreach (string line in MapText.Users(b.Rooms.SelectMany(r=>r.Lives).Distinct().ToArray(),b.Rooms.SelectMany(r=>r.Works).Distinct().ToArray(),b.Rooms.Sum(r=>r.Beds))) yield return line;
            foreach (var lack in b.Rooms.Where(r=>r.Lacks.Length>0).Take(1)) foreach (string line in MapText.About(lack).TakeLast(1)) yield return line;
        }

        internal void Compose(GuiComposer to,ElementBounds under)
        {
            drawn=Shown();
            var small=ChronicleBook.Letter(true); var bold=ChronicleBook.Letter(false,true);
            if (View.Estate==null) { to.AddStaticText(View.Problem=="village" ? Lang.Get("kinandcraft:map-village") : Say("wait"),ChronicleBook.Letter(),ElementBounds.Fixed(0,16,Wide,60).FixedUnder(under)); return; }
            if (!May(Tool)) Tool=Look;
            to.AddInteractiveElement(new LandPaper(api,ElementBounds.Fixed(0,10,Paper,High).FixedUnder(under),this),"land");
            double x=Paper+12, y=8;
            ElementBounds At(double from,double wide,double high) => ElementBounds.Fixed(x+from,y,wide,high).FixedUnder(under);
            void Text(string text,CairoFont font)
            {
                if (text=="") return;
                double high=api.Gui.Text.GetMultilineTextHeight(font,text,GuiElement.scaled(Side))/RuntimeEnv.GUIScale+4;
                to.AddStaticText(text,font,At(0,Side,high)); y+=high;
            }
            Text(Say(View.Draws ? "tools" : "colours"),bold);
            double list=Tools.Length*LandTools.Row;
            to.AddInteractiveElement(new LandTools(api,At(0,Side,list),this),"zones"); y+=list+6;
            if (View.Problem is { } no) Text(Say("no-"+no),small);
            if (Box is { } box) Text(Say("marked",Math.Abs(box[2]-box[0])+1,Math.Abs(box[3]-box[1])+1),small);
            else if (Plot is { } plot)
            {
                Text(Say("foreign"),bold);
                bool beside=View.Estate.Touches(plot);
                Text(!beside ? Say("no-apart") : View.Buys ? Say("price",View.Price)+" "+Say("money",Money) : View.Inside ? Say("no-buyer") : Say("price",View.Price),small);
                if (beside && View.Buys && Rich) { to.AddSmallButton(Say("buy",View.Price),()=>{ Buy(plot); return true; },At(0,Side,25),EnumButtonStyle.Small,"buyland"); y+=31; }
            }
            else if (Chosen is { } place)
            {
                Text(Title(place),bold); Text(string.Join("\n",About(place)),small);
                if (View.Goods.Length>0)
                {
                    var all=View.Goods; chest=Math.Clamp(chest,0,all.Length-1); var one=all[chest];
                    if (all.Length>1)
                    {
                        Text(Say("goods-all",all.Length,all.Sum(c=>c.Empty))+" "+string.Join(", ",all.SelectMany(c=>c.Kinds).GroupBy(k=>k.Key).OrderByDescending(g=>g.Sum(k=>k.Value)).Take(5).Select(g=>Goods(g.Key)+" "+g.Sum(k=>k.Value))),small);
                        to.AddDropDown(all.Select((_,n)=>n.ToString()).ToArray(),all.Select((c,n)=>Say("chest",n+1,c.Leads==null ? Say("chest-empty") : Goods(c.Leads))).ToArray(),chest,(value,_)=>{ chest=int.Parse(value); Later(); },At(0,Side,27),CairoFont.WhiteSmallText(),"goodschest"); y+=32;
                    }
                    Text(one.Kinds.Count==0 ? Say("chest-free",one.Empty) : string.Join(", ",one.Kinds.OrderByDescending(k=>k.Value).Take(4).Select(k=>Goods(k.Key)+" "+k.Value))+". "+Say("chest-free",one.Empty),small);
                    if (View.Sorts)
                    {
                        var kinds=new[] {"",Sorting.Any}.Concat(Sorting.Kinds).ToArray();
                        to.AddDropDown(kinds,kinds.Select(k=>k=="" ? Say("chest-own") : Goods(k)).ToArray(),Math.Max(0,Array.IndexOf(kinds,one.Set ?? "")),(value,_)=>Keeps(one,value),At(0,Side,27),CairoFont.WhiteSmallText(),"goodskind"); y+=32;
                    }
                }
                if (Building(place) is { } b) { to.AddSmallButton(Say("plan"),()=>{ plan(b.Id); return true; },At(0,Side,25),EnumButtonStyle.Small,"plan"); y+=31; }
            }
            else if (View.Zones.All.FirstOrDefault(z=>z.Id==ZoneId) is { } zone)
            {
                Text(Kind(zone.Kind),bold); Text(Say("size",zone.Size),small);
                if (View.Draws)
                {
                    to.AddTextInput(At(0,Side,27),t=>typed=t,ChronicleBook.Letter(),"zonename"); to.GetTextInput("zonename").SetMaxLength(Zones.LongestName); y+=32;
                    to.AddSmallButton(Say("keep"),Later,At(0,(Side-6)/2,25),EnumButtonStyle.Small,"keepname");
                    to.AddSmallButton(Say("drop"),()=>{ Drop(zone.Id); return true; },At((Side+6)/2,(Side-6)/2,25),EnumButtonStyle.Small,"dropzone"); y+=31;
                }
                else Text(zone.Name ?? "",small);
            }
            else Text(Say(View.Draws ? "hint" : View.Inside ? "hint-look" : "hint-guest")+"\n"+(View.Due>View.Estate.Plots.Count ? Say("grows",View.Estate.Plots.Count,View.Due) : Say("plots",View.Estate.Plots.Count))+(View.Bought>0 ? " "+Say("bought",View.Bought) : "")+(View.Buys ? "\n"+Say("hint-buy") : ""),small);
        }
    }
}
