using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #163. Where houses stand. The player chooses the place, sees the outline there, and then gives the order.
    internal sealed partial class Membership
    {
        const int OutlineSlot=5163, OutlineTime=120000;
        readonly Dictionary<string,Building> chosenHouses=new();
        readonly Dictionary<string,long> outlineEnds=new();
        bool chosenPaused;
        string chosenBuyerUid, startingHouseId;
        Dictionary<string,Plan> plans;

        Dictionary<string,Plan> Plans => plans ??= api.Assets.GetMany("config/villagerplans/","kinandcraft")
            .ToDictionary(a=>a.Name.Replace(".json",""),a=>Plan.Read(a.ToText()));

        // #199. A house that was to have another room and stays as it was needs nobody any more.
        internal bool Planned(string id) => Read()?.Buildings?.FirstOrDefault(b=>b.Id==id) is { } house &&
            !(house.Done && !house.Room && Standing(house) is var plan && Resident.Missing(api.World,house,plan).Length==0 && Resident.Steps(api.World,house,plan).Length==0);
        internal (Building,Plan) House(string id)
        {
            var house=Read()?.Buildings?.FirstOrDefault(b=>b.Id==id) ?? throw new InvalidOperationException("The building is not planned any more");
            return (house,Standing(house));
        }

        // What this villager builds next: the place that the player just chose, or else what is not finished yet.
        internal (Building,Plan) HouseFor(Resident who)
        {
            string id=who.Read("identity");
            if (startingHouseId!=null && Read()?.Buildings?.FirstOrDefault(b=>b.Id==startingHouseId && !b.Done && !b.Quit && !b.Room) is { } targeted)
                return (targeted,Standing(targeted));
            var chosen=chosenPaused || chosenBuyerUid==null ? null : chosenHouses.GetValueOrDefault(chosenBuyerUid);
            var house=chosen ?? (Read() is { } v ? Own(v,who) : null) ?? Read()?.Buildings?.Where(b=>!b.Done && !b.Room && (b.Person==id || Loaded(b.Person)?.OpenOrder==null))
                .OrderBy(b=>b.Person!=id).ThenBy(b=>who.Pos.SquareDistanceTo(b.At.X,b.At.Y,b.At.Z)).FirstOrDefault() ??
                throw new InvalidOperationException("Show the builder first where the door should be.");
            var plan=Standing(house);
            // Something may have changed there since the player chose the place.
            if (house!=chosen) return (house,plan);
            var order=house.Order;
            if (Hindrance(Read(),Rights(Read()),plan,ref order) is { } problem) throw new InvalidOperationException(problem);
            return (house with {Order=order},plan);
        }

        internal void Keep(Building house)
        {
            var v=Read();
            Store(v,v.Build(house));
            foreach (string uid in chosenHouses.Where(kv=>kv.Value.Id==house.Id).Select(kv=>kv.Key).ToArray())
            {
                chosenHouses.Remove(uid);
                if (api.World.PlayerByUid(uid) is { } owner) Outline(owner,null);
            }
        }

        // The builder reports from two steps in front of the door. That place stays free.
        internal BlockPos Front(Building house,Plan plan)
        {
            var at=plan.Front[1];
            return new(at.X,at.Y,at.Z,house.At.Dimension);
        }

        // #237. Everything but the floor is there. Wanting says what is not in the chest for the rest.
        internal void Stands(Resident who,Building house,Plan plan,Piece[] rest,string wanting)
        {
            if (Listener(Read()) is { } owner)
                Say(owner,$"{who.GetName()}: The {plan.Name} at {Location(Front(house,plan))} can be {(plan.Pieces.Any(p=>p.Role=="bed") ? "lived in" : "used")}. I will {(rest.All(p=>p.Floor) ? "lay the floor" : "finish the inside")} "+
                    (wanting=="" ? "next." : $"when I have {wanting}."));
        }

        // Blocks that they stood on and cannot get at any more. They are the player's then.
        internal void Leave(Resident who,Building house,Plan plan,Cell[] steps)
        {
            Keep(house with {Steps=Kept(house,plan,steps)});
            if (Listener(Read()) is { } owner)
                Say(owner,$"{who.GetName()}: I cannot take away what I stood on at {Location(new BlockPos(steps[0].X,steps[0].Y,steps[0].Z,house.At.Dimension))}"+(steps.Length>1 ? $" and {steps.Length-1} more." : "."));
        }
        static int[] Kept(Building house,Plan plan,IEnumerable<Cell> gone) => house.Steps?.Except(gone.Select(c=>Footholds.Number(plan,c))).ToArray() is {Length: >0} left ? left : null;
        // One of these blocks is put down, or taken away.
        internal void Stepped(Building house,Plan plan,Cell at,bool put) =>
            Keep(house with {Steps=put ? (house.Steps ?? Array.Empty<int>()).Append(Footholds.Number(plan,at)).Distinct().ToArray() : Kept(house,plan,new[] {at})});
        internal void Forget(Building house)
        {
            var v=Read();
            Store(v,Without(v,house));
        }

        // Stone where there should be wood, or the other way round.
        static string Instead(Building house,Plan plan)
        {
            bool Other(string role) => plan.Pieces.Any(p=>p.Role==role) && house.Used.TryGetValue(role,out string code) && !Material.Fits(role,code);
            return Other("woodfloor") ? " I had no wood for the floor, so it is of stone." : Other("stonefloor") ? " I had no stone to put around the fire, so the floor there is of wood." : "";
        }

        internal void Finished(Resident who,Building house,Plan plan)
        {
            if (house.Razes)
            {
                var all=Read();
                Store(all,all with {Buildings=Building.Usable(all.Buildings.Where(b=>b.Id!=house.Id).ToArray(),all.Estate)});
                api.Logger.Notification("Village: {0} took down the old house at {1}.",who.GetName(),Location(Front(house,plan)));
                if (Listener(all) is { } told) Say(told,$"{who.GetName()} took down the old house at {Location(Front(house,plan))}. What it was made of is in the chest.");
                return;
            }
            var beds=house.Was is { } was ? Beds(Drawn(was),house.At.Dimension).ToHashSet() : new();
            who.Did("homes"); // #549
            Keep(house.Was==null ? house with {Done=true,Since=Hour} : house with {Done=true,Was=null,Order=null}); // The order was one for the work on both.
            if (Listener(Read()) is { } owner)
            {
                var v=Read();
                var free=plan.Pieces.Where(p=>p.Role=="bed").Select(p=>new Site(p.At.X,p.At.Y,p.At.Z,house.At.Dimension)).Where(s=>!beds.Contains(s) && Available(v,owner,s)).ToArray();
                Say(owner,$"{who.GetName()} finished the {plan.Name} at {Location(Front(house,plan))}."+(free.Length switch
                {
                    0 => "", 1 => $" There is a free bed at {Location(Block(free[0]))}.", _ => $" There are {free.Length} free beds. The first one is at {Location(Block(free[0]))}."
                })+(Instead(house,plan) is {Length: >0} other ? $" {who.GetName()}:{other}" : ""));
            }
        }

        // house, house <plan>, house cancel
        string HouseCommand(IPlayer who,Register v,string[] words)
        {
            if (words.Length==2 && words[1]=="cancel")
            {
                double Away(Building b)
                {
                    var plan=b.Room || b.Drawing==null && !Plans.ContainsKey(b.Plan) ? null : Standing(b);
                    return who.Entity.Pos.SquareDistanceTo(b.At.X+(plan?.Wide ?? 1)/2.0,b.At.Y,b.At.Z+(plan?.Deep ?? 1)/2.0);
                }
                var given=(v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Done && !b.Quit || b.Kept(v.Id)).OrderBy(Away).FirstOrDefault();
                Require(given!=null && Away(given)<=24*24,"There is no unfinished building near you.");
                Outline(who,null);
                if (given.Room)
                {
                    var others=v.Buildings.Where(b=>b.Id!=given.Id);
                    // Otherwise they would come back to the same room.
                    if (!given.Done) others=others.Append(new(Guid.NewGuid().ToString("N"),given.Plan,v.Id,given.At,0,new()) {Things=Array.Empty<Piece>(),Places=new(),From=given.From,Done=true});
                    Store(v,v with {Buildings=Building.Usable(others.ToArray(),v.Estate)});
                    return given.Done ? $"The room at {Location(Block(given.At))} may become a workplace again." :
                        $"The room at {Location(Block(given.At))} will not be a workplace. Enter this again to allow it. What stands already is yours.";
                }
                // A command always works, also when they will never get what is missing.
                string open=Opened(given) ? " The old roof is open where the new room would be." : "";
                return "Nobody builds here any more. What stands already is yours."+open+(GiveUp(v,given) ? " Only what they stood on comes away." : "");
            }
            string name=words.Length==2 ? words[1] : "small-house";
            Require(Plans.ContainsKey(name),"There are plans for: "+string.Join(", ",Plans.Keys.OrderBy(k=>k))+".");
            var look=who.CurrentBlockSelection;
            Require(look!=null && InBounds(who,v,look.Position),"Look at the ground where the door should be, within five blocks.");
            var at=DoorAt(api.World.BlockAccessor,look.Position);
            var house=HouseAt(v,name,at,Facing(who.Entity.Pos,at));
            var plan=Standing(house);
            Outline(who,null);
            int[] order=null;
            string problem=Hindrance(v,As(who,v),plan,ref order);
            Outline(who,plan,problem==null);
            Require(problem==null,problem);
            chosenHouses[who.PlayerUID]=house with {Order=order};
            var needs=plan.Needs.Select(n=>$"{n.Value} {Material.Name(n.Key,n.Value)}").ToArray();
            string summary=needs.Length==1 ? needs[0] : $"{string.Join(", ",needs[..^1])} and {needs[^1]}";
            return $"The {plan.Name} can stand here. It needs {summary}.";
        }

        // The door stands on what the player looks at.
        internal static BlockPos DoorAt(IBlockAccessor map,BlockPos seen) => map.GetBlock(seen).Replaceable>=6000 ? seen : seen.UpCopy();

        // The side of a place that somebody looks at. The door faces them.
        internal static string Facing(EntityPos who,BlockPos at)
        {
            var (dx,dz)=(who.X-at.X-.5,who.Z-at.Z-.5);
            return Math.Abs(dx)>Math.Abs(dz) ? dx>0 ? "east" : "west" : dz>0 ? "south" : "north";
        }

        Building HouseAt(Register v,string name,BlockPos at,string side)
        {
            var drawn=Plans[name];
            (Cell At,string Side) Door(int turn) => drawn.Turned(turn).Entry;
            int turn=Enumerable.Range(0,4).First(n=>Door(n).Side==side);
            var door=Door(turn).At;
            return new(Guid.NewGuid().ToString("N"),name,v.Id,new(at.X-door.X,at.Y-door.Y,at.Z-door.Z,at.dimension),turn,new());
        }

        // True when there are blocks left that a builder stood on. Somebody takes them away before the village forgets the house.
        bool GiveUp(Register v,Building given)
        {
            bool rest=!given.Room && given.Steps!=null && (given.Drawing!=null || Plans.ContainsKey(given.Plan)) && Resident.Steps(api.World,given,Standing(given)).Length>0;
            if (rest) Store(v,v.Build(given with {Quit=true})); else Forget(given);
            return rest;
        }

        internal static IEnumerable<Cell> WallWork(Plan plan,Cell[] cells)
        {
            // #722. A kit marks the builder's starting tile as its entire floor. Its
            // headroom is not a foundation. Still check every block, cut and fill.
            if (plan.Anywhere && plan.Floor is [var start] && start==plan.Front[0])
                return plan.Pieces.SelectMany(p=>p.Takes());
            return cells;
        }

        internal static Cuboidi PlanBox(Plan plan,int margin=6) => new(
            plan.Corner.X-margin,plan.Corner.Y-plan.High-margin,plan.Corner.Z-margin,
            plan.Corner.X+plan.Wide+margin,plan.Corner.Y+plan.High+margin+1,plan.Corner.Z+plan.Deep+margin);

        internal LandClaim[] IntersectingClaims(Cuboidi box) =>
            api.World.Claims.All?.Where(c=>c.Areas?.Any(a=>a.Intersects(box))==true).ToArray() ?? Array.Empty<LandClaim>();

        internal bool MustCheckAccess(IPlayer owner,BlockPos sample,LandClaim[] claims) =>
            claims.Length>0 || owner==null || api.World.Claims.TestAccess(owner,sample,EnumBlockAccessFlags.BuildOrBreak)!=EnumWorldAccessResponse.Granted;

        // Synchronous placement checks (no rehearsal). Returns null when the site is clear for background planning (#243).
        string FastHindrance(Register v,IPlayer owner,Plan plan,Building old=null)
        {
            var map=api.World.BlockAccessor;
            int dimension=v.Centre.Dimension;
            BlockPos At(Cell c) => new(c.X,c.Y,c.Z,dimension);
            var own=old==null ? null : Drawn(old);
            bool ring=Ringwork.OfWall(plan.Name), wet=plan.Name==PondPlan.Name; // #524. What stands already of a piece of the wall is not in its own way.
            var (space,inside)=(own?.Space.ToHashSet() ?? new(),own?.Floor.Concat(own.Front).ToHashSet() ?? new());
            var cells=plan.Space.Where(c=>!space.Contains(c)).ToArray();
            if (cells.Select(At).FirstOrDefault(p=>!SettlementLogic.InBounds(v.Estate,dimension,p.X,p.Y,p.Z,Ringwork.Outward(plan.Name))) is { } far) return $"{Location(far)} is outside the village.";
            if (cells.Select(At).FirstOrDefault(p=>map.GetChunkAtBlockPos(p)==null) is { } unseen) return $"{Location(unseen)} is too far away to see.";
            // #911. Somebody may have begun to build on the line of the wall or in the bay since they thought of it.
            if ((ring || wet) && taken.Count>0 && plan.Pieces.FirstOrDefault(p=>taken.Contains((p.At.X,p.At.Z))) is { } onIt) return $"Somebody builds at {Location(At(onIt.At))} or has claimed that land.";
            foreach (var other in (v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Quit && b.Id!=old?.Id && (b.Drawing!=null || Plans.ContainsKey(b.Plan))))
            {
                var there=Standing(other);
                if (ring && Ringwork.OfWall(other.Plan) || !there.Space.Intersect(cells).Any()) continue; // Two pieces of the wall belong beside each other.
                if (!other.Done) return $"The {there.Name} at {Location(Front(other,there))} will stand here. If you do not want it any more, tell the builder.";
                // One that somebody pulled down does not count.
                if (Resident.Missing(api.World,other,there).Length<there.Pieces.Length/2) return $"That is too close to the {there.Name} at {Location(Front(other,there))}.";
            }
            var work=ring ? WallWork(plan,cells) : cells;
            if (Mines.All.FirstOrDefault(p=>ring ? work.Any(p.Way.Below) : p.Way.Ground.Intersect(cells.Select(c=>(c.X,c.Z))).Any()) is { } pit) return $"There is a mine at {Location(Block(pit.Mouth))}.";
            if (!ring && GoatPens(v) is { Length: >0 } pens && PenClearance.TooClose(plan,pens,own?.Pieces.Where(p=>!p.Floor && !p.Ground && !p.Clears).SelectMany(p=>p.Takes()).ToArray()))
                return "That is too close to a pen for goats or deer.";
            var claims=IntersectingClaims(PlanBox(plan));
            bool shared=MustCheckAccess(owner,At(plan.Front[1]),claims);
            // #287. Where they level the ground first, it only has to be earth, and there has to be something below what they fill in.
            var (dug,filled)=(plan.Pieces.Where(p=>p.Digs).Select(p=>p.At).ToHashSet(),plan.Pieces.Where(p=>p.Role=="earth").Select(p=>p.At).ToHashSet());
            foreach (var c in dug.Concat(filled))
            {
                var p=At(c);
                if (map.GetChunkAtBlockPos(p)==null) return $"{Location(p)} is too far away to see.";
                if (dug.Contains(c) ? !Resident.Earth(map.GetBlock(p)) && !(ring && !Resident.Built(map,p)) : Resident.Built(map,p) && !(ring && Resident.Earth(map.GetBlock(p)))) return $"The ground at {Location(p)} has changed.";
                if (filled.Contains(c) && !filled.Contains(c with {Y=c.Y-1}) && !map.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]) return $"The ground at {Location(p)} is not firm.";
                if (map.GetBlock(p,BlockLayersAccess.Fluid).Id!=0) return $"There is water at {Location(p)}.";
                if (shared && (owner==null || api.World.Claims.TestAccess(owner,p,EnumBlockAccessFlags.BuildOrBreak)!=EnumWorldAccessResponse.Granted)) return $"{Location(p)} is not yours to build on.";
            }
            foreach (var c in plan.Anywhere ? Array.Empty<Cell>() : plan.Floor.Concat(plan.Front).Where(c=>!inside.Contains(c)))
                if (!filled.Contains(c with {Y=c.Y-1}) && !map.GetBlock(At(c with {Y=c.Y-1})).SideSolid[BlockFacing.UP.Index]) return $"The ground at {Location(At(c with {Y=c.Y-1}))} is not level or not firm.";
            var has=ring || wet ? plan.Pieces.Where(p=>!p.Ground && !p.Digs && Resident.Stands(map.GetBlock(At(p.At)),p.Role)).Select(p=>p.At).Concat(filled).ToHashSet() : new();
            var roomAir=plan.Floor.SelectMany(c=>new[] {c,c with {Y=c.Y+1},c with {Y=c.Y+2}}).Concat(plan.Front.SelectMany(c=>new[] {c,c with {Y=c.Y+1}})).ToHashSet();
            var wetParts=plan.Pieces.Where(p=>!p.Floor && !p.Ground && !p.Clears && !roomAir.Contains(p.At) &&
                p.Role is "fence" or "parapet" or "hurdle" or "post" or "palisade" or "wall" or "stone" or "cobble" or "deck" or "floor" or "boards").SelectMany(p=>p.Takes()).ToHashSet();
            foreach (var p in cells.Where(c=>!dug.Contains(c) && !has.Contains(c)).Select(At))
            {
                var block=map.GetBlock(p);
                if (Resident.Built(map,p) && !(wet && block.IsLiquid()) || !wetParts.Contains(new(p.X,p.Y,p.Z)) && map.GetBlock(p,BlockLayersAccess.Fluid) is { Id: >0 } fluid && !(wet && fluid.LiquidCode=="saltwater")) return $"{new ItemStack(block).GetName()} at {Location(p)} is in the way.";
                if (shared && (owner==null || api.World.Claims.TestAccess(owner,p,EnumBlockAccessFlags.BuildOrBreak)!=EnumWorldAccessResponse.Granted)) return $"{Location(p)} is not yours to build on.";
            }
            // What somebody put in front of the new doorway.
            if (own!=null)
                foreach (var d in plan.Pieces.Where(p=>p.Opens && !own.Pieces.Contains(p)))
                    foreach (var p in Ways.Sides(d.At).Where(inside.Contains).SelectMany(c=>new[] {At(c),At(c with {Y=c.Y+1})}))
                        if (Resident.Built(map,p)) return $"{new ItemStack(map.GetBlock(p)).GetName()} at {Location(p)} is in front of the new doorway.";
            return null;
        }

        // Why this building cannot stand there, or null. Without an order they think through how to build it, which takes a while.
        // Old: the house that gets one more room.
        string Hindrance(Register v,IPlayer owner,Plan plan,ref int[] order,Building old=null)
        {
            if (FastHindrance(v,owner,plan,old) is { } fast) return fast;
            // They have to get around the house too.
            if (order!=null) return null;
            var map=api.World.BlockAccessor;
            int dimension=v.Centre.Dimension;
            BlockPos At(Cell c) => new(c.X,c.Y,c.Z,dimension);
            var mind=new Rehearsal(Resident.FillOf(map,dimension),(fill,more,from)=>Resident.SiteWays(plan,fill,more,from),Resident.Clear(api.World,map,v.Centre,owner,v.Estate.Reach));
            if (mind.Build(plan,plan.Front[1],out _) is { } stuck) return $"The ground around the {plan.Name} is too steep or not free. Nobody could build the part at {Location(At(stuck.At))}.";
            order=mind.Order;
            return null;
        }

        // Shows where a building would stand, for two minutes. Without a plan it takes the outline away.
        void Outline(IPlayer who,Plan plan,bool good=true)
        {
            string uid=who.PlayerUID;
            if (plan==null)
            {
                if (outlineEnds.Remove(uid)) api.World.HighlightBlocks(who,OutlineSlot,new List<BlockPos>());
                chosenHouses.Remove(uid);
                return;
            }
            int Shade(Piece p) => !good ? ColorUtil.ToRgba(90,60,60,220) : p.Role switch
            {
                "roof" or "ridge" or "valley" or "hip" => ColorUtil.ToRgba(50,80,140,220), "door" => ColorUtil.ToRgba(130,80,200,255),
                "window" => ColorUtil.ToRgba(90,255,220,160), "wall" => ColorUtil.ToRgba(70,200,200,200), _ => ColorUtil.ToRgba(110,120,220,120)
            };
            var cells=plan.Pieces.Where(p=>!p.Floor).SelectMany(p=>p.Takes().Select(c=>(At:new BlockPos(c.X,c.Y,c.Z,who.Entity.Pos.Dimension),Color:Shade(p)))).ToArray();
            api.World.HighlightBlocks(who,OutlineSlot,cells.Select(c=>c.At).ToList(),cells.Select(c=>c.Color).ToList());
            long ends=outlineEnds[uid]=Environment.TickCount64+OutlineTime;
            api.Event.RegisterCallback(_=>{ if (outlineEnds.TryGetValue(uid,out long cur) && cur==ends) Outline(who,null); },OutlineTime);
        }

        // False when it stands already. Otherwise what the builder lacks is a problem.
        bool StillToBuild(Resident who,Building house,Workshop home,IPlayer owner)
        {
            var plan=Standing(house);
            // Somebody else may have put in the last part.
            if (Resident.Missing(api.World,house,plan).Length==0 && Resident.Steps(api.World,house,plan).Length==0)
            {
                if (house.Quit) Forget(house); else Finished(who,house,plan);
                return false;
            }
            if (house.Razes && Spared(house,plan,owner)) return false;
            if (who.Covered(house,plan)) return false; // The others have the rest with them. (#349)
            // #941. A builder alone works from the basket that they have woven, and nobody else brings anything into it. When all that is still missing is of wood, and a saw is there and somebody
            // who fells trees, or logs, the cottage becomes a house like every other one, and all of them make the rest.
            if (SuppliesCottage(house) && Read() is { } ours && Trunk is { } woven && ChestAt(woven,owner) is { } reeds && who.Needing(house,plan,reeds).Lacks.Keys is var lacks && CampTools.OnlyWood(lacks) && !CreativeConstruction &&
                (Gatherers(ours,owner) || Trunks(ours,owner)>0 && ToolChest(ours,"saw",owner)!=null && (!lacks.Contains("firewood") || ToolChest(ours,"axe",owner)!=null)))
            {
                api.Logger.Notification("Village: all of {0} finish the {1} now, because there is wood and a saw.",ours.Name,plan.Name);
                Keep(house=house with {Land=true});
            }
            // #328. Nobody in a camp brings more of what they began with, unless it grows there. Then they go on with what they have,
            // and the others make what is missing of what the land gives. (#348)
            if (Alone && !house.Land && !house.Razes && !Glasshouse.Is(house.Plan) && !who.Shared(house.Id) && Unpacked(Read()) && Trunk is { } trunk && ChestAt(trunk,owner)!=null &&
                who.LoadFor(house,plan,Resident.Storehouse(api.World,Block(trunk),owner)) is { Goods.Count: 0, Lacks.Count: >0 } load)
                Keep(house=house with {Used=house.Used.Where(u=>!load.Short(u.Key,house.Used)).ToDictionary(u=>u.Key,u=>u.Value),Land=true});
            // A look into their own chest is enough most of the time. In a camp that is the chest for the house. (#328)
            if ((home?.Places.GetValueOrDefault("supply") ?? Trunk) is { } own && (Trunk ?? own)==own && new BlockPos(own.X,own.Y,own.Z,own.Dimension) is var chest &&
                Resident.Storehouse(api.World,chest,owner)!=null && who.Short(house,plan,chest,owner) is { } problem) throw new InvalidOperationException(problem);
            return true;
        }
    }
}
