using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Vintagestory.ServerMods;

namespace VillageSample
{
    // A place where people live by themselves. Village: its mark, once somebody came close enough for it to be there.
    // Trunk: the chest with what they brought along for their first house. Packs: what of that does not fit into it yet.
    // Later: what they only need when the walls and the roof stand. It stays packed until all the rest is out.
    // Heap: the chest for what they find in the land. People: for how many of them they brought a house along, and 0 when all of it comes from the land (#682). House: for which house they unpacked last. Beds: how many beds they brought so far.
    internal sealed record Camp(Site At,string Village=null,Site Trunk=null,Dictionary<string,int> Packs=null,Dictionary<string,int> Later=null,int People=0,string House=null,int Beds=0,Site Heap=null)
    {
        // #897. For how many buildings of each kind they have brought along what they cannot make yet.
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string,int> Given {get;init;}
        // #944. Planned workshops whose goods were already brought before a zone change asked for another place.
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string[] Moved {get;init;}
    }
    // Tried: how often somebody looked for a place in this world.
    internal sealed record Camps(Camp[] Places,int Tried=0)
    {
        // #892. What the villages of players keep, once those look after themselves. They are no places where a camp begins.
        public Camp[] Own {get;init;}=Array.Empty<Camp>();
    }

    // #277. The world begins with a few small camps. Their places are chosen when the mod first runs in a world. The camp is there
    // when a player first comes near, because until then nobody keeps the land loaded, and nobody could see it.
    internal sealed partial class Villages
    {
        const string CampsKey="kinandcraft:camps";
        const int InSightOf=160; // Blocks between a player and a camp that begins.
        Camps camps; bool looking, unreadable; long pause;

        Camps Wild
        {
            get
            {
                if (camps!=null) return camps;
                try { if (save.GetData(CampsKey) is { } raw) camps=JsonSerializer.Deserialize<Camps>(raw); }
                catch (Exception e) { api.Logger.Warning("The camps of this world cannot be read, so no new ones begin: {0}",e.Message); camps=new(Array.Empty<Camp>(),int.MaxValue); unreadable=true; }
                return camps=new((camps?.Places ?? Array.Empty<Camp>()).Where(c=>c?.At!=null).ToArray(),camps?.Tried ?? 0) {Own=(camps?.Own ?? Array.Empty<Camp>()).Where(c=>c?.At!=null && c.Village!=null).ToArray()};
            }
            set { if (!unreadable) save.StoreData(CampsKey,JsonSerializer.SerializeToUtf8Bytes(value)); camps=value; } // What cannot be read stays as it is, for somebody who can mend it.
        }
        internal Camp CampOf(string village) => Wild.Places.Concat(Wild.Own).FirstOrDefault(c=>c.Village==village);
        internal void Keep(Camp camp) => Wild=Wild.Own.Any(c=>c.Village==camp.Village) ? Wild with {Own=Wild.Own.Select(c=>c.Village==camp.Village ? camp : c).ToArray()} : Wild with {Places=Wild.Places.Select(c=>c.At==camp.At ? camp : c).ToArray()};
        internal void LooksAfter(Site at,string village) { if (CampOf(village)==null) Wild=Wild with {Own=Wild.Own.Append(new(at,village)).ToArray()}; }

        // Each second.
        internal void WatchCamps()
        {
            if (Broken!=null) return;
            if (!looking && Environment.TickCount64>=pause && !Founded.Any(m=>m.Placing) && Wild.Places.Length<Math.Min(Settings.Now.Villages,Settings.Now.MostVillages) && Wild.Tried<Wilds.Most) LookForPlace();
            foreach (var camp in Wild.Places.Where(c=>c.Village==null))
            {
                if (Wild.Places.Count(c=>c.Village!=null)>=Settings.Now.Villages) return; // The admin wants fewer now.
                if (Founded.Count()>=Settings.Now.MostVillages || People+2>Settings.Now.MostVillagers) return;
                if (!api.World.AllOnlinePlayers.Any(p=>Founder.Here(p) && p.Entity is { Alive: true } e && e.Pos.Dimension==0 && Far(camp.At,e.Pos.X,e.Pos.Z)<=InSightOf) || !Open(camp.At,24)) continue;
                SetUp(camp);
                return;
            }
        }

        bool Open(Site at,int reach)
        {
            const int size=GlobalConstants.ChunkSize;
            for (int x=(at.X-reach)/size;x<=(at.X+reach)/size;x++) for (int z=(at.Z-reach)/size;z<=(at.Z+reach)/size;z++)
                if (api.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos(x*size,at.Y,z*size,at.Dimension))==null) return false;
            return true;
        }

        // The game makes the land around a place, and then somebody looks whether people would live there.
        void LookForPlace()
        {
            var spawn=api.World.DefaultSpawnPosition.AsBlockPos;
            int tried=Wild.Tried;
            var (dx,dz)=Wilds.Spot(api.World.Seed,tried);
            var at=new Site(spawn.X+dx,0,spawn.Z+dz,0);
            Wild=Wild with {Tried=tried+1};
            if (tried+1==Wilds.Most) api.Logger.Notification("Village: this world has no more places where people would begin a village by themselves. {0} of {1} were found.",Wild.Places.Length,Settings.Now.Villages);
            const int size=GlobalConstants.ChunkSize, wide=Wilds.Reach+16;
            if (at.X<wide || at.Z<wide || at.X>=api.WorldManager.MapSizeX-wide || at.Z>=api.WorldManager.MapSizeZ-wide || !Lonely(at)) return;
            looking=true;
            api.WorldManager.LoadChunkColumnPriority((at.X-wide)/size,(at.Z-wide)/size,(at.X+wide)/size,(at.Z+wide)/size,new ChunkLoadOptions {OnLoaded=()=>
            {
                looking=false; pause=Environment.TickCount64+2000; // The server has more to do than this.
                if (!ReferenceEquals(api.WorldManager.SaveGame,save) || Founded.Any(m=>m.Placing)) return;
                try
                {
                    var watch=System.Diagnostics.Stopwatch.StartNew();
                    var found=Wilds.Middle(Looks(),at.X,at.Z,tried,middle=>Membership.Room(api.World.BlockAccessor,middle),out string why);
                    api.Logger.VerboseDebug("A place for a camp at {0}, {1}: {2}, after {3} ms.",dx,dz,found?.ToString() ?? why,watch.ElapsedMilliseconds);
                    if (found is not { } middle || !Lonely(new(middle.X,middle.Y,middle.Z,0)) || Lived(new(middle.X,middle.Y,middle.Z,0))) return;
                    Wild=Wild with {Places=Wild.Places.Append(new(new(middle.X,middle.Y,middle.Z,0))).ToArray()};
                    api.Logger.Notification("Village: people will live at {0}. Nobody has been there yet.",Membership.DisplayLocation(api.World,new BlockPos(middle.X,middle.Y,middle.Z,0)));
                }
                catch (Exception e) { api.Logger.Warning("Nobody could look for a place for a camp: {0}",e); }
            }});
        }

