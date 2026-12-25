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
        internal const int Grass=4; // Fewer plants than this in one place are not worth the walk.
        const int Heap=32; // Logs that somebody carries over at once.
        const int Sheaf=128; // And dry grass.
        const int Fed=12; // More than this do not live from one camp.

        // Everybody has a roof. A camp with a wood cutter and a saw builds on, so that somebody else can come.
        bool RoomForMore(Register v,Grant[] members,IPlayer self) => members.Length+2<=Fed && Settings.Now.Newcomers && Everybody+2<=Settings.Now.MostVillagers &&
            Gatherers(v,self);
        // Somebody who fells trees, and a saw.
        bool Gatherers(Register v,IPlayer self) => Members(v).Any(g=>g.Terms.Duty=="arborist") && ToolChest(v,"saw",self)!=null;

        // #317. What they lay by for the house after this one. About what a house for two takes.
        const int Timber=48, Straw=400;

        // They are going to want another house, and nobody can work on it yet. So nobody waits for the builder.
        bool Saving(Register v,IPlayer self) => Alone && Rising(v)==null && v.Buildings?.Any(b=>!b.Done && !b.Room && !b.Quit && b.Was!=null)!=true && RoomForMore(v,Members(v),self);

        // They cut grass for the next roof and lay it beside the logs. True when they began.
        bool LayBy(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (!Saving(v,owner) || who.FreePockets(duty)==0 || duty=="builder" && v.Buildings?.Any(b=>!b.Done && !b.Room && !b.Quit)==true) return false;
            // Nobody else can fell a tree.
            if (duty=="arborist" && home!=null && InStore(Trade.All[duty],home,owner)<Timber && !who.Tried(Goods(home,owner))) return false;
            var stores=Timbers(v,owner).ToArray();
            if (stores.FirstOrDefault(s=>s.Chest.Count(slot=>slot.Empty)>4) is not { Chest: { } } barn) return false; // The rest is for logs.
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
            string grass="game:"+Handwork.Grass;
            int lack=Straw-stores.Sum(s=>Resident.Contents(s.Chest).Where(g=>g.Code==grass).Sum(g=>g.Count))-Bringing(people,barn.At,c=>c==grass);
            return lack>0 && Patch(Look(v),v,who,owner,barn.At,people) is { } patch && who.Gather(duty,owner,barn.At,patch.At,Math.Min(lack,patch.Plants));
        }

        // Where the wood cutters put their logs. In a camp their tools lie in the chest of the builder.
        IEnumerable<(Workshop Of,Site At,IInventory Chest)> Timbers(Register v,IPlayer owner) => (v.Workplaces ?? Array.Empty<Workshop>())
            .Where(w=>w.Duty=="arborist" && w.Places.ContainsKey("store") && w.Places["store"]!=Trunk).GroupBy(w=>w.Places["store"]).Select(g=>(g.First(),g.Key,ChestAt(g.Key,owner))).Where(s=>s.Item3!=null);

        // What others are on their way with to this chest.
        static int Bringing(Resident[] people,Site chest,System.Func<string,bool> what) => people.Where(r=>r.OpenOrder is { Carries: { } } note && note.Places["store"]==chest)
            .SelectMany(r=>r.OpenOrder.Carries).Where(c=>what(c.Code)).Sum(c=>c.Count);

        // The house that they gather for.
        Building Rising(Register v) => Alone ? v.Buildings?.FirstOrDefault(b=>b.Land && !b.Done && !b.Room && !b.Quit) : null;

        // True when they began something.
        bool Provide(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (LayBy(v,who,duty,home,owner)) return true;
            if (Rising(v) is not { } house || Trunk is not { } trunk || ChestAt(trunk,owner) is not { } chest || who.FreePockets(duty)==0) return false;
            var plan=Standing(house);
            var load=who.Needing(house,plan,chest);
            // The builder builds as long as there is something to build with.
            if (duty=="builder" && load.Goods.Count>0 || load.Lacks.Count==0) return false;
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
            // Nobody else builds. So the builder keeps the strength for some more loads of this day.
            if (duty=="builder" && people.Length>0 && who.Spent(duty,10)) return false;
            var stores=Timbers(v,owner).Select(s=>new Shelf(s.At,s.Of.Name,Resident.Contents(s.Chest))).ToArray();
            var there=Resident.Contents(chest).Where(s=>s.Code!=null).GroupBy(s=>s.Code["game:".Length..]).ToDictionary(g=>g.Key,g=>g.Sum(s=>s.Count));
            var logs=stores.SelectMany(s=>s.Goods.Where(g=>g.Code!=null && Handwork.Star(g.Code["game:".Length..],Handwork.Logs) is { Length: >0 }).Select(g=>(Shelf:s,Code:g.Code["game:".Length..],g.Count))).ToArray();

            // They keep to one kind of wood as long as there is some. A forest is mixed, so the next wall may be of another one.
            var woods=there.Select(t=>(Wood:Handwork.Wood(t.Key),Of:t.Value*(Handwork.Star(t.Key,Handwork.Logs)!=null ? 12 : t.Key.StartsWith("planks-",StringComparison.Ordinal) ? 4 : 1)))
                .Concat(logs.Select(l=>(Wood:Handwork.Wood(l.Code),Of:l.Count*12))).Where(w=>!string.IsNullOrEmpty(w.Wood) && who.Grows(w.Wood)).GroupBy(w=>w.Wood).ToDictionary(g=>g.Key,g=>g.Sum(w=>w.Of));
            string most=woods.OrderByDescending(w=>w.Value).ThenBy(w=>w.Key,StringComparer.Ordinal).Select(w=>w.Key).FirstOrDefault();
            // Nor to what nobody can make more of, such as packed dirt. As long as the builder is there with a load it stays as it is.
            bool built=people.Any(r=>r.OpenOrder is { Duty: "builder", Furnishes: false });
            var over=built ? Array.Empty<string>() : house.Used.Where(u=>load.Lacks.ContainsKey(u.Key) && (!who.Makes(u.Value) || Handwork.Wood(u.Value) is { Length: >0 } wood && !woods.ContainsKey(wood) && most!=null)).Select(u=>u.Key).ToArray();
            if (over.Length>0)
            {
                Keep(house with {Used=house.Used.Where(u=>!over.Contains(u.Key)).ToDictionary(u=>u.Key,u=>u.Value)});
                return false; // With the next look.
            }
            bool Has(string tool) => ToolChest(v,tool,owner)!=null;
            (Dictionary<string,int> Raw,Handwork.Step Now,Handwork.Step Little) Reckon(bool thatch)
            {
                var needs=new Dictionary<string,int>();
                foreach (var (kind,count) in load.Lacks)
                    if (Handwork.For(kind,load.Kinds,plan.Style,most ?? "oak",thatch) is { } code)
                        needs[code]=(needs.TryGetValue(code,out int some) ? some : there.GetValueOrDefault(code))+count; // What is there of it already is meant for other parts.
                return Handwork.Plan(needs,there,Has,most ?? "oak");
            }
            // Where too little grass grows the roof is of boards. They decide that before the first piece of it.
            Meadow land=null;
            string straw="game:"+Handwork.Grass;
            int laid=stores.Sum(s=>s.Goods.Where(g=>g.Code==straw).Sum(g=>g.Count));
            bool open=!house.Used.ContainsKey("roof") && !there.Keys.Any(k=>k.StartsWith("slantedroofing-thatch",StringComparison.Ordinal));
            var (raw,now,little)=Reckon(true);
            if (open && raw.TryGetValue(Handwork.Grass,out int much) && (there.Keys.Any(k=>k.StartsWith("slantedroofing",StringComparison.Ordinal)) || (land=Look(v)).Plants+laid<much*3/4)) (raw,now,little)=Reckon(false);

            // One of them makes something at the chest, and the others gather. Nobody waits for somebody who sleeps.
            bool Made(Handwork.Step what) => what!=null && !people.Any(r=>r.OpenOrder?.Makes!=null && r.MountedOn==null) && (what.Work.Tool==null ? trunk : ToolChest(v,what.Work.Tool,owner)) is { } bench && who.Make(duty,owner,trunk,bench,what);
            int wood=raw.Where(r=>Handwork.Star(r.Key,Handwork.Logs)!=null).Sum(r=>r.Value);
            wood-=Bringing(people,trunk,c=>Handwork.Star(c["game:".Length..],Handwork.Logs)!=null);
            // Nobody else can fell a tree. So whoever knows wood does that first, as long as there are trees.
            if (duty=="arborist" && people.Length>0 && wood>logs.Sum(l=>l.Count) && !who.Tried(Goods(home,owner))) return false;
            if (Made(now)) return true;
            if (wood>0 && logs.Where(l=>people.Sum(r=>r.Promised(l.Shelf.At,"game:"+l.Code))<l.Count).OrderByDescending(l=>Handwork.Wood(l.Code)==most).ThenByDescending(l=>l.Count).FirstOrDefault() is { Shelf: { } } pile)
            {
                who.StartErrand(duty,owner,new(pile.Shelf.At,trunk,pile.Shelf.Owner,new[] {new Parcel("game:"+pile.Code,Math.Min(Math.Min(wood,Heap),pile.Count),"logs")}));
                return true;
            }
            // Whoever knows wood fells the next tree instead.
            if (wood>0 && duty=="arborist") return false;

            int grass=raw.GetValueOrDefault(Handwork.Grass)-Bringing(people,trunk,c=>c==straw);
            // What they laid by comes first.
            if (grass>0 && stores.Select(s=>(Of:s,Left:s.Goods.Where(g=>g.Code==straw).Sum(g=>g.Count)-people.Sum(r=>r.Promised(s.At,straw)))).FirstOrDefault(s=>s.Left>0) is { Of: { } } heap)
            {
                who.StartErrand(duty,owner,new(heap.Of.At,trunk,heap.Of.Owner,new[] {new Parcel(straw,Math.Min(Math.Min(grass,Sheaf),heap.Left),"dry grass")}));
                return true;
            }
            if (grass>0 && Patch(land ?? Look(v),v,who,owner,trunk,people) is { } patch) return who.Gather(duty,owner,trunk,patch.At,Math.Min(grass,patch.Plants));
            return Made(little); // There is nothing else to do.
        }

        Site ToolChest(Register v,string tool,IPlayer owner) => (v.Workplaces ?? Array.Empty<Workshop>()).Select(w=>w.Places.GetValueOrDefault("tools")).Append(Trunk).Where(p=>p!=null)
            .Concat(SettlementScan.Stations(api,v.Centre).Where(s=>s.Entity is Vintagestory.GameContent.BlockEntityGenericTypedContainer).Select(s=>Place(s.At)))
            .Distinct().FirstOrDefault(p=>ChestAt(p,owner)?.Any(s=>Resident.IsTool(s,tool))==true);

        // The grass that stands around, by the height of each column. 0 where there is none.
        sealed record Meadow(int[,] High,int Plants);
        const int Wide=HomeReach;
        Meadow Look(Register v)
        {
            var map=api.World.BlockAccessor; var at=new BlockPos(v.Centre.Dimension); int count=0;
            var plants=new int[2*Wide+1,2*Wide+1];
            for (int x=0;x<=2*Wide;x++) for (int z=0;z<=2*Wide;z++)
            {
                int y=map.GetRainMapHeightAt(v.Centre.X-Wide+x,v.Centre.Z-Wide+z);
                for (int up=0;up<2;up++) if (Math.Abs(y+up-v.Centre.Y)<=8 && Resident.Hay(map.GetBlock(at.Set(v.Centre.X-Wide+x,y+up,v.Centre.Z-Wide+z)))) { plants[x,z]=y+up; count++; }
            }
            return new(plants,count);
        }

        // The closest place with enough grass that they can walk to, and not where somebody else is cutting it.
        (Site At,int Plants)? Patch(Meadow land,Register v,Resident who,IPlayer owner,Site trunk,Resident[] people)
        {
            var (cx,cz)=(v.Centre.X,v.Centre.Z);
            const int wide=Wide, side=2*wide+1, near=Resident.Swath;
            var plants=land.High;
            var busy=people.Where(r=>r.OpenOrder?.Gathers==true).Select(r=>r.OpenOrder.Places["patch"]).ToArray();
            var spots=new List<(Site At,int Plants,double Cost)>();
            for (int x=near;x<side-near;x++) for (int z=near;z<side-near;z++)
            {
                if (plants[x,z]==0) continue;
                int count=0;
                for (int i=-near;i<=near;i++) for (int j=-near;j<=near;j++) if (i*i+j*j<=near*near && plants[x+i,z+j] is >0 and var y && Math.Abs(y-plants[x,z])<=1) count++;
                if (count<Grass) continue;
                var spot=new Site(cx-wide+x,plants[x,z],cz-wide+z,v.Centre.Dimension);
                if (busy.Any(b=>Math.Abs(b.X-spot.X)+Math.Abs(b.Z-spot.Z)<=2*near+1)) continue;
                double far=Math.Sqrt(Math.Pow(spot.X-trunk.X,2)+Math.Pow(spot.Z-trunk.Z,2));
                spots.Add((spot,count,(far+12)/count));
            }
            if (spots.Count==0) return null;
            var walkable=who.Walkable(owner,v.Centre);
            foreach (var s in spots.OrderBy(s=>s.Cost).Take(400))
                if (walkable(s.At) && Resident.MayBreak(api.World,new BlockPos(s.At.X,s.At.Y,s.At.Z,s.At.Dimension),owner)) return (s.At,s.Plants);
            return null;
        }
    }

    public partial class Resident
    {
        internal const int Swath=3; // How far they reach around the place where they stand.
        internal Load Needing(Building house,Plan plan,IInventory chest) => LoadFor(house,plan,chest);
        internal static bool Hay(Block block) => block.Code?.Domain=="game" && block.Code.Path.StartsWith("tallgrass-",StringComparison.Ordinal) && !block.Code.Path.StartsWith("tallgrass-eaten",StringComparison.Ordinal);
        internal static bool IsTool(ItemSlot slot,string tool) => !slot.Empty && slot.Itemstack.Collectible.Tool==(tool=="saw" ? EnumTool.Saw : EnumTool.Axe) && slot.Itemstack.Collectible.GetRemainingDurability(slot.Itemstack)>1;
        internal static bool MayBreak(IWorldAccessor world,BlockPos at,IPlayer owner) => MayHandle(world,at,owner) && world.Claims.TestAccess(owner,at,EnumBlockAccessFlags.BuildOrBreak)==EnumWorldAccessResponse.Granted;

        internal bool Gather(string duty,IPlayer owner,Site chest,Site patch,int plants)
        {
            StartAside(Society.Actions.GatherJob(duty,NewTicket()),owner,new() {["patch"]=Block(patch),["store"]=Block(chest)},new[] {new Parcel("game:"+Handwork.Grass,plants,"dry grass")},null);
            return true;
        }

        // One plant after the other, the closest one first. True when there is nothing left to cut, or enough.
        bool Cut(Execution a,SideJob b,IPlayer owner)
        {
            var map=World.BlockAccessor;
            var next=(from x in Enumerable.Range(-Swath,2*Swath+1) from z in Enumerable.Range(-Swath,2*Swath+1) from y in new[] {0,-1,1} where x*x+z*z<=Swath*Swath
                select a.Site.AddCopy(x,y,z)).Where(p=>map.GetChunkAtBlockPos(p)!=null && Hay(map.GetBlock(p)) && MayBreak(World,p,owner)).OrderBy(p=>Pos.SquareDistanceTo(p.X+.5,p.Y,p.Z+.5)).FirstOrDefault();
            int has=b.Pack.Where(s=>!s.Empty).Sum(s=>s.StackSize);
            if (next==null || has>=b.Goods[0].Count)
            {
                VerifyCook(has>0,"The grass is gone");
                b.Goods=new[] {b.Goods[0] with {Count=has}};
                return true;
            }
            Pos.Yaw=(float)Math.Atan2(next.X+.5-Pos.X,next.Z+.5-Pos.Z);
            // What a knife gives a player.
            var gives=map.GetBlock(next).Drops?.FirstOrDefault(d=>d.Tool is null or EnumTool.Knife)?.GetNextItemStack();
            map.BreakBlock(next,null,0);
            if (gives!=null)
            {
                var slot=new DummySlot(gives);
                foreach (var to in b.Pack.Where(s=>s.Empty || s.CanTakeFrom(slot)).OrderBy(s=>s.Empty).ToArray()) if (!slot.Empty) slot.TryPutInto(World,to,slot.StackSize);
                foreach (var s in b.Pack) s.MarkDirty();
                Carrier().storeInv();
                VerifyCook(slot.Empty,"My pack is full");
            }
            return false;
        }

        // At a chest: what they need goes into the pack, is made beside the tools, and comes back.
        internal bool Make(string duty,IPlayer owner,Site chest,Site bench,Handwork.Step step)
        {
            var work=step.Work;
            int free=FreePockets(duty), times=Math.Min(step.Times,64);
            int Stacks(string code,int count) => (count+StackOf(code)-1)/StackOf(code);
            while (times>1 && (work.From.Sum(f=>Stacks(f.Code,f.Count*times))>free || Stacks(work.Makes,work.Count*times)>free)) times--;
            if (work.From.Sum(f=>Stacks(f.Code,f.Count*times))>free || Try(owner,work,work.Tool==null ? null : Tool(Storehouse(World,Block(bench),owner),work.Tool)?.Itemstack.Clone())==null) return false;
            StartAside(Society.Actions.MakeJob(duty,NewTicket()),owner,new() {["goods"]=Block(chest),["tools"]=Block(bench),["store"]=Block(chest)},
                work.From.Select(f=>new Parcel("game:"+f.Code,f.Count*times,Thing(NameOf(f.Code)))).ToArray(),null,work.Makes);
            return true;
        }
        static string Thing(string name) => name.Split(" (")[0].ToLowerInvariant(); // "Hay (Grass)" is hay.
        static ItemSlot Tool(IInventory chest,string tool) => chest?.Where(s=>IsTool(s,tool)).OrderBy(s=>s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack)).FirstOrDefault();

        // Once by the recipe of the game, on copies. Null when this world has another recipe for it.
        ItemStack Try(IPlayer owner,Handwork.Work work,ItemStack tool)
        {
            ItemStack New(string code,int count) => World.GetBlock(new AssetLocation("game",code)) is { } block ? new(block,count) : World.GetItem(new AssetLocation("game",code)) is { } item ? new(item,count) : null;
            foreach (var recipe in World.GridRecipes.Where(r=>r.Enabled && r.RequiresTrait==null && r.Output?.ResolvedItemStack is { } o && o.StackSize==work.Count && o.Collectible.Code.Domain=="game" && o.Collectible.Code.Path==work.Makes))
            {
                var grid=new ItemSlot[recipe.Width*recipe.Height]; var taken=new Dictionary<string,int>(); ItemSlot blade=null;
                for (int i=0;i<grid.Length;i++)
                {
                    grid[i]=new DummySlot();
                    if (i>=recipe.ResolvedIngredients.Length || recipe.ResolvedIngredients[i] is not { } part) continue;
                    if (part.IsTool) { if (tool!=null && blade==null) (blade=grid[i]).Itemstack=tool; continue; }
                    foreach (var (code,_) in work.From)
                        if (New(code,part.Quantity) is { } stack && part.SatisfiesAsIngredient(stack)) { grid[i].Itemstack=stack; taken[code]=taken.GetValueOrDefault(code)+part.Quantity; break; }
                }
                if (taken.Count!=work.From.Length || work.From.Any(f=>taken.GetValueOrDefault(f.Code)!=f.Count) || !recipe.Matches(owner,World,grid,recipe.Width)) continue;
                if (recipe.ConsumeInput(owner,grid,recipe.Width) && grid.All(s=>s.Empty || s==blade)) return recipe.Output.ResolvedItemStack.Clone();
            }
            return null;
        }

        void Produce(Execution a,SideJob b,IPlayer owner)
        {
            var work=Handwork.With(b.Makes,b.Pack.Select(s=>s.Itemstack?.Collectible.Code.Path).Where(c=>c!=null)) ?? throw new InvalidOperationException("Nobody knows how to make "+b.Makes);
            var pack=b.Pack.Where(s=>!s.Empty).ToArray();
            int Has(string code) => pack.Where(s=>SmithCode(s)=="game:"+code).Sum(s=>s.StackSize);
            int times=work.From.Min(f=>Has(f.Code)/f.Count);
            VerifyCook(times>0,"There is not enough for it any more");
            var tools=work.Tool==null ? null : Storehouse(World,a.Site,owner);
            var tool=Tool(tools,work.Tool);
            VerifyCook(work.Tool==null || tool!=null,$"There is no {work.Tool} any more");
            // On copies first, so that nothing is lost when a recipe is not what it was.
            var worn=tool?.Itemstack.Clone(); ItemStack made=null; int done=0;
            for (;done<times && (worn==null || worn.Collectible.GetRemainingDurability(worn)>1);done++) made=Try(owner,work,worn) ?? throw new InvalidOperationException("The recipe is another one now");
            int count=done*work.Count, stack=made.Collectible.MaxStackSize;
            Write("unsettled",a.Intent.Token);
            foreach (var (code,each) in work.From)
            {
                int left=each*done;
                foreach (var s in pack.Where(s=>SmithCode(s)=="game:"+code)) { int take=Math.Min(left,s.StackSize); if (take>0) s.TakeOut(take); left-=take; }
            }
            VerifyCook(b.Pack.Count(s=>s.Empty)*stack>=count,"Too much for one time");
            if (tool!=null) tool.Itemstack=worn;
            foreach (var slot in b.Pack.Where(s=>s.Empty).ToArray())
            {
                if (count==0) break;
                (slot.Itemstack=made.Clone()).StackSize=Math.Min(stack,count);
                count-=slot.StackSize;
            }
            b.Goods=b.Pack.Where(s=>!s.Empty).GroupBy(SmithCode).Select(g=>new Parcel(g.Key,g.Sum(s=>s.StackSize),Thing(g.First().Itemstack.GetName()))).ToArray();
            foreach (var slot in b.Pack) slot.MarkDirty();
            tool?.MarkDirty();
            Carrier().storeInv();
            if (tools!=null) World.BlockAccessor.GetBlockEntity(a.Site).MarkDirty(true);
        }
    }
}
