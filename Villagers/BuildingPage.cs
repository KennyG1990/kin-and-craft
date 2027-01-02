using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #217 and #218. The second page of the village window: every building, its floor plan, and what the player calls it.
    internal sealed class BuildingPage : IDisposable
    {
        const int Listed=154, Side=210, Row=33;
        int Plan => Math.Clamp((int)(api.Render.FrameWidth/RuntimeEnv.GUIScale)-Listed-Side-102,302,470);
        int PlanHigh => Math.Clamp((int)(api.Render.FrameHeight/RuntimeEnv.GUIScale)-254,224,330);
        int Most => Math.Clamp(PlanHigh/Row,6,10);
        internal int Wide => Listed+12+Plan+12+Side;
        internal int High => 12+PlanHigh+36;
        readonly ICoreClientAPI api; readonly Action again; readonly RoomKinds kinds; readonly MapOverlay overlay;
        int building, room, floor=-1, first; string named; MapReply shown;

        internal BuildingPage(ICoreClientAPI api,Action again)
        {
            this.api=api; this.again=again;
            kinds=new(api.Assets.Get("kinandcraft:config/villagerrooms.json").ToText());
            overlay=new(api,Group);
        }

        string Group(string kind) => kind==null ? "none" : kinds.Group(kind) ?? "none";
        MapChannel Channel => MapChannel.On(api.World.Player.Entity);
        MapReply Reply => Channel.Reply;
        MapBuilding[] Buildings => Reply?.Buildings ?? Array.Empty<MapBuilding>();
        MapBuilding Chosen => Buildings.FirstOrDefault(b=>b.Id==building);
        MapRoom Room => Chosen?.Rooms.FirstOrDefault(r=>r.Id==room);

        // Opens at the building that the player stands in.
        internal void Open()
        {
            Channel.Ask(api); shown=null;
            Here();
        }
        void Here()
        {
            if (Chosen!=null || Buildings.Length==0) return;
            var me=api.World.Player.Entity.Pos.AsBlockPos;
            var near=Buildings.OrderBy(b=>b.Rooms.SelectMany(FloorPlan.Cells).Min(c=>Math.Abs(c.X-me.X)+Math.Abs(c.Z-me.Z)+2*Math.Abs(c.Y-me.Y))).First();
            Choose(near.Id);
            first=Math.Clamp(Array.IndexOf(Sorted(),near)-Most/2,0,Math.Max(0,Buildings.Length-Most));
        }
        void Choose(int id) { building=id; room=0; floor=-1; named=null; }
        // From the map of the land.
        internal void Show(int id) { Choose(id); first=Math.Clamp(Array.FindIndex(Sorted(),b=>b.Id==id)-Most/2,0,Math.Max(0,Buildings.Length-Most)); }

        internal bool News => Reply!=null && !ReferenceEquals(Reply,shown);
        // Something that is new since it was drawn. Not while somebody types.
        internal bool Changed(GuiComposer composer)
        {
            if (Reply==null || !Channel.Waiting) Channel.Ask(api);
            if (ReferenceEquals(Reply,shown)) return false;
            if (composer?.GetElement("name") is GuiElementTextInput { HasFocus: true } || composer?.GetElement("use") is GuiElementDropDown { listMenu.IsOpened: true } ||
                composer?.GetElement("front") is GuiElementDropDown { listMenu.IsOpened: true }) return false;
            Here();
            if (overlay.On) Overlay(overlay.Shown);
            return true;
        }

        MapBuilding[] Sorted() => Buildings.OrderBy(b=>b.Name==null).ThenBy(MapText.Title,StringComparer.CurrentCulture).ThenBy(b=>b.Id).ToArray();

        internal void Compose(GuiComposer to,ElementBounds under)
        {
            shown=Reply;
            var small=ChronicleBook.Letter(true); var normal=ChronicleBook.Letter();
            string problem=Reply?.Problem is "village" ? Lang.Get("kinandcraft:map-"+Reply.Problem) : Reply==null ? Lang.Get("kinandcraft:map-look") : Buildings.Length==0 ? Lang.Get("kinandcraft:map-none") : null;
            if (problem!=null) { to.AddStaticText(problem,normal,ElementBounds.Fixed(0,16,Wide,60).FixedUnder(under)); return; }

            var all=Sorted();
            // A building with a new name stands somewhere else in the list.
            if (renamed!=null && !ReferenceEquals(renamed,Reply))
            {
                int at=Array.FindIndex(all,b=>b.Id==building); renamed=null;
                if (at>=0 && (at<first || at>=first+Most)) first=at-Most/2;
            }
            first=Math.Clamp(first,0,Math.Max(0,all.Length-Most));
            for (int n=0;n<Math.Min(Most,all.Length-first);n++)
            {
                var b=all[first+n];
                to.AddToggleButton(Short(MapText.Title(b),18),CairoFont.WhiteDetailText(),on=>{ Choose(b.Id); Later(); },ElementBounds.Fixed(0,12+n*Row,Listed,Row-6).FixedUnder(under),"building"+n);
                to.GetToggleButton("building"+n).SetValue(b.Id==building);
            }
            if (all.Length>Most)
            {
                to.AddSmallButton("<",()=>{ first-=Most; return Later(); },ElementBounds.Fixed(0,16+Most*Row,40,24).FixedUnder(under),EnumButtonStyle.Small);
                to.AddSmallButton(">",()=>{ first+=Most; return Later(); },ElementBounds.Fixed(50,16+Most*Row,40,24).FixedUnder(under),EnumButtonStyle.Small);
            }
            if (Chosen is not { } chosen) return;

            var plan=new FloorPlan(chosen);
            if (floor<0 || floor>=plan.Floors.Length) floor=plan.Entry;
            var me=api.World.Player.Entity.Pos.AsBlockPos;
            var paper=ElementBounds.Fixed(Listed+12,12,Plan,PlanHigh).FixedUnder(under);
            to.AddInteractiveElement(new PlanDrawing(api,paper,plan,floor,room,Group,new Cell(me.X,me.Y,me.Z),r=>{ room=r?.Id==room ? 0 : r?.Id ?? 0; named=null; Later(); }),"plan");
            double below=12+PlanHigh+10;
            if (plan.Floors.Length>1)
            {
                to.AddStaticText(Lang.Get("kinandcraft:map-floor",floor+1,plan.Floors.Length),small,ElementBounds.Fixed(Listed+12,below+4,98,22).FixedUnder(under));
                to.AddSmallButton(Lang.Get("kinandcraft:map-up"),()=>{ floor=Math.Min(floor+1,plan.Floors.Length-1); return Later(); },ElementBounds.Fixed(Listed+111,below,47,24).FixedUnder(under),EnumButtonStyle.Small);
                to.AddSmallButton(Lang.Get("kinandcraft:map-down"),()=>{ floor=Math.Max(floor-1,0); return Later(); },ElementBounds.Fixed(Listed+162,below,57,24).FixedUnder(under),EnumButtonStyle.Small);
            }
            bool on=overlay.Shown==chosen.Id;
            to.AddSmallButton(Lang.Get(on ? "kinandcraft:map-hide" : "kinandcraft:map-show"),()=>{ if (on) overlay.Hide(); else Overlay(chosen.Id); return Later(); },ElementBounds.Fixed(Listed+12+Plan-91,below,91,24).FixedUnder(under),EnumButtonStyle.Small,"show");

            // What the player calls it. Without a chosen room this is about the whole building.
            double x=Listed+12+Plan+12, y=12; var r=Room;
            to.AddStaticText(r==null ? Lang.Get("kinandcraft:map-building") : MapText.Kind(MapText.What(r)),normal.Clone().WithWeight(Cairo.FontWeight.Bold),ElementBounds.Fixed(x,y,Side,24).FixedUnder(under)); y+=28;
            to.AddStaticText(Lang.Get("kinandcraft:map-name"),small,ElementBounds.Fixed(x,y,Side,20).FixedUnder(under)); y+=20;
            int id=r?.Id ?? chosen.Id; string name=(r==null ? chosen.Name : r.Name) ?? "";
            to.AddTextInput(ElementBounds.Fixed(x,y,Side,28).FixedUnder(under),text=>named=text,ChronicleBook.Letter(),"name"); y+=34;
            var input=to.GetTextInput("name"); input.SetMaxLength(MapBook.LongestName);
            typing=(id,name);
            input.Enabled=Reply.Mine; // Everybody else can look, and that is all.
            if (r!=null && Reply.Mine)
            {
                var uses=Reply.Uses.OrderBy(MapText.Kind,StringComparer.CurrentCulture).ToArray();
                string looks=Lang.Get("kinandcraft:map-auto",MapText.Kind(r.Kinds.FirstOrDefault()));
                to.AddStaticText(Lang.Get("kinandcraft:map-use"),small,ElementBounds.Fixed(x,y,Side,20).FixedUnder(under)); y+=20;
                ChronicleBook.Backdrop(to,ElementBounds.Fixed(x,y,Side,28).FixedUnder(under));
                to.AddDropDown(uses.Prepend("").ToArray(),uses.Select(MapText.Kind).Prepend(looks).ToArray(),Array.IndexOf(uses,r.Use)+1,(value,_)=>Say(r.Id,"use",value),ElementBounds.Fixed(x,y,Side,28).FixedUnder(under),CairoFont.WhiteDetailText(),"use"); y+=36;
                to.AddSwitch(keep=>Say(r.Id,"keep",keep ? "yes" : null),ElementBounds.Fixed(x,y,24,24).FixedUnder(under),"keep",24);
                to.AddStaticText(Lang.Get("kinandcraft:map-keep"),small,ElementBounds.Fixed(x+34,y+3,Side-34,22).FixedUnder(under)); y+=34;
            }
            else if (r==null && chosen.Doors.Length>1 && Reply.Mine)
            {
                // Without a choice of the player it is the door that guests would take.
                var doors=chosen.Doors; string Place(MapDoor d) => $"{d.X} {d.Y} {d.Z}";
                to.AddStaticText(Lang.Get("kinandcraft:map-front"),small,ElementBounds.Fixed(x,y,Side,20).FixedUnder(under)); y+=20;
                ChronicleBook.Backdrop(to,ElementBounds.Fixed(x,y,Side,28).FixedUnder(under));
                to.AddDropDown(doors.Select(Place).Prepend("").ToArray(),doors.Select(d=>MapText.Door(chosen,d)).Prepend(Lang.Get("kinandcraft:map-front-auto")).ToArray(),chosen.Picked ? 1 : 0,
                    (value,_)=>Say(chosen.Id,"front",value),ElementBounds.Fixed(x,y,Side,28).FixedUnder(under),CairoFont.WhiteDetailText(),"front"); y+=34;
            }
            var lines=r!=null ? MapText.About(r).Where(l=>l!=Lang.Get("kinandcraft:map-kept")).ToList() : About(chosen);
            if (r!=null && Underfoot(r) is { } ground) lines.Insert(lines.FindIndex(l=>l=="") is >=0 and var gap ? gap : lines.Count,ground);
            // Why the last label was not taken.
            if (Reply.Problem is { } no) lines.InsertRange(0,new[] {Lang.Get("kinandcraft:map-no-"+no),""});
            to.AddStaticText(string.Join("\n",lines),small,ElementBounds.Fixed(x,y,Side,12+PlanHigh+36-y).FixedUnder(under),"about");
        }
        (int Id,string Name) typing;
        MapReply renamed; // What was known when the last name was given.

        // #237. What the floor is made of. Animals and plants need no better one than earth, and a yard neither.
        string Underfoot(MapRoom r)
        {
            var map=api.World.BlockAccessor;
            var floor=FloorPlan.Cells(r).Select(c=>map.GetBlock(new BlockPos(c.X,c.Y-1,c.Z,0))).ToArray();
            int earth=floor.Count(Resident.Earth), of=floor.Length;
            if (of==0 || floor.All(b=>b.Id==0)) return null; // Too far away to see.
            if (earth>0)
            {
                string text=earth==of ? Lang.Get("kinandcraft:map-earth") : Lang.Get("kinandcraft:map-earth-part",earth,of);
                return kinds.Group(MapText.What(r))=="farm" || r.Cover!="closed" ? text : text+" "+Lang.Get("kinandcraft:map-earth-better");
            }
            int wood=floor.Count(b=>b.BlockMaterial==EnumBlockMaterial.Wood), stone=floor.Count(b=>b.BlockMaterial is EnumBlockMaterial.Stone or EnumBlockMaterial.Brick or EnumBlockMaterial.Ceramic);
            return wood+stone<of ? null : Lang.Get("kinandcraft:map-ground-"+(stone==0 ? "wood" : wood==0 ? "stone" : "both"));
        }

        // Values can only be put in when everything has its place.
        internal void Composed(GuiComposer composer)
        {
            if (composer.GetElement("name") is GuiElementTextInput input) { input.SetValue(named ?? typing.Name); named=null; }
            if (composer.GetElement("keep") is GuiElementSwitch keep) keep.On=Room?.Keep==true;
        }

        // Where a part is missing, as the player reads places in the game.
        static IEnumerable<string> Holes(MapBuilding b,ICoreClientAPI api) => b.Gaps.GroupBy(g=>g.What).SelectMany(g=>g.Take(2)).Take(4).Select(g=>
            Lang.Get("kinandcraft:map-hole",MapText.Gap(g.What),g.X-api.World.BlockAccessor.MapSizeX/2,g.Y,g.Z-api.World.BlockAccessor.MapSizeZ/2)+".");

        List<string> About(MapBuilding b)
        {
            var lines=new List<string> {b.Rooms.Length==1 ? Lang.Get("kinandcraft:map-rooms-one") : Lang.Get("kinandcraft:map-rooms",b.Rooms.Length)};
            var lives=b.Rooms.SelectMany(r=>r.Lives).Distinct().ToArray(); var works=b.Rooms.SelectMany(r=>r.Works).Distinct().ToArray();
            lines[0]+=".";
            lines.AddRange(MapText.Users(lives,works,b.Rooms.Sum(r=>r.Beds)));
            if (b.Doors.Length>0) lines.Add(MapText.Front(b));
            lines.AddRange(Holes(b,api));
            lines.Add(""); lines.Add(Lang.Get("kinandcraft:map-hint"));
            return lines;
        }

        // Enter, or a click anywhere else, keeps the name.
        internal void KeepName()
        {
            if (named==null) return;
            string now=named.Trim(); named=null;
            if (now==typing.Name) return;
            Say(typing.Id,"name",now); renamed=Reply;
        }

        void Say(int id,string what,string value) => Channel.Ask(api,id,what,value);
        bool Later() { KeepName(); again(); return true; }
        static string Short(string text,int most) => text.Length<=most ? text : text[..(most-1)].TrimEnd()+"…";

        internal void Overlay(int which)
        {
            if (which==0) { overlay.Hide(); return; }
            var these=which<0 ? Buildings : Buildings.Where(b=>b.Id==which).ToArray();
            if (these.Length==0) overlay.Hide(); else overlay.Show(which,these);
        }
        // One key colours every room, and the same key takes the colours away.
        internal void ToggleAll()
        {
            if (overlay.On) { overlay.Hide(); return; }
            Channel.Ask(api);
            if (Buildings.Length>0) Overlay(-1); else api.Event.RegisterCallback(_=>Overlay(-1),700);
        }

        public void Dispose() => overlay.Dispose();
    }
}