        // Far from other villages and camps, from traders and from the places of the story, and on no land that somebody claimed.
        bool Lonely(Site at,Site self=null)
        {
            const int wide=Wilds.Reach+16;
            var around=new Cuboidi(at.X-wide,0,at.Z-wide,at.X+wide,api.WorldManager.MapSizeY,at.Z+wide);
            return Founded.Select(v=>v.Centre).Concat(Wild.Places.Select(c=>c.At).Where(p=>p!=self)).All(p=>p.Dimension!=0 || Far(p,at.X+.5,at.Z+.5)>=Wilds.Apart) &&
                api.World.Claims.All?.Any(c=>c.Areas?.Any(a=>a.Intersects(around))==true)!=true && !Taken(around).Any(t=>t.Intersects(around));
        }
        // Somebody sleeps there or has put a door there, where the land is loaded. A small house of stone looks like a rock from above.
        // A ruin that the world came with is no reason, and neither is what lies far below them. (#351)
        bool Lived(Site at)
        {
            const int size=GlobalConstants.ChunkSize, wide=Wilds.Reach;
            if (BegunNear(at,wide)) return true; // #911
            var ruins=Made(new(at.X-wide-size,0,at.Z-wide-size,at.X+wide+size,0,at.Z+wide+size)).Select(m=>m.Location).ToArray();
            for (int x=(at.X-wide)/size;x<=(at.X+wide)/size;x++) for (int z=(at.Z-wide)/size;z<=(at.Z+wide)/size;z++) for (int y=0;y<api.WorldManager.MapSizeY/size;y++)
                foreach (var thing in api.WorldManager.GetChunk(x,y,z)?.BlockEntities?.Values.ToArray() ?? Array.Empty<BlockEntity>())
                    if (thing.Pos.Y>=at.Y-SettlementLogic.VerticalRadius && thing.Block?.Code?.Path.Contains("ruined",StringComparison.Ordinal)!=true &&
                        (thing is BlockEntityBed || thing.GetBehavior<BEBehaviorDoor>()!=null) && !ruins.Any(r=>r.ContainsOrTouches(thing.Pos)))
                    {
                        api.Logger.VerboseDebug("Somebody has {0} at {1}.",thing.Block?.Code,thing.Pos);
                        return true;
                    }
            return false;
        }
        // What the game put there itself. Its regions are known as soon as the land is.
        IEnumerable<Cuboidi> Taken(Cuboidi around)
        {
            foreach (var (_,place) in (IEnumerable<KeyValuePair<string,StoryStructureLocation>>)api.ModLoader.GetModSystem<GenStoryStructures>()?.Structures ?? Array.Empty<KeyValuePair<string,StoryStructureLocation>>())
                if (place?.Location is { } story) yield return story.Clone().GrowBy(64,0,64);
            foreach (var built in Made(around)) if (built.Group=="trader") yield return built.Location;
        }
        IEnumerable<GeneratedStructure> Made(Cuboidi around)
        {
            int size=api.WorldManager.RegionSize;
            for (int x=around.MinX/size;x<=around.MaxX/size;x++) for (int z=around.MinZ/size;z<=around.MaxZ/size;z++)
                foreach (var built in api.WorldManager.GetMapRegion(x,z)?.GeneratedStructures?.ToArray() ?? Array.Empty<GeneratedStructure>())
                    if (built?.Location!=null) yield return built;
        }

        internal System.Func<int,int,Look> Looks()
        {
            var map=api.World.BlockAccessor; var at=new BlockPos(0);
            return (x,z)=>
            {
                bool tree=false;
                at.Set(x,map.GetRainMapHeightAt(x,z),z);
                for (;at.Y>1;at.Down())
                {
                    var block=map.GetBlock(at);
                    if (map.GetBlock(at,BlockLayersAccess.Fluid) is { Id: >0 } wet) return new(null,Water:wet.Code.Path.StartsWith("water",StringComparison.Ordinal) || Resident.Frozen(wet),Tree:tree);
                    if (block.Id==0 || block.BlockMaterial is EnumBlockMaterial.Plant or EnumBlockMaterial.Leaves or EnumBlockMaterial.Snow) continue;
                    if (block.Code.Path.StartsWith("log-grown-",StringComparison.Ordinal)) { tree=true; continue; }
                    if (Membership.Natural(block)) return new(at.Y+1,Tree:tree);
                    return new(null,Tree:tree,Built:block.BlockMaterial is not EnumBlockMaterial.Stone);
                }
                return new(null);
            };
        }

