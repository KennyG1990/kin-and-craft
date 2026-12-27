using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #302. A camp builds its next houses from what the land gives. The mod knows what is missing, where it is and what can be
    // made of it. Whoever is free takes the next piece of that work, whatever their trade is.
    internal sealed partial class Membership
    {
        const int Heap=32; // Logs that somebody carries over at once.
        const int Sheaf=Handwork.Sheaf; // And dry grass.
        const int Fed=12; // More than this do not live from one camp.

        // Whether a grown tree stands anywhere where a wood cutter of a camp works. Trees do not come and go within a minute.
        (long Until,bool Any) wood;
        bool Wooded(Register v)
        {
            const int wide=Trade.Wood/2;
            long now=api.World.ElapsedMilliseconds;
            if (now<wood.Until || Villages.Of(api) is not { } all) return wood.Any || now>=wood.Until;
            var land=all.Looks(); var map=api.World.BlockAccessor; var c=v.Centre;
            bool Seen(int x,int z) => map.GetMapChunkAtBlockPos(new BlockPos(c.X+x,c.Y,c.Z+z,c.Dimension))!=null;
            bool any=!Seen(-wide,-wide) || !Seen(-wide,wide) || !Seen(wide,-wide) || !Seen(wide,wide); // Nobody can say yet.
            for (int x=-wide;x<=wide && !any;x++) for (int z=-wide;z<=wide && !any;z++) any=land(c.X+x,c.Z+z).Tree;
            if (!any) any=Groves(v) is not { } far || !far.Whole || far.Trees.Length>0;
            wood=(now+60000,any);
            return any;
        }

        // Everybody has a roof. A camp with a wood cutter and a saw builds on, so that somebody else can come.
        bool RoomForMore(Register v,Grant[] members,IPlayer self) => members.Length+2<=Fed && Settings.Now.Newcomers && Everybody+2<=Settings.Now.MostVillagers &&
            Gatherers(v,self);
        // Somebody who fells trees, and a saw.
        bool Gatherers(Register v,IPlayer self) => Members(v).Any(g=>g.Terms.Duty=="arborist") && ToolChest(v,"saw",self)!=null && !Bare(v,self);
        // #409. No tree stands there, or no wood cutter got to one at the last look, and too little timber lies in their chests.
        // Whatever they began now would stand unfinished.
        bool Bare(Register v,IPlayer self) => (!Wooded(v) || Members(v).Where(g=>g.Terms.Duty=="arborist").All(g=>Loaded(g.Terms.Person)?.Read("treeless")=="yes")) &&
            Stores(v,self).SelectMany(s=>s.Goods).Where(g=>g.Code!=null && Handwork.Star(Codes.Short(g.Code),Handwork.Logs) is { Length: >0 }).Sum(g=>g.Count)<Timber;

        // #317. What they lay by for the house after this one. About what a house for two takes.
        const int Timber=48, Straw=400;

        // They are going to want another house, and nobody can work on it yet. So nobody waits for the builder.
        bool Saving(Register v,IPlayer self) => Alone && Rising(v)==null && v.Buildings?.Any(b=>!b.Done && !b.Room && !b.Quit && b.Was!=null)!=true && RoomForMore(v,Members(v),self);

        // #364. Nobody waits for a guest beside full chests. When all that the next house takes lies there, they build it, for whoever comes
        // after that. Where no more grass grows the roof is of boards.
        const int Spare=2; // Empty beds. With more than these they wait, and somebody comes the sooner (#438).
        bool Ahead(Register v,Grant[] members,Resident builder,IPlayer self,int free)
        {
            if (free>Spare || members.Length+free+2>Fed || Everybody+Expected+free+2>Settings.Now.MostVillagers || !RoomForMore(v,members,self)) return false;
            var stores=Timbers(v,self).ToArray();
            var goods=stores.SelectMany(s=>Resident.Contents(s.Chest)).Where(g=>g.Code!=null).Select(g=>(Code:Codes.Short(g.Code),g.Count)).ToArray();
            int logs=goods.Where(g=>Handwork.Star(g.Code,Handwork.Logs) is { Length: >0 }).Sum(g=>g.Count), grass=goods.Where(g=>g.Code==Handwork.Grass).Sum(g=>g.Count);
            // Of boards it takes more logs. They fetch those when they know the plan.
            return logs>=Timber && (grass>=Straw || Patch(Look(v),v,builder,self,Handwork.Grass,stores[0].At,Array.Empty<Resident>())==null);
        }

        // They cut grass for the next roof and lay it beside the logs. True when they began.
        bool LayBy(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (!Saving(v,owner) || who.FreePockets(duty)==0 || duty=="builder" && v.Buildings?.Any(b=>!b.Done && !b.Room && !b.Quit)==true) return false;
            // Nobody else can fell a tree.
            if (duty=="arborist" && home!=null && InStore(Trade.All[duty],home,owner)<Timber && !who.Tried(Goods(home,owner))) return false;
            var stores=Timbers(v,owner).ToArray();
            if (stores.FirstOrDefault(s=>s.Chest.Count(slot=>slot.Empty)>4) is not { Chest: { } } barn) return false; // The rest is for logs.
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
            string grass=Codes.Full(Handwork.Grass);
            int lack=Straw-stores.Sum(s=>Resident.Contents(s.Chest).Where(g=>g.Code==grass).Sum(g=>g.Count))-Bringing(people,barn.At,c=>c==grass);
            return lack>0 && Patch(Look(v),v,who,owner,Handwork.Grass,barn.At,people) is { } patch && who.Gather(duty,owner,barn.At,patch.At,Handwork.Grass,Math.Min(lack,Sheaf));
        }

        // Where the wood cutters put their logs. In a camp their tools lie in the chest of the builder.
        IEnumerable<(Workshop Of,Site At,IInventory Chest)> Timbers(Register v,IPlayer owner) => (v.Workplaces ?? Array.Empty<Workshop>())
            .Where(w=>w.Duty=="arborist" && w.Places.ContainsKey("store") && w.Places["store"]!=Trunk).GroupBy(w=>w.Places["store"]).Select(g=>(g.First(),g.Key,ChestAt(g.Key,owner))).Where(s=>s.Item3!=null);

        // What others are on their way with to this chest.
        static int Bringing(Resident[] people,Site chest,System.Func<string,bool> what) => people.Where(r=>r.OpenOrder is { Carries: { } } note && note.Places["store"]==chest)
            .SelectMany(r=>r.OpenOrder.Carries).Where(c=>what(c.Code)).Sum(c=>c.Count);

        // #604. The wood that the house waits for, until somebody looks again. The wood cutter fells such a tree even when plenty of other wood lies there.
        (string Wood,double Until) wanted; readonly Dictionary<string,double> gone=new();
        internal string WoodWanted
        {
            get => wanted.Wood!=null && Hour<wanted.Until && !NoSuchTree(wanted.Wood) ? wanted.Wood : null;
            private set => wanted=(value,Hour+2);
        }
        // #659. Sticks come out of the crown of a tree. When a part waits for them and none lie around any more, the wood cutter fells one, however much wood lies there.
        double sticksUntil;
        internal bool SticksWanted
        {
            get => Hour<sticksUntil && sticksUntil-Hour<=2;
            private set => sticksUntil=value ? Hour+2 : 0;
        }
        internal void NothingOf(string wood) => gone[wood]=Hour+Day*2;
        bool NoSuchTree(string wood) => gone.TryGetValue(wood,out double until) && Hour<until && until-Hour<=Day*2;

        // #645. What a building waits for or is about to take, until somebody looks again. Nobody takes that for a torch.
        readonly Dictionary<string,double> meantFor=new();
        bool Meant(string part) => meantFor.TryGetValue(part,out double until) && Hour<until && until-Hour<=2;

        // The house that they gather for.
        Building Rising(Register v) => Alone ? v.Buildings?.FirstOrDefault(b=>b.Land && !b.Done && !b.Room && !b.Quit) : null;

        // True when they began something.
        bool Provide(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (Alone && Rising(v)==null && Clear(v,who,duty,owner,api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray())) return true;
            if (LayBy(v,who,duty,home,owner)) return true;
            if (Rising(v) is not { } house || Trunk is not { } trunk || ChestAt(trunk,owner) is not { } chest || who.FreePockets(duty)==0) return false;
            var plan=Standing(house);
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
            var load=who.Needing(house,plan,chest);
            // The builder builds as long as there is something to build with.
            if (duty=="builder" && load.Goods.Count>0 || load.Lacks.Count==0) return false;
            // Nobody else builds. So the builder keeps the strength for some more loads of this day.
            if (duty=="builder" && people.Length>0 && who.Spent(duty,10)) return false;
            var stores=Timbers(v,owner).Select(s=>new Shelf(s.At,s.Of.Name,Resident.Contents(s.Chest))).ToArray();
            var there=Resident.Contents(chest).Where(s=>s.Code!=null).GroupBy(s=>Codes.Short(s.Code)).ToDictionary(g=>g.Key,g=>g.Sum(s=>s.Count));
            var logs=stores.SelectMany(s=>s.Goods.Where(g=>g.Code!=null && Handwork.Star(Codes.Short(g.Code),Handwork.Logs) is { Length: >0 }).Select(g=>(Shelf:s,Code:Codes.Short(g.Code),g.Count))).ToArray();

            // #513. What lies in their other chests, and what somebody is bringing or making. Nobody makes that again. (#355, #473: also in the chest of a house.)
            // Sticks from the trees lie with the logs of the wood cutter (#491). The logs and the grass there have their own turn below.
            string straw=Codes.Full(Handwork.Grass);
            var cut=stores.Select(s=>s.At).Except(Piles).ToHashSet(); var coming=OnTheWay(people,trunk);
            foreach (var note in people.Select(r=>r.OpenOrder).Where(o=>o is { Carries: { Length: >0 },Makes: { } } && o.Places.GetValueOrDefault("store")==trunk))
            {
                var takes=note.Carries.GroupBy(c=>Codes.Short(c.Code)).ToDictionary(g=>g.Key,g=>g.Sum(c=>c.Count)); string made=Codes.Short(note.Makes);
                if (Handwork.With(made,takes) is not { From: { Length: >0 } } work || work.From.Min(f=>takes.GetValueOrDefault(f.Code)/f.Count) is not (> 0 and var times)) continue;
                coming[made]=coming.GetValueOrDefault(made)+times*work.Count;
                // Before they have taken it out it still lies there, and it is spoken for.
                if (note.Stage==note.Job.First && note.Places.GetValueOrDefault("goods")==trunk) foreach (var (part,n) in takes) there[part]=Math.Max(0,there.GetValueOrDefault(part)-n);
            }
            bool Turn(string code) => code==Handwork.Grass || Handwork.Star(code,Handwork.Logs)!=null;
            var shelves=Piles.Concat(cut).Concat(Nobodys(v)).Distinct().Where(p=>p!=trunk).Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null)
                .Select(c=>(c.At,Lies:Resident.Contents(c.Chest).Where(s=>s.Code!=null && s.Holds==null).GroupBy(s=>Codes.Short(s.Code)).Where(g=>!(cut.Contains(c.At) && Turn(g.Key)))
                    .Select(g=>(g.Key,Left:g.Sum(s=>s.Count)-people.Sum(r=>r.Promised(c.At,Codes.Full(g.Key))))).Where(g=>g.Left>0).ToDictionary(g=>g.Key,g=>g.Left))).ToArray();
            var near=shelves.SelectMany(s=>s.Lies).Concat(coming.Where(c=>!Turn(c.Key) && (Find.For(c.Key)==null || Material.Fits("bed",c.Key)))).GroupBy(g=>g.Key).ToDictionary(g=>g.Key,g=>g.Sum(c=>c.Value));

            // They keep to one kind of wood as long as there is some. A forest is mixed, so the next wall may be of another one.
            var woods=there.Select(t=>(Wood:Handwork.Wood(t.Key),Of:t.Value*(Handwork.Star(t.Key,Handwork.Logs)!=null ? 12 : t.Key.StartsWith("planks-",StringComparison.Ordinal) ? 4 : 1)))
                .Concat(logs.Where(l=>cut.Contains(l.Shelf.At)).Select(l=>(Wood:Handwork.Wood(l.Code),Of:l.Count*12))).Concat(near.Select(n=>(Wood:Handwork.Wood(n.Key),Of:n.Value*(Handwork.Star(n.Key,Handwork.Logs)!=null ? 12 : 1)))).Where(w=>!string.IsNullOrEmpty(w.Wood) && who.Grows(w.Wood)).GroupBy(w=>w.Wood).ToDictionary(g=>g.Key,g=>g.Sum(w=>w.Of));
            string most=woods.OrderByDescending(w=>w.Value).ThenBy(w=>w.Key,StringComparer.Ordinal).Select(w=>w.Key).FirstOrDefault();
            // #644. Only what they can still make anything of. Out of the planks of a floor nobody makes a ridge.
            var loose=there.Select(t=>(Code:t.Key,Count:t.Value)).Concat(near.Select(n=>(Code:n.Key,Count:n.Value))).Concat(logs.Where(l=>cut.Contains(l.Shelf.At)).Select(l=>(l.Code,l.Count)))
                .Where(g=>Handwork.Star(g.Code,Handwork.Logs)!=null || g.Code.StartsWith("plank-",StringComparison.Ordinal)).GroupBy(g=>Handwork.Wood(g.Code)).ToDictionary(g=>g.Key,g=>g.Sum(c=>c.Count*(Handwork.Star(c.Code,Handwork.Logs)!=null ? 12 : 1)));
            int Left(string wood) => (NoSuchTree(wood) ? loose : woods).GetValueOrDefault(wood);
            // Nor to what nobody can make more of, such as packed dirt. As long as the builder is there with a load it stays as it is.
            bool built=who.Shared(house.Id) || people.Any(r=>r.OpenOrder is { Duty: "builder", Furnishes: false });
            // #604. A ridge is made of the wood of its roof. When no such tree grows here any more it may be of another one.
            bool Ends(string kind,string of) => kind=="roof" && load.Lacks.Keys.Any(k=>Material.Topped(k.Split('.')[0])) && Handwork.Wood(of) is { Length: >0 } wood && NoSuchTree(wood) && Left(wood)<12 && most!=null && most!=wood;
            var over=built ? Array.Empty<string>() : house.Used.Where(u=>Ends(u.Key,u.Value) || load.Short(u.Key,house.Used) && (!who.Makes(u.Value) || Handwork.Wood(u.Value) is { Length: >0 } wood && Left(wood)<12 && most!=null && most!=wood)).Select(u=>u.Key).ToArray();
            if (over.Length>0)
            {
                Keep(house with {Used=house.Used.Where(u=>!over.Contains(u.Key)).ToDictionary(u=>u.Key,u=>u.Value)});
                return false; // With the next look.
            }
            bool Has(string tool) => ToolChest(v,tool,owner)!=null; bool HasFor(Handwork.Work work) => ToolChest(v,work,owner)!=null;
            var fetch=new Dictionary<string,int>(); var idle=new Dictionary<string,int>();
            // The logs of the wood cutters, and those that somebody is bringing.
            var timber=logs.Where(l=>cut.Contains(l.Shelf.At)).GroupBy(l=>(l.Shelf.At,l.Code)).Select(g=>(g.Key.Code,Count:Math.Max(0,g.Sum(l=>l.Count)-people.Sum(r=>r.Promised(g.Key.At,Codes.Full(g.Key.Code))))))
                .Concat(coming.Where(c=>Handwork.Star(c.Key,Handwork.Logs)!=null).Select(c=>(Code:c.Key,Count:c.Value))).ToArray();
            // Any: the wood that they take where they may choose. Trees: which of these logs they take. Without it they are not counted.
            (Dictionary<string,int> Raw,Handwork.Step Now,Handwork.Step Little) Reckon(bool thatch,string any,Dictionary<string,int> trees=null)
            {
                var needs=new Dictionary<string,int>(); var lie=near; any??="oak";
                if (trees==null) { fetch.Clear(); idle.Clear(); }
                else { lie=new(near); trees.Clear(); foreach (var (code,count) in timber) lie[code]=lie.GetValueOrDefault(code)+count; }
                foreach (var (kind,count) in load.Lacks)
                {
                    string role=kind.Split('.')[0], roof=role=="lowroof" ? house.Used.GetValueOrDefault("roof")?.Split('-')[1] : null; // The builder lays no thatch below a roof of boards.
                    string Lies() => near.Where(n=>n.Value>0 && Material.Fits(role,n.Key) && (roof==null || n.Key.Split('-')[1]==roof)).OrderByDescending(n=>n.Value).ThenBy(n=>n.Key,StringComparer.Ordinal).FirstOrDefault().Key;
                    // Nobody makes earth, so any that lies there will do. A door or a bed does not have to go with the rest, so one that is there comes before a new one.
                    if (((role is "door" or "bed" && !house.Used.ContainsKey(kind) ? Lies() : null) ?? Handwork.For(kind,load.Kinds,plan.Style,any,thatch) ?? Lies()) is { } code)
                        needs[code]=(needs.TryGetValue(code,out int some) ? some : there.GetValueOrDefault(code))+count; // What is there of it already is meant for other parts.
                }
                return Handwork.Plan(needs,there,HasFor,any,near:lie,fetch:trees ?? fetch,idle:trees==null ? idle : null);
            }
            // Where too little grass grows the roof is of boards. They decide that before the first piece of it.
            Lying land=null;
            int laid=stores.Where(s=>cut.Contains(s.At)).Sum(s=>s.Goods.Where(g=>g.Code==straw).Sum(g=>g.Count))+coming.GetValueOrDefault(Handwork.Grass);
            bool open=!house.Used.ContainsKey("roof") && !there.Keys.Any(k=>k.StartsWith("slantedroofing-thatch",StringComparison.Ordinal));
            bool boards=there.Keys.Any(k=>k.StartsWith("slantedroofing",StringComparison.Ordinal)), thatch=true;
            var (raw,now,little)=Reckon(true,most);
            if (open && raw.TryGetValue(Handwork.Grass,out int much) && (boards || (land=Look(v)).Count(Handwork.Grass)+laid<much*3/4)) thatch=false;
            // Of the woods that they have they take the one that is enough, and else the one of which the fewest logs are missing.
            int Logs(Dictionary<string,int> of) => of.Where(r=>Handwork.Star(r.Key,Handwork.Logs)!=null).Sum(r=>r.Value);
            var trees=new Dictionary<string,int>();
            if (woods.Count>1) most=woods.OrderBy(w=>Logs(Reckon(thatch,w.Key,trees).Raw)).ThenByDescending(w=>w.Value).ThenBy(w=>w.Key,StringComparer.Ordinal).First().Key;
            var fell=Reckon(thatch,most,trees).Raw;
            // #604. What stands already is of this wood, and all that lies there is not enough.
            WoodWanted=fell.Where(r=>Handwork.Star(r.Key,Handwork.Logs) is { Length: >0 } wood && house.Used.Values.Any(u=>Handwork.Wood(u)==wood) && !NoSuchTree(wood)).OrderByDescending(r=>r.Value).Select(r=>Handwork.Star(r.Key,Handwork.Logs)).FirstOrDefault();
            (raw,now,little)=Reckon(thatch,most);
            foreach (string part in raw.Keys.Concat(fetch.Keys)) meantFor[part]=Hour+2;
            if (!raw.ContainsKey("stick")) SticksWanted=false;
            if (open && !boards) idle.Remove(Handwork.Grass); // The roof may still be of thatch.

            // Nothing else gets in there as long as it is full of what nobody needs.
            if (Clear(v,who,duty,owner,people,idle)) return true;
            bool Fits(string code) => chest.Any(s=>s.Empty || s.Itemstack.Collectible.Code.ToString()==code && s.StackSize<s.Itemstack.Collectible.MaxStackSize);

            // One of them makes something at the chest, and the others gather. Nobody waits for somebody who sleeps.
            bool Made(Handwork.Step what) => what!=null && !people.Any(r=>r.OpenOrder?.Makes is not (null or Resident.Grove or Resident.StonePath or Garden.Work or Campfire.Order) && r.MountedOn==null) && (what.Work.Tool==null ? trunk : ToolChest(v,what.Work,owner)) is { } bench && who.Make(duty,owner,trunk,bench,what);
            int wood=raw.Where(r=>Handwork.Star(r.Key,Handwork.Logs)!=null).Sum(r=>r.Value);
            wood-=Bringing(people,trunk,c=>Handwork.Star(Codes.Short(c),Handwork.Logs)!=null);
            // Nobody else can fell a tree. So whoever knows wood does that first, as long as there are trees.
            if (duty=="arborist" && people.Length>0 && wood>logs.Sum(l=>l.Count) && !who.Tried(Goods(home,owner))) return false;
            // What lies there already comes first.
            foreach (var (at,lies) in shelves)
                foreach (var (good,left) in lies)
                    if (Math.Min(left,fetch.GetValueOrDefault(good)-coming.GetValueOrDefault(good)) is > 0 and var some && Codes.Full(good) is var full && Fits(full))
                    {
                        who.StartErrand(duty,owner,new(at,trunk,cut.Contains(at) ? stores.First(s=>s.At==at).Owner : Shelf.Common,new[] {new Parcel(full,Math.Min(some,full==straw ? Sheaf : Heap),who.NameOf(good).ToLowerInvariant())}));
                        return true;
                    }
            if (Made(now)) return true;
            // #603. Only what they can use: a ridge on a roof of birch takes no maple, and for firewood any wood will do.
            int Takes(string code) => trees.GetValueOrDefault(code)-coming.GetValueOrDefault(code);
            if (wood>0 && logs.Where(l=>Takes(l.Code)>0 && Fits(Codes.Full(l.Code)) && people.Sum(r=>r.Promised(l.Shelf.At,Codes.Full(l.Code)))<l.Count).OrderByDescending(l=>Handwork.Wood(l.Code)==most).ThenByDescending(l=>l.Count).FirstOrDefault() is { Shelf: { } } pile)
            {
                who.StartErrand(duty,owner,new(pile.Shelf.At,trunk,pile.Shelf.Owner,new[] {new Parcel(Codes.Full(pile.Code),Math.Min(Math.Min(Takes(pile.Code),Heap),pile.Count),"logs")}));
                return true;
            }
            // Whoever knows wood fells the next tree instead.
            if (wood>0 && duty=="arborist") return false;

            int needed=raw.GetValueOrDefault(Handwork.Grass), grass=needed-Bringing(people,trunk,c=>c==straw);
            // What they laid by comes first.
            if (grass>0 && !Fits(straw)) grass=0;
            if (grass>0 && stores.Select(s=>(Of:s,Left:s.Goods.Where(g=>g.Code==straw).Sum(g=>g.Count)-people.Sum(r=>r.Promised(s.At,straw)))).FirstOrDefault(s=>s.Left>0) is { Of: { } } heap)
            {
                who.StartErrand(duty,owner,new(heap.Of.At,trunk,heap.Of.Owner,new[] {new Parcel(straw,Math.Min(Math.Min(grass,Sheaf),heap.Left),"dry grass")}));
                return true;
            }
            // #437. Everybody cuts a share of it. What somebody does just now is done long before the others are back with theirs. Whoever
            // knows wood has that to do first. The builder is never away for long: what the others bring is ready soon.
            int hands=1+people.Count(r=>r is not Child && !r.Guards && r.MountedOn==null && (wood<=0 || r.Read("trade")!="Arborist"));
            int share=duty=="builder" && hands>1 ? Handwork.Handful : Handwork.Share(needed,hands);
            if (grass>0 && Patch(land ?? Look(v),v,who,owner,Handwork.Grass,trunk,people) is { } patch) return who.Gather(duty,owner,trunk,patch.At,Handwork.Grass,Math.Min(grass,share));
            // #491. What else is missing and lies around in the land, such as sticks for a fence.
            foreach (var (code,count) in raw.Where(r=>r.Key!=Handwork.Grass))
                if (Find.For(code) is { Digs: false, Eaten: false } find && Fits(Codes.Full(code)) && count-Bringing(people,trunk,c=>c==Codes.Full(code)) is > 0 and var lack && Patch(land ?? Look(v),v,who,owner,code,trunk,people) is { } lies)
                    return who.Gather(duty,owner,trunk,lies.At,code,Math.Min(lack,find.Trip));
            if (raw.GetValueOrDefault("stick")-Bringing(people,trunk,c=>c==Codes.Full("stick"))>0 && Fits(Codes.Full("stick"))) SticksWanted=true;
            return Made(little); // There is nothing else to do.
        }

        // #640. The axe that they brought along lasts for 250 logs, and nobody in a camp makes one of metal yet. So they make one of flint.
        bool NewAxe(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            var tools=home?.Places.GetValueOrDefault("tools");
            if (!Alone || tools!=null && ChestAt(tools,owner)?.Any(s=>Resident.Fells(s,Trade.Worn))==true || api.World.LoadedEntities.Values.OfType<Resident>().Any(r=>r.Alive && Ours(r) && r.CarriesAxe)) return false;
            var chests=new[] {tools}.Concat(Kitchen(v)).Append(Trunk).Concat(SettlementScan.Stations(api,v.Centre).Where(s=>s.Entity is Vintagestory.GameContent.BlockEntityGenericTypedContainer && Grounds(s.At)).Select(s=>Place(s.At)))
                .Where(p=>p!=null).Distinct().Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null).ToArray();
            // One in a store they can fetch, and nobody works out of the trunk or a heap. So one in there is of no use to somebody who still looks for a workplace.
            var stores=Stores(v,owner).Select(s=>s.At).ToHashSet();
            bool Bench(Site p) => p!=null && p!=Trunk && !Piles.Contains(p);
            if (chests.Any(c=>(tools==null ? Bench(c.At) : stores.Contains(c.At)) && c.Chest.Any(s=>Resident.Fells(s,Trade.Worn)))) return false;
            // It goes where they take it from: to the old one, or to the saw when that is gone. With a full chest it waits in a store.
            var to=new[] {tools,chests.FirstOrDefault(c=>Bench(c.At) && c.Chest.Any(s=>Resident.Fells(s,0))).At,ToolChest(v,"saw",owner)}.FirstOrDefault(Bench);
            bool room=to!=null && ChestAt(to,owner)?.Any(s=>s.Empty)==true;
            if (!room) chests=tools==null ? Array.Empty<(Site,IInventory)>() : chests.Where(c=>stores.Contains(c.At)).ToArray();
            return chests.Length>0 && Prepare(who,duty,owner,chests,Handwork.FlintAxe,v,1,room ? to : null);
        }

        Site ToolChest(Register v,Handwork.Work work,IPlayer owner) => ToolChest(v,work.Tool,owner,work.Wear);
        Site ToolChest(Register v,string tool,IPlayer owner,int wear=1) => (v.Workplaces ?? Array.Empty<Workshop>()).Select(w=>w.Places.GetValueOrDefault("tools")).Append(Trunk).Where(p=>p!=null)
            .Concat(SettlementScan.Stations(api,v.Centre).Where(s=>s.Entity is Vintagestory.GameContent.BlockEntityGenericTypedContainer && (!Alone || Grounds(s.At))).Select(s=>Place(s.At))) // Not what a visitor put down beside a camp.
            .Distinct().FirstOrDefault(p=>ChestAt(p,owner) is { } c && tool.Split('+').All(t=>c.Any(s=>Resident.IsTool(s,t,wear)))); // #425. All of them in one chest.

    }

    public partial class Resident
    {
        internal Load Needing(Building house,Plan plan,IInventory chest) => LoadFor(house,plan,chest);
        // One that is good for this work, and not at its end after it.
        internal static bool IsTool(ItemSlot slot,string tool,int wear=1) => !slot.Empty && slot.Itemstack.Collectible.Tool is { } kind && kind.ToString().Equals(tool,StringComparison.OrdinalIgnoreCase) && slot.Itemstack.Collectible.GetRemainingDurability(slot.Itemstack)>wear;
        // At a chest: what they need goes into the pack, is made beside the tools, and comes back, or goes into another chest.
        internal bool Make(string duty,IPlayer owner,Site chest,Site bench,Handwork.Step step,Site to=null)
        {
            var work=step.Work;
            int free=FreePockets(duty), times=Math.Min(step.Times,64);
            int Stacks(string code,int count) => (count+StackOf(code)-1)/StackOf(code);
            while (times>1 && (work.From.Sum(f=>Stacks(f.Code,f.Count*times))>free || Stacks(work.Makes,work.Count*times)>free)) times--;
            if (work.From.Sum(f=>Stacks(f.Code,f.Count*times))>free || Try(owner,work,Tools(Storehouse(World,Block(bench),owner),work)?.Select(s=>s.Itemstack.Clone()).ToArray(),Storehouse(World,Block(chest),owner)?.Select(s=>s.Itemstack))==null) return false;
            StartAside(Society.Actions.MakeJob(duty,NewTicket()),owner,new() {["goods"]=Block(chest),["tools"]=Block(bench),["store"]=Block(to ?? chest)},
                work.From.Select(f=>new Parcel(Codes.Full(f.Code),f.Count*times,Thing(NameOf(f.Code)))).ToArray(),null,work.Makes);
            return true;
        }
        static string Thing(string name) => name.Split(" (")[0].ToLowerInvariant(); // "Hay (Grass)" is hay.
        // One of each that this work takes, or null when one is missing.
        static ItemSlot[] Tools(IInventory chest,Handwork.Work work) => work.Tools.Select(t=>Tool(chest,t,work.Wear)).ToArray() is var all && all.All(t=>t!=null) ? all : null;
        static ItemSlot Tool(IInventory chest,string tool,int wear=1) => chest?.Where(s=>IsTool(s,tool,wear)).OrderBy(s=>s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack)).FirstOrDefault();

        static readonly HashSet<string> odd=new(); // Said once.
        // Once by the recipe of the game, on copies. Null when this world has another recipe for it. Lying: what they make it of. The mod of a thing can
        // tell a used one from a new one, such as the rest of a coil.
        ItemStack Try(IPlayer owner,Handwork.Work work,ItemStack[] tools,IEnumerable<ItemStack> lying=null)
        {
            if (tools==null) return null;
            if (work.Knaps) return Knapped(work);
            var own=(lying ?? Array.Empty<ItemStack>()).Where(s=>s!=null).OrderBy(s=>s.Attributes?.Count ?? 0).ToArray();
            ItemStack New(string code,int count)
            {
                if (own.FirstOrDefault(s=>s.Collectible.Code.ToString()==Codes.Full(code))?.Clone() is { } same) { same.StackSize=count; return same; }
                return Recipes.Find(World,code) is { } what ? new(what,count) : null;
            }
            foreach (var recipe in World.GridRecipes.Where(r=>r.Enabled && r.RequiresTrait==null && r.Output?.ResolvedItemStack is { } o && o.StackSize==work.Count && o.Collectible.Code.ToString()==Codes.Full(work.Makes)))
            {
                var grid=new ItemSlot[recipe.Width*recipe.Height]; var taken=new Dictionary<string,int>(); var blades=new List<ItemSlot>(); var open=new List<(int At,CraftingRecipeIngredient Part,ItemStack[] Any)>();
                for (int i=0;i<grid.Length;i++)
                {
                    grid[i]=new DummySlot();
                    if (i>=recipe.ResolvedIngredients.Length || recipe.ResolvedIngredients[i] is not { } part) continue;
                    if (part.IsTool || !part.Consume)
                    {
                        if (tools.FirstOrDefault(t=>!blades.Any(b=>b.Itemstack==t) && part.SatisfiesAsIngredient(t,false)) is { } tool) { grid[i].Itemstack=tool; blades.Add(grid[i]); }
                        continue;
                    }
                    open.Add((i,part,work.From.Select(f=>New(f.Code,part.Quantity)).Where(s=>s!=null && part.SatisfiesAsIngredient(s)).ToArray()));
                }
                // Where only one thing will do comes first. The others get what is left.
                foreach (var (i,part,any) in open.OrderBy(o=>o.Any.Length))
                    if (any.FirstOrDefault(s=>Codes.Short(s.Collectible.Code.ToString()) is var code && taken.GetValueOrDefault(code)+part.Quantity<=work.From.First(f=>f.Code==code).Count) is { } stack)
                    { grid[i].Itemstack=stack; string code=Codes.Short(stack.Collectible.Code.ToString()); taken[code]=taken.GetValueOrDefault(code)+part.Quantity; }
                // The game counts wrong when the same thing lies in two places of a recipe without a pattern. In one place it does not.
                if (recipe.Shapeless)
                    for (int i=1;i<grid.Length;i++)
                    {
                        bool Plain(int at) => !grid[at].Empty && !blades.Contains(grid[at]) && recipe.ResolvedIngredients[at].MatchingType==EnumRecipeMatchType.Exact;
                        if (!Plain(i) || Enumerable.Range(0,i).FirstOrDefault(j=>Plain(j) && grid[j].Itemstack.Collectible==grid[i].Itemstack.Collectible,-1) is not (>=0 and var first)) continue;
                        grid[first].Itemstack.StackSize+=grid[i].Itemstack.StackSize; grid[i].Itemstack=null;
                    }
                if (taken.Count!=work.From.Length || work.From.Any(f=>taken.GetValueOrDefault(f.Code)!=f.Count) || !recipe.Matches(owner,World,grid,recipe.Width)) continue;
                // The mod of the thing has its say in what comes out, as it has when a player makes it.
                var made=new DummySlot();
                try { recipe.GenerateOutputStack(grid,made); }
                catch (Exception e) { if (odd.Add(work.Makes)) World.Logger.Warning("Villagers: the recipe for {0} failed. {1}",work.Makes,e.Message); continue; }
                if (made.Itemstack is { } one && recipe.ConsumeInput(owner,grid,recipe.Width) && grid.All(s=>s.Empty || blades.Contains(s))) return one;
            }
            if (odd.Add(work.Makes)) World.Logger.Warning("Villagers: nobody can follow the recipe for {0}, so nobody makes it here.",work.Makes);
            return null;
        }

        // By the recipe of the game for that stone.
        ItemStack Knapped(Handwork.Work work) => Vintagestory.GameContent.ApiAdditions.GetKnappingRecipes(Api).FirstOrDefault(r=>r.Enabled && r.Output?.ResolvedItemstack is { } o && o.StackSize==work.Count && o.Collectible.Code.Domain=="game" && o.Collectible.Code.Path==work.Makes &&
            World.GetItem(new AssetLocation("game",work.From[0].Code)) is { } stone && r.Ingredient is { } from && from.SatisfiesAsIngredient(new ItemStack(stone)))?.Output.ResolvedItemstack.Clone();

        // False when it cannot be made any more, because the mod that brought it is gone or its recipe is another one. Then they put everything back.
        const string NoRecipe="There is no recipe for this any more";
        bool Produce(Execution a,SideJob b,IPlayer owner)
        {
            var work=Handwork.With(b.Makes,b.Pack.Where(s=>!s.Empty).GroupBy(s=>Codes.Short(SmithCode(s))).ToDictionary(g=>g.Key,g=>g.Sum(s=>s.StackSize)));
            if (work==null) { Spoil(NoRecipe); return false; }
            var pack=b.Pack.Where(s=>!s.Empty).ToArray();
            int Has(string code) => pack.Where(s=>SmithCode(s)==Codes.Full(code)).Sum(s=>s.StackSize);
            int times=work.From.Min(f=>Has(f.Code)/f.Count);
            VerifyCook(times>0,"There is not enough for it any more");
            var chest=work.Tool==null ? null : Storehouse(World,a.Site,owner);
            var tools=Tools(chest,work);
            VerifyCook(tools!=null,TookIt+string.Join(" or the ",work.Tools));
            // On copies first, so that nothing is lost when a recipe is not what it was.
            var worn=tools.Select(t=>t.Itemstack.Clone()).ToArray(); var made=new List<ItemStack>(); int done=0;
            for (;done<times && worn.All(w=>w.Collectible.GetRemainingDurability(w)>work.Wear);done++)
                if (Try(owner,work,worn,pack.Select(s=>s.Itemstack)) is not { } one) { Spoil(NoRecipe); return false; }
                else if (made.FirstOrDefault(m=>m.Equals(World,one,Vintagestory.API.Config.GlobalConstants.IgnoredStackAttributes)) is { } same) same.StackSize+=one.StackSize;
                else made.Add(one.Clone());
            VerifyCook(done>0,TookIt+string.Join(" or the ",work.Tools)); // What is left of it breaks before this is done.
            var takes=new Dictionary<ItemSlot,int>();
            foreach (var (code,each) in work.From)
            {
                int left=each*done;
                foreach (var s in pack.Where(s=>SmithCode(s)==Codes.Full(code)).OrderBy(s=>s.Itemstack.Attributes?.Count ?? 0)) { int take=Math.Min(left,s.StackSize); if (take>0) takes[s]=take; left-=take; }
            }
            // Before anything is taken out, or it would be gone.
            VerifyCook(b.Pack.Count(s=>s.Empty || takes.GetValueOrDefault(s)==s.StackSize)>=made.Sum(m=>(m.StackSize+m.Collectible.MaxStackSize-1)/m.Collectible.MaxStackSize),"Too much for one time");
            Write("unsettled",a.Intent.Token);
            foreach (var (s,some) in takes) s.TakeOut(some);
            for (int i=0;i<tools.Length;i++) tools[i].Itemstack=worn[i];
            foreach (var thing in made)
                for (int left=thing.StackSize;left>0;)
                {
                    var slot=b.Pack.First(s=>s.Empty);
                    (slot.Itemstack=thing.Clone()).StackSize=Math.Min(thing.Collectible.MaxStackSize,left);
                    left-=slot.StackSize;
                }
            b.Goods=b.Pack.Where(s=>!s.Empty).GroupBy(SmithCode).Select(g=>new Parcel(g.Key,g.Sum(s=>s.StackSize),Thing(g.First().Itemstack.GetName()))).ToArray();
            foreach (var slot in b.Pack) slot.MarkDirty();
            foreach (var tool in tools) tool.MarkDirty();
            Carrier().storeInv();
            if (chest!=null) World.BlockAccessor.GetBlockEntity(a.Site).MarkDirty(true);
            return true;
        }
    }
}