        // A fire, a bed of hay for each of them, and four chests: for their house, for tools and food, and two that are still empty.
        void SetUp(Camp camp)
        {
            var map=api.World.BlockAccessor; var looks=Looks(); var at=new BlockPos(camp.At.Dimension);
            var draw=api.World.Rand;
            int people=Math.Min(draw.Next(2,6),Settings.Now.MostVillagers-People);
            var known=new Dictionary<(int,int),int?>();
            int? Ground(int x,int z) => known.TryGetValue((x,z),out var seen) ? seen : known[(x,z)]=looks(x,z) is { Ground: { } y, Tree: false } && Resident.Empty(map.GetBlock(at.Set(x,y,z))) && Resident.Empty(map.GetBlock(at.Set(x,y+1,z))) ? y : null;
            (Cell[] Heads,string[] Feet,Cell[] Chests)? laid=null; Cell fire=default;
            // Somebody may have come first: a claim, a house, or another village.
            if (Lonely(camp.At,camp.At) && !Lived(camp.At)) foreach (var (x,z) in from i in Enumerable.Range(-12,25) from j in Enumerable.Range(-12,25) orderby i*i+j*j,i,j select (camp.At.X+i,camp.At.Z+j))
                if (Ground(x,z) is { } y && (laid=Wilds.Lay(Ground,fire=new(x,y,z),people,4))!=null) break;
            if (laid is not { } plan || Refuses(fire) is { } why)
            {
                // Something changed there since, or somebody lives there now.
                api.Logger.Notification("Village: nobody can live at {0} any more, so they go somewhere else.",Membership.DisplayLocation(api.World,new BlockPos(camp.At.X,camp.At.Y,camp.At.Z,camp.At.Dimension)));
                Wild=Wild with {Places=Wild.Places.Where(c=>c.At!=camp.At).ToArray()};
                return;
            }
            void Put(Cell c,string code)
            {
                at.Set(c.X,c.Y+1,c.Z); if (map.GetBlock(at).Id!=0) map.SetBlock(0,at);
                at.Set(c.X,c.Y,c.Z); map.SetBlock(api.World.GetBlock(new AssetLocation("game",code)).Id,at);
            }
            Put(fire,"firepit-cold");
            for (int n=0;n<plan.Heads.Length;n++)
            {
                var foot=BlockFacing.FromCode(plan.Feet[n]).Normali;
                Put(plan.Heads[n],"bed-hay-head-"+plan.Feet[n]);
                Put(plan.Heads[n] with {X=plan.Heads[n].X+foot.X,Z=plan.Heads[n].Z+foot.Z},"bed-hay-feet-"+plan.Feet[n]);
            }
            foreach (var chest in plan.Chests) Put(chest,"chest-south");
            Site There(Cell c) => new(c.X,c.Y,c.Z,camp.At.Dimension);
            Fill(There(plan.Chests[1]),new() {["axe-felling-copper"]=1,["saw-copper"]=1,["knife-generic-copper"]=1,["pickaxe-copper"]=1,["hammer-copper"]=1,["torch-basic-lit-up"]=4});
            Fill(There(plan.Chests[3]),new() {["bread-spelt-perfect"]=2*people}); // #495. Out of the chest that everybody eats from.
            var village=Next;
            string mark=village.Settle(There(fire),Name(save.SavegameIdentifier+"/camp/"+camp.At.X+"/"+camp.At.Z,There(fire)),Wilds.People(people,Arrivals.Trades,draw.Next),plan.Heads.Select(There).ToArray());
            // #682. Tools, bread and beds of hay are all that they have. Where hardly a tree stands they could not begin like that.
            int trees=0; for (int x=-Wilds.Reach;x<=Wilds.Reach;x++) for (int z=-Wilds.Reach;z<=Wilds.Reach;z++) if (looks(camp.At.X+x,camp.At.Z+z).Tree) trees++;
            bool brings=Settings.Now.BringHouses || trees<Wilds.Grove;
            api.Logger.Notification("Village: {0} trees stand around the new camp, so {1}.",trees,brings ? "they bring what their first house takes" : "all of it comes from the land");
            Keep(camp with {Village=mark,Trunk=There(plan.Chests[0]),Heap=There(plan.Chests[3]),People=brings ? people : 0});
        }
        string Refuses(Cell fire) => Founded.Any(v=>v.Centre.Dimension==0 && (Far(v.Centre,fire.X+.5,fire.Z+.5)<Apart || v.Estate.Has(fire.X,fire.Z,Apart/2))) ? "close" : null;

        // As much as there is room for. Says what is left. What comes first in the list goes in first, and each thing gets one
        // slot before any gets a second: five beds in the way of the roof would hold up the whole house.
        internal Dictionary<string,int> Fill(Site chest,Dictionary<string,int> goods,int free=0) => Fill(chest,Fill(chest,goods,free,1),free,int.MaxValue);
        Dictionary<string,int> Fill(Site chest,Dictionary<string,int> goods,int free,int slots)
        {
            var left=new Dictionary<string,int>();
            if (api.World.BlockAccessor.GetBlockEntity(new BlockPos(chest.X,chest.Y,chest.Z,chest.Dimension)) is not BlockEntityContainer box) return goods;
            foreach (var (code,count) in goods)
            {
                var name=new AssetLocation("game",code); int rest=count;
                if (((CollectibleObject)api.World.GetItem(name) ?? api.World.GetBlock(name)) is not { Id: >0 } what || Sold(api.World,what) is not { } kind) { api.Logger.Warning("The game has no {0} for a camp.",code); continue; }
                bool Same(ItemSlot s) => !s.Empty && s.Itemstack.Equals(api.World,kind,GlobalConstants.IgnoredStackAttributes);
                foreach (var slot in box.Inventory.Where(s=>s.Empty || Same(s)).OrderBy(s=>s.Empty).ToArray())
                {
                    if (slot.Empty && (box.Inventory.Count(s=>s.Empty)<=free || box.Inventory.Count(Same)>=slots)) break;
                    int more=Math.Min(rest,what.MaxStackSize-slot.StackSize);
                    if (more<=0) continue;
                    if (slot.Empty) (slot.Itemstack=kind.Clone()).StackSize=more; else slot.Itemstack.StackSize+=more;
                    slot.MarkDirty();
                    if ((rest-=more)==0) break;
                }
                if (rest>0) left[code]=rest;
            }
            box.MarkDirty(true);
            return left;
        }

        // Something as it is new. A chest is more than its name: without what the game adds to it nobody could put it down.
        internal static ItemStack Sold(IWorldAccessor world,CollectibleObject what) => what.CreativeInventoryStacks is not { Length: >0 } all || what.CreativeInventoryTabs?.Length>0 ? new(what) :
            all.SelectMany(s=>s.Stacks ?? Array.Empty<JsonItemStack>()).Where(s=>s.ResolvedItemstack!=null || s.Resolve(world,"camp",false)).Select(s=>s.ResolvedItemstack).FirstOrDefault(s=>s.Collectible==what)?.Clone();
    }

    // What a village does that belongs to nobody. It acts for itself, by the same rules as a founder in survival mode.
    internal sealed partial class Membership
    {
        internal bool Alone => Known()?.Owner.StartsWith(Founder.Itself,StringComparison.Ordinal)==true;
        internal static bool Natural(Block block) => Plain.Natural(block);
        double nextHouse, nextAhead, nextAsked, nextLarger;
        readonly Dictionary<string,double> sheltered=new(); // For each kind of shelter, until when they think of no other one of it.

        // It begins with these people around its fire.
        internal string Settle(Site fire,string name,(string Duty,string Sex)[] people,Site[] beds)
        {
            var v=Register.Found(save.SavegameIdentifier,Founder.Itself+Guid.NewGuid().ToString("N"),name,fire,Beginning(fire)).SetLiving(true);
            Store(null,v);
            Laid=beds;
            var middle=new Cell(fire.X,fire.Y,fire.Z);
            var ways=Resident.Around(api.World.BlockAccessor,middle,fire.Dimension).Ways.Where(w=>Math.Abs(w.Key.X-fire.X)<=5 && Math.Abs(w.Key.Z-fire.Z)<=5).Select(w=>w.Key).ToList();
            foreach (var (duty,sex) in people)
            {
                if (ways.Count==0) break;
                var at=ways[api.World.Rand.Next(ways.Count)]; ways.Remove(at);
                var who=Bring(Arrivals.Kind(duty,sex),at,middle,fire.Dimension); who.Practise(duty);
                Coming=Coming.Come(new(who.Read("identity"),who.GetName(),duty,Hour));
            }
            Coming=Coming with {Next=Hour+Day*4}; // For a while they are among themselves.
            api.Logger.Notification("Village: {0} is a camp of {1} at {2}.",name,Coming.Waiting.Length,Location(Block(fire)));
            return v.Id;
        }

        // Each second. One thing at a time.
        internal void WatchOwn()
        {
            if (Read() is not { } v || dayActive || Rights(v) is not IServerPlayer) return;
            if (!Alone) Villages.Of(api)?.LooksAfter(v.Centre,v.Id); // #892
            v=Tidy(v); // The server ended while somebody was moving in.
            WatchSleepers(v);
            Missed(v);
            Unpack(v);
            // #892. In a village of a player the player decides who comes to live there. Whoever lives there moves by themselves.
            if (TakeIn(v,Alone ? Coming.Waiting : Coming.Waiting.Where(g=>g.Moves)) || MoveIn(v) || MoveTogether(v)) return;
            if (Retire(v)) return;
            WatchWall();
            WatchPond();
            if (Read() is not { } current) return;
            WantRoofs(current); // #694. With the piece of the wall that they have just begun.
        }

        // Whoever is here without a home gets the best free bed. True while somebody thinks about it.
        bool TakeIn(Register v,IEnumerable<Guest> guests)
        {
            if (!Alone && pending is { } other && Founder.Here(other.Issuer)) { if (!other.Decision.IsCompleted || Environment.TickCount64<other.Offer.Deadline) return true; } // The founder is about to hire somebody.
            else if (pending is { } asked && asked.Offer.Owner==v.Owner)
            {
                if (!asked.Decision.IsCompleted && Environment.TickCount64<asked.Offer.Deadline) return true;
                var said=asked; string ticket=said.Offer.Ticket;
                try
                {
                    if (Founder.Beside(said.Person,v.Owner) is not { } self) return false;
                    string answer=Handle(self,new[] {"review",ticket});
                    if (reviewed==ticket) { Handle(self,new[] {"confirm",ticket}); return true; }
                    api.Logger.VerboseDebug("Village: {0} does not live in {1} yet: {2}",said.Person.GetName(),v.Name,answer);
                }
                catch (InvalidOperationException e) { api.Logger.VerboseDebug("Village: {0} does not live in {1} yet: {2}",said.Person.GetName(),v.Name,e.Message); }
                pending=null; nextAsked=Hour+.25;
                return false;
            }
            if (admitting.Count>0) return true;
            if (Hour<nextAsked) return false;
            foreach (var guest in guests.Where(g=>v.Active(g.Person,Hour)==null))
            {
                if (Loaded(guest.Person) is not { } who || who.Assigned || who.Settling || who.MountedOn!=null) continue;
                if (Founder.Beside(who,v.Owner) is not { } self || (promised.TryGetValue(guest.Person,out var theirs) && Available(v,self,theirs) ? theirs : Families.Of(guest.Person) is { Settled: false } kid ? Cot(v,self,Orphans.Carers(kid,Families).ElementAtOrDefault(0) ?? "",Orphans.Carers(kid,Families).ElementAtOrDefault(1) ?? "") : FreeBed(v,self,false,guest.Moves ? MovesTo(v) : null)) is not { } best) { nextAsked=Hour+.25; api.Logger.VerboseDebug("Village: there is no bed for {0} in {1}.",who.GetName(),v.Name); return false; }
                var picked=bed; // The one that the founder looked at last.
                bed=best;
                try { Handle(self,new[] {"offer",who.EntityId.ToString(),guest.Duty,"stay"}); return true; }
                catch (InvalidOperationException e) { nextAsked=Hour+.25; api.Logger.VerboseDebug("Village: {0} cannot live in {1}: {2}",who.GetName(),v.Name,e.Message); return false; }
                finally { bed=picked; }
            }
            return false;
        }

        bool Indoors(Site p) => Map.At(new(p.X,p.Y,p.Z)) is { } here && here.Room.Shape?.Cover==Cover.Closed || Grows(p);

        // After a restart the village has to look at its houses first. Until then nobody says that they have no roof.
        bool Unsure(Site p) => Map.Unsure(new(p.X,p.Y,p.Z));

        // Whoever sleeps under the open sky moves into a house as soon as there is a bed for them.
        bool MoveIn(Register v)
        {
            if (Waits) return false; // #918
            foreach (var g in Members(v).Where(g=>g.Current(Hour) && !g.AwaitingReceipt && (Alone || g.Terms.Stays) && !Indoors(g.Terms.Bed) && !Unsure(g.Terms.Bed)).OrderBy(g=>Turn(g.Terms.Person)).ToArray()) // #549
            {
                if (Loaded(g.Terms.Person) is not { } who || who.Assigned || who.Settling || who.MountedOn!=null || who.InTalk || Founder.Beside(who,v.Owner) is not { } self) continue;
                if (FreeBed(v,self,false,MovesTo(v)) is not { } better || !Indoors(better)) continue;
                if (!Alone) promised[g.Terms.Person]=better;
                Store(v,v.Release(v.Owner,g.Terms.Ticket)); // They keep their workplace.
                Coming=Coming.Come(new(g.Terms.Person,who.GetName(),g.Terms.Duty,Hour,Moves:!Alone));
                return true;
            }
            return false;
        }

        int rising; // How many houses they were building at the last look.
        // The first goal of a village: a roof over everybody. What comes after it is #279.
        void WantRoofs(Register v)
        {
            // Two small houses find a place where a large one does not.
            bool smaller=noPlace>1;
            var members=Members(v);
            var open=Open(v); int homes=open.Count(Works.Home);
            if (homes<rising) nextHouse=Hour+1; // Now that it stands, somebody has to find the free beds in it first. Then comes the next one.
            rising=homes;
            Forget(open);
            void Again() => rising=Open(Read() ?? v).Count(Works.Home); // What they give up is not finished, and they think again at once.
            foreach (var begun in open)
            {
                if (!begun.Razes && !Ringwork.OfWall(begun.Plan) && begun.Plan is not (Pen or Kiln or Barn or Garden.Name or Glasshouse.Plan) &&
                    CampTools.WaitsForBedsAfter(begun.Plan,begun.Razes,Standing(begun).Pieces.Any(p=>p.Role=="bed")))
                    nextHouse=Hour+1; // Once it stands, somebody has to find the free beds in it first. Non-bed structures do not wait (#693).
                if (begun.Unfurnished && !begun.Quit && ClosedShop.Stands(Resident.Missing(api.World,begun,Standing(begun)))) { Furnish(v,begun); return; } // #875
                // Nobody brings anything for this one, and nobody gathers for it. So they think again (#341).
                if (Glasshouse.CancelUnpacked(begun.Plan,begun.Land,begun.Razes) && Villages.Of(api)?.CampOf(v.Id) is { People: >0, House: { } last } && last!=begun.Id && Unpacked(v))
                {
                    api.Logger.Notification("Village: {0} gives up a house for which nobody brings anything.",v.Name);
                    GiveUp(v,begun);
                    nextHouse=Hour; Again();
                    return;
                }
                if (begun.Razes && Stuck(v,begun) || !begun.Razes && (HeldUp(v,begun) || CutOff(v,begun))) { Again(); return; }
                // Whoever began it is gone. The next builder goes on with it.
                if (v.Active(begun.Person,Hour)==null && members.Where(g=>g.Terms.Duty=="builder" && g.Current(Hour)).OrderBy(g=>open.Count(b=>b.Person==g.Terms.Person)).FirstOrDefault() is { } next) { Keep(begun with {Person=next.Terms.Person}); return; }
            }
            // #843. The house that they have begun stands still, because nobody gets wood for it.
            if (open.FirstOrDefault(b=>Works.Home(b) && b.Land && !b.Razes && b.Was==null) is { } roofless && Rights(v) is { } lord)
            {
                if (!InSight(Standing(roofless),roofless.At.Dimension) || Gatherers(v,lord)) stranded=null; // Out of sight there is neither a tree nor a chest.
                else if (SendForHouse(v,members,Resident.Missing(api.World,roofless,Standing(roofless)).Length)) { Keep(roofless with {Land=false}); return; }
            }
            // #602. A hole in the wall does not wait for a house. Whoever has nothing to build mends it, and else whoever builds what matters least.
            var idle=members.FirstOrDefault(g=>g.Terms.Duty=="builder" && open.All(b=>b.Person!=g.Terms.Person) && Loaded(g.Terms.Person)!=null);
            if (open.Length>0)
            {
                if (open.All(b=>!b.Mends) && Loaded(idle?.Terms.Person ?? open[^1].Person) is { } mason && (Mend(v,mason) || MendPond(v,mason))) return;
                if (idle==null) { nextHouse=homes>0 ? Hour+1 : Hour; return; } // #693. After a piece of the wall nobody has to look for beds first.
                if (!Unpacked(v)) return; // #528. What they brought along is for their first houses, and all of them build those.
            }
            bool housed=homes>0; // A house is on its way, and nobody thinks of one more before it stands.
            if (homeThinking!=null || wallThinking!=null || lining!=null || ponding!=null) return; // The same builder cannot begin both.
            // #834. A hole does not wait until they think of a house again either.
            if (open.Length==0 && Loaded(idle?.Terms.Person) is { } keeper && (Mend(v,keeper) || MendPond(v,keeper))) return;
            if (Hour<nextHouse && !smaller) return;
            if (members.Any(g=>Unsure(g.Terms.Bed))) return;
            int without=Math.Max(0,members.Count(g=>!Indoors(g.Terms.Bed))-open.Where(b=>Works.Home(b) && b.Was==null).Sum(b=>Standing(b).Pieces.Count(p=>p.Role=="bed")));
            if (Coming.Waiting.Any(g=>(Alone || g.Moves) && v.Active(g.Person,Hour)==null)) return;
            // #399. Whoever could not move in at first is on no list until the next look at who waits.
            if (Alone && api.World.LoadedEntities.Values.OfType<Resident>().Any(r=>r.Alive && r.Read("came")!="" && Ours(r) && members.All(g=>g.Terms.Person!=r.Read("identity")))) return;
            if ((idle ?? members.FirstOrDefault(g=>g.Terms.Duty=="builder")) is not { } builds || Loaded(builds.Terms.Person) is not { } builder || Founder.Beside(builder,v.Owner) is not { } self || BuilderFor(v,self) is not { } ready) return;
            if (open.All(b=>!b.Mends) && (Mend(v,ready) || MendPond(v,ready))) return;
            // #326. Everybody sleeps under a roof. Whoever has no place for their trade gets one, when the land gives what it takes.
            if (without==0 && Gatherers(v,self) && Craft(v,members,self) is { } craft)
            {
                nextHouse=Hour+Day/4; sheltered[craft.Name]=Hour+Day*2;
                api.Logger.Notification("Village: {0} wants {1}.",v.Name,Sheltering(craft));
                ThinkOfHome(v,ready,0,true,craft);
                return;
            }
            // #199. A couple that wants a child gets another room at the house where it lives, if there is space for it.
            // The same for a couple that sleeps in two houses with no bed to change that (#315).
            if (without==0 && !housed && Gatherers(v,self) && (Longing(v,self) ?? apart) is { } family && HouseOf(v,family) is { } home)
            {
                nextHouse=Hour+Day/4;
                api.Logger.Notification("Village: {0} in {1} want another room.",Both(family),v.Name);
                ThinkOfRoom(v,ready,home);
                return;
            }
            // #453. When theirs cannot grow they get a new house, and the old one is free for somebody else.
            if (without==0 && !housed && (Hour>=nextLarger || nextLarger-Hour>Day*2) && Gatherers(v,self) && (Longing(v,self) ?? apart) is { } large && Beds(members,large)+(Family.Wants(large,Hour,Day,Growing) ? 1 : 0) is var size && size<=Largest)
            {
                (nextLarger,nextHouse,noPlace)=(Hour+Day*2,Hour+Day/4,0);
                api.Logger.Notification("Village: {0} in {1} want a house for {2}, because no room can be added to theirs.",Both(large),v.Name,Count(size));
                ThinkOfHome(v,ready,size,true,null,true);
                return;
            }
            // #703. The fishpond is less work than the wall, and it feeds them.
            if (without==0 && open.All(b=>b.Plan!=PondPlan.Name) && WantPond(v,members,ready,self)) return;
            // #524, #686. A wall comes before a house for somebody who is not there yet, and is not held up by a free bed. Two pieces of it lean on each other, so there is one at a time, and the other builder helps with it or builds a house.
            if (without==0 && !open.Any(b=>Ringwork.OfWall(b.Plan)) && WantWall(v,members,ready,self)) return;
            int free=FreeBeds(v,self,MovesTo(v))-Expected; // One that nobody moves into holds up no house (#892).
            // #676. Where nobody can come any more, a free bed holds nobody up.
            if (free>0 && !(housed && without==0) && (without>0 || MayGrow(v,members,self))) // Somebody has only not moved in yet, or somebody new can come. The bed of a child to come is not free.
            {
                if (without>0 || Hour<nextAhead || !Alone) return; // A player hires whoever they like, and one free house is enough for that.
                if (!Ahead(v,members,builder,self,free)) { nextAhead=Hour+.25; return; } // That look over the land takes a while.
            }
            // #302. They gather for this one, because nobody brought anything along for it. The same for whoever came later (#341).
            bool more=without==0, land=more || !Brings(v);
            if (more && housed) return;
            if (more || !land || Gatherers(v,self)) stranded=null;
            else if (SendForHouse(v,members,0)) { nextHouse=Hour; return; }
            if (!more && open.Length==0 && FirstCottage(v,self))
            {
                nextHouse=Hour+Day/4;
                api.Logger.Notification("Village: {0} wants a first cottage of cob and thatch.",v.Name);
                ThinkOfHome(v,ready,Math.Min(2,without));
                return;
            }
            if (!more && open.Length==0 && PlainCottage(v,self))
            {
                nextHouse=Hour+Day/4;
                api.Logger.Notification("Village: {0} has no saw yet and wants a cottage of cob and thatch.",v.Name);
                ThinkOfCottage(v,ready,Math.Min(2,without));
                return;
            }
            if (!Alone && !CreativeConstruction && members.All(g=>g.Terms.Duty!="arborist")) { if (!more) builder.Lacking("We need a wood cutter before we can build a house"); return; }
            if (more ? !RoomForMore(v,members,self) : land && !Gatherers(v,self))
            {
                if (CampTools.NeedsSawMessage(more,land,members.Any(g=>g.Terms.Duty=="arborist"),ToolChest(v,"saw",self)!=null,Bare(v,self)))
                    builder.Lacking("We need a saw in a chest before we can build a house");
                return;
            }
            nextHouse=Hour+Day/4; // Whatever comes of it, not at once again.
            int people=more ? smaller ? 1 : 2 : Math.Min(smaller ? (noPlace+1)/2 : land ? Largest : MostPeople,without); // #682. One house for four takes hardly more than one for two.
            noPlace=0;
            api.Logger.Notification(more ? "Village: {0} wants a house for {1} more." : "Village: {0} wants a roof for {1}.",v.Name,Count(people));
            ThinkOfHome(v,ready,people,land);
        }

        // #843. Trees stand around the camp, but nobody gets to one, or nobody is left who fells them. After two days without a roof they send for what their first house takes,
        // as people do where no trees stand at all.
        (double Since,double Last,int Left)? stranded;
        bool SendForHouse(Register v,Grant[] members,int left)
        {
            if (!Alone || Villages.Of(api) is not { } all || all.CampOf(v.Id) is not { People: 0 } camp || v.Buildings?.Any(b=>Works.Home(b) && b.Done)==true) return false;
            // As long as they get on with it they still have some. And nobody waits while the land is out of sight.
            stranded=stranded is { } known && Hour>=known.Last && Hour-known.Last<Day/4 && left>=known.Left ? known with {Last=Hour} : (Hour,Hour,left);
            if (Hour-stranded.Value.Since<Day*2) return false;
            stranded=null;
            all.Keep(camp with {People=members.Length});
            api.Logger.Notification("Village: nobody in {0} gets wood for a house, so they send for what their first one takes.",v.Name);
            return true;
        }

        const int Largest=4; // So many people have a place in a house of what the land gives.
        int Beds(Grant[] members,Couple c) => OneHouse.Own(members.Select(g=>new Sleeper(g.Terms.Person,1,Families.Of(g.Terms.Person) is { Settled: false })).ToArray(),Families,c).Length;

        // Those who began here brought along what their own roofs take, and nothing for anybody else.
        bool Brings(Register v) => Villages.Of(api)?.CampOf(v.Id) is { } camp && camp.Beds<camp.People;
        // Nothing comes any more of what they brought.
        bool Unpacked(Register v) => !Brings(v) && Villages.Of(api)?.CampOf(v.Id) is var camp && !(camp?.Packs?.Count>0) && !(camp?.Later?.Count>0);

        // How many houses for the largest camp could stand there, as a builder sees the land.
        internal static int Room(IBlockAccessor map,(int X,int Y,int Z) middle)
        {
            var ground=new Plain(map,0);
            return Wilds.Room(ground.At,ground.Soft,middle);
        }

        // The chest of a camp that only its builder uses. In a village of a player it is the one that the builder takes the goods from.
        internal Site Trunk => Read() is not { } v ? null : Alone ? Villages.Of(api)?.CampOf(v.Id)?.Trunk : Bench(v);

        // They brought along what their first house takes. What does not fit into the chest at once stays packed.
        void Unpack(Register v)
        {
            if (Villages.Of(api) is not { } all || all.CampOf(v.Id) is not { } camp || Trunk is not { } trunk) return;
            // Where a house for all of them has no room there are two, and they brought enough for both.
            if (camp.Beds<camp.People && v.Buildings?.FirstOrDefault(b=>!b.Done && !b.Room && !b.Land && !b.Razes && !Glasshouse.Is(b.Plan) && b.Drawing!=null) is { } house && house.Id!=camp.House)
            {
                var plan=Standing(house);
                var (first,then,made)=Brought(house,plan);
                foreach (var (code,count) in camp.Packs ?? new()) first[code]=first.GetValueOrDefault(code)+count;
                foreach (var (code,count) in camp.Later ?? new()) then[code]=then.GetValueOrDefault(code)+count;
                all.Keep(camp with {Packs=first,Later=then,House=house.Id,Beds=camp.Beds+Math.Max(1,plan.Pieces.Count(p=>p.Role=="bed"))});
                Keep(house with {Used=made});
                return;
            }
            if (camp.Packs==null) return;
            if (camp.Packs.Count==0 && camp.Later?.Count>0) all.Keep(camp=camp with {Packs=camp.Later,Later=null});
            if (camp.Packs.Count==0 || Looked(trunk)) return;
            // #323. Whoever took a load brings back what is left of it, and what they dug out. That needs the room. With several at the
            // house one of them is always out, so the others get what they can use meanwhile. (#349)
            var people=Members(v).Select(g=>(g.Terms.Duty,Who:Loaded(g.Terms.Person))).Where(p=>p.Who!=null).ToArray();
            int away=people.Where(p=>p.Who.OpenOrder is { House: not null }).Sum(p=>p.Who.Stacks);
            if (Vanished(trunk)) return; // #909. What is still packed goes into the one that they take instead.
            // Some slots are for the earth and the stones that they dig out. What lies there already needs no more room.
            int earth=(api.World.BlockAccessor.GetBlockEntity(Block(trunk)) as IBlockEntityContainer)?.Inventory.Count(s=>s.Itemstack?.Collectible.Code.Path.StartsWith("soil-",StringComparison.Ordinal)==true) ?? 0;
            int free=(v.Buildings?.Any(b=>b.Plan==Barn && !b.Done && !b.Quit)==true ? 2 : Math.Max(2,4-earth))+away; // They also put back what is left over.
            var packs=camp.Packs;
            // #420. Nobody is at the house, because something is missing. So nobody makes room any more, and nobody needs it now: what is missing goes first.
            if (people.All(p=>p.Who.OpenOrder?.House==null) && people.FirstOrDefault(p=>p.Duty=="builder" && p.Who.OpenOrder==null && !string.IsNullOrEmpty(p.Who.Read("lacking"))).Who is { } waits &&
                v.Buildings?.FirstOrDefault(b=>b.Id==camp.House && !b.Done && !b.Quit && !b.Razes) is { } half && (api.World.BlockAccessor.GetBlockEntity(Block(trunk)) as IBlockEntityContainer)?.Inventory is IInventory box)
            {
                var lacks=waits.Needing(half,Standing(half),box).Lacks.Keys.Select(k=>k.Split('.')[0]).Distinct().ToArray();
                packs=packs.OrderBy(p=>lacks.Any(l=>Material.Fits(l,p.Key)) ? 0 : 1).ToDictionary(p=>p.Key,p=>p.Value);
                free=1;
            }
            var left=all.Fill(trunk,packs,free);
            if (left.Count!=camp.Packs.Count || left.Any(l=>camp.Packs[l.Key]!=l.Value)) all.Keep(camp with {Packs=left});
        }
        // A builder has up to six stacks for their house with them. When they die, the others of a camp take that back to what
        // they brought along. On the ground it would be gone after ten minutes, and nobody could finish the house.
        internal void BringBack(IInventory pack)
        {
            if (Read() is not { } v || Villages.Of(api) is not { } all || all.CampOf(v.Id) is not { } camp || v.Buildings?.Any(b=>!b.Done && !b.Room && !b.Quit)!=true) return;
            var packs=new Dictionary<string,int>(camp.Packs ?? new());
            foreach (var slot in pack.Where(s=>s.Itemstack is { Collectible: { Tool: null } what } && (Alone || s.Itemstack.Attributes.Count==0) && what.Code.Domain=="game" && Material.All.Concat(new[] {"firewood","grass","earth"}).Any(r=>Material.Fits(r,what.Code.Path))).ToArray())
            {
                packs[slot.Itemstack.Collectible.Code.Path]=packs.GetValueOrDefault(slot.Itemstack.Collectible.Code.Path)+slot.StackSize;
                slot.Itemstack=null;
                slot.MarkDirty();
            }
            if (packs.Count==0) return;
            // Beds and chests are for later, and in the way of the walls now. They go back as well. In a village of a player that chest and what lies in it are the player's.
            var later=new Dictionary<string,int>(camp.Later ?? new());
            if (Alone && Trunk is { } trunk && api.World.BlockAccessor.GetBlockEntity(Block(trunk)) is BlockEntityContainer box && !Looked(trunk))
            {
                foreach (var slot in box.Inventory.Where(s=>s.Itemstack?.Collectible.Code is { Domain: "game" } code && Material.All.Where(r=>Material.Fits(r,code.Path)).ToArray() is { Length: >0 } roles &&
                    !roles.Any(r=>Material.Frame(r) || r is "woodfloor" or "stonefloor")).ToArray())
                {
                    later[slot.Itemstack.Collectible.Code.Path]=later.GetValueOrDefault(slot.Itemstack.Collectible.Code.Path)+slot.StackSize;
                    slot.Itemstack=null;
                    slot.MarkDirty();
                }
                box.MarkDirty(true);
            }
            all.Keep(camp with {Packs=packs,Later=later.Count>0 ? later : null});
        }
        // Not under the hands of a player.
        bool Looked(Site chest) => api.World.BlockAccessor.GetBlockEntity(Block(chest)) is IBlockEntityContainer box && api.World.AllOnlinePlayers.Any(p=>box.Inventory.HasOpened(p));

        // The rock below this place, and the wood that most of the trees around it are of. Null when there is none.
        string Rock(BlockPos at)
        {
            var map=api.World.BlockAccessor; var p=at.Copy();
            for (p.Y=map.GetTerrainMapheightAt(at);p.Y>0;p.Y--)
                if (map.GetBlock(p).Code?.Path is { } code && code.StartsWith("rock-",StringComparison.Ordinal)) return code.Split('-')[1];
            return null;
        }
        string Wood(BlockPos at)
        {
            const int far=48;
            var map=api.World.BlockAccessor; var p=at.Copy(); var seen=new Dictionary<string,int>();
            for (p.X=at.X-far;p.X<=at.X+far;p.X++) for (p.Z=at.Z-far;p.Z<=at.Z+far;p.Z++)
            {
                p.Y=map.GetRainMapHeightAt(p.X,p.Z);
                if (p.Y>0 && map.GetBlock(p) is { BlockMaterial: EnumBlockMaterial.Leaves } leaves && leaves.Variant["wood"] is { Length: >0 } wood) seen[wood]=seen.GetValueOrDefault(wood)+1;
            }
            return seen.OrderByDescending(w=>w.Value).ThenBy(w=>w.Key,StringComparer.Ordinal).Select(w=>w.Key).FirstOrDefault();
        }

        // What the game has, with what is of the stone and the wood of this place first.
        string[] Sold(Building house) => Load.Local(api.World.Blocks.Where(b=>b?.Code?.Domain=="game" && b.Id!=0 && (b.CreativeInventoryTabs?.Length>0 || b.CreativeInventoryStacks?.Length>0)).OrderBy(b=>b.CreativeInventoryTabs?.Length>0 ? 0 : 1).Select(b=>b.Code.Path)
            .Concat(new[] {"firewood","drygrass"}),Rock(Block(house.At)),Wood(Block(house.At)));
        (Dictionary<string,int> First,Dictionary<string,int> Then,Dictionary<string,string> Made) Brought(Building house,Plan plan)
        {
            var sold=Sold(house);
            int spoil=plan.Pieces.Count(p=>p.Digs && Resident.Soil(api.World.BlockAccessor.GetBlock(new BlockPos(p.At.X,p.At.Y,p.At.Z,house.At.Dimension))));
            var (goods,after,made)=Load.Brought(plan,house.InOrder(plan),spoil,sold,out var none,house.Used);
            // #675. A glassworks brings enough extra firebricks for about nine fires after breaking and rebuilding its bloomery.
            if (plan.Pieces.Any(p=>p.Role=="bloomery"))
                after[GlassParts.BrickPath]=after.GetValueOrDefault(GlassParts.BrickPath)+GlassParts.StartingFirebricks;
            if (none.Length>0) api.Logger.Warning("The game has nothing for these parts of a house: {0}",string.Join(", ",none));
            api.Logger.Notification("Village: for their first house at {0} they brought {1}.",DisplayLocation(api.World,Block(house.At)),string.Join(", ",goods.Concat(after).Select(g=>g.Value+" "+g.Key)));
            return (goods,after,made);
        }
    }
}
