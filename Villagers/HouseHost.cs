using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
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
        Building chosenHouse;
        long outlineEnds;
        Dictionary<string,Plan> plans;

        Dictionary<string,Plan> Plans => plans ??= api.Assets.GetMany("config/villagerplans/","villagersample")
            .ToDictionary(a=>a.Name.Replace(".json",""),a=>Plan.Read(a.ToText()));

        Plan Standing(Building house) => Plans.TryGetValue(house.Plan,out var plan) ? plan.Turned(house.Turn).Moved(house.Corner) :
            throw new InvalidOperationException($"The plan {house.Plan} is not here any more.");

        internal bool Planned(string id) => Read()?.Buildings?.Any(b=>b.Id==id)==true;
        internal (Building,Plan) House(string id)
        {
            var house=Read()?.Buildings?.FirstOrDefault(b=>b.Id==id) ?? throw new InvalidOperationException("The building is not planned any more");
            return (house,Standing(house));
        }

        // What this villager builds next: the place that the player just chose, or else what is not finished yet.
        internal (Building,Plan) HouseFor(Resident who)
        {
            string id=who.Read("identity");
            var house=chosenHouse ?? Read()?.Buildings?.Where(b=>!b.Done && (b.Person==id || Loaded(b.Person)?.OpenOrder==null))
                .OrderBy(b=>b.Person!=id).ThenBy(b=>who.Pos.SquareDistanceTo(b.At.X,b.At.Y,b.At.Z)).FirstOrDefault() ??
                throw new InvalidOperationException("Look at the ground where the door should be, and enter /villagepact house first.");
            var plan=Standing(house);
            // Something may have changed there since the player chose the place.
            if (house==chosenHouse && Hindrance(Read(),api.World.PlayerByUid(Read().Owner),plan) is { } problem) throw new InvalidOperationException(problem);
            return (house,plan);
        }

        internal void Keep(Building house)
        {
            var v=Read();
            Store(v,v.Build(house));
            if (chosenHouse?.Id!=house.Id) return;
            if (api.World.PlayerByUid(v.Owner) is { } owner) Outline(owner,null);
        }

        // The builder reports from two steps in front of the door. That place stays free.
        internal BlockPos Front(Building house,Plan plan)
        {
            var at=plan.Front[1];
            return new(at.X,at.Y,at.Z,house.At.Dimension);
        }

        internal void Finished(Resident who,Building house,Plan plan)
        {
            Keep(house with {Done=true});
            if (api.World.PlayerByUid(Read().Owner) is { } owner)
                Say(owner,$"{who.GetName()} finished the {plan.Name} at {Location(Front(house,plan))}."+
                    (plan.Pieces.FirstOrDefault(p=>p.Role=="bed") is { } bed ? $" There is a free bed at {Location(new(bed.At.X,bed.At.Y,bed.At.Z,house.At.Dimension))}." : ""));
        }

        // house, house <plan>, house cancel
        string HouseCommand(IPlayer who,Register v,string[] words)
        {
            if (words.Length==2 && words[1]=="cancel")
            {
                double Away(Building b) => who.Entity.Pos.SquareDistanceTo(b.At.X+3.5,b.At.Y,b.At.Z+3.5);
                var given=(v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Done).OrderBy(Away).FirstOrDefault();
                Require(given!=null && Away(given)<=24*24,"There is no unfinished building near you.");
                Store(v,v with {Buildings=Building.Usable(v.Buildings.Where(b=>b.Id!=given.Id).ToArray(),v.Centre)});
                Outline(who,null);
                return "Nobody builds here any more. What stands already is yours.";
            }
            string name=words.Length==2 ? words[1] : "small-house";
            Require(Plans.TryGetValue(name,out var drawn),"There are plans for: "+string.Join(", ",Plans.Keys.OrderBy(k=>k))+".");
            var look=who.CurrentBlockSelection;
            Require(look!=null && InBounds(who,v,look.Position),"Look at the ground where the door should be, within five blocks.");
            var at=api.World.BlockAccessor.GetBlock(look.Position).Replaceable>=6000 ? look.Position : look.Position.UpCopy();
            // The door faces the player.
            var (dx,dz)=(who.Entity.Pos.X-at.X-.5,who.Entity.Pos.Z-at.Z-.5);
            string side=Math.Abs(dx)>Math.Abs(dz) ? dx>0 ? "east" : "west" : dz>0 ? "south" : "north";
            int turn=Enumerable.Range(0,4).First(n=>drawn.Turned(n).Pieces.First(p=>p.Role=="door").Side==side);
            var door=drawn.Turned(turn).Pieces.First(p=>p.Role=="door").At;
            var house=new Building(Guid.NewGuid().ToString("N"),name,v.Id,new(at.X-door.X,at.Y-door.Y,at.Z-door.Z,at.dimension),turn,new());
            var plan=Standing(house);
            Outline(who,null);
            string problem=Hindrance(v,who,plan);
            Outline(who,plan,problem==null);
            Require(problem==null,problem);
            chosenHouse=house;
            var needs=plan.Needs.Select(n=>$"{n.Value} {Material.Name(n.Key,n.Value)}").ToArray();
            return $"The {plan.Name} can stand here. It needs {string.Join(", ",needs[..^1])} and {needs[^1]}. Order it with /villagepact build <entity-id>.";
        }

        // Why this building cannot stand there, or null.
        string Hindrance(Register v,IPlayer owner,Plan plan)
        {
            var map=api.World.BlockAccessor;
            int dimension=v.Centre.Dimension;
            BlockPos At(Cell c) => new(c.X,c.Y,c.Z,dimension);
            var cells=plan.Space.ToArray();
            if (cells.Select(At).FirstOrDefault(p=>!SettlementLogic.InBounds(v.Centre,dimension,p.X,p.Y,p.Z)) is { } far) return $"{Location(far)} is outside the village.";
            if (cells.Select(At).FirstOrDefault(p=>map.GetChunkAtBlockPos(p)==null) is { } unseen) return $"{Location(unseen)} is too far away to see.";
            foreach (var other in (v.Buildings ?? Array.Empty<Building>()).Where(b=>Plans.ContainsKey(b.Plan)))
            {
                var there=Standing(other);
                if (!there.Space.Intersect(cells).Any()) continue;
                if (!other.Done) return $"The {there.Name} at {Location(Front(other,there))} will stand here. If you do not want it any more, enter /villagepact house cancel.";
                // One that somebody pulled down does not count.
                if (Resident.Missing(api.World,other,there).Length<there.Pieces.Length/2) return $"That is too close to the {there.Name} at {Location(Front(other,there))}.";
            }
            foreach (var c in plan.Floor.Concat(plan.Front))
                if (!map.GetBlock(At(c with {Y=c.Y-1})).SideSolid[BlockFacing.UP.Index]) return $"The ground at {Location(At(c with {Y=c.Y-1}))} is not level or not firm.";
            foreach (var p in cells.Select(At))
            {
                var block=map.GetBlock(p);
                if (block.Id!=0 && block.Replaceable<6000 || map.GetBlock(p,BlockLayersAccess.Fluid).Id!=0) return $"{new ItemStack(block).GetName()} at {Location(p)} is in the way.";
                if (api.World.Claims.TestAccess(owner,p,EnumBlockAccessFlags.BuildOrBreak)!=EnumWorldAccessResponse.Granted) return $"{Location(p)} is not yours to build on.";
            }
            // They have to get around the house too.
            var stuck=new Rehearsal(Resident.FillOf(map,dimension),(fill,more,from)=>Resident.SiteWays(plan,fill,more,from)).Build(plan,plan.Front[1],out _);
            return stuck==null ? null : $"The ground around the {plan.Name} is too steep or not free. Nobody could build the part at {Location(At(stuck.At))}.";
        }

        // Shows where a building would stand, for two minutes. Without a plan it takes the outline away.
        void Outline(IPlayer who,Plan plan,bool good=true)
        {
            if (plan==null)
            {
                if (outlineEnds!=0) api.World.HighlightBlocks(who,OutlineSlot,new List<BlockPos>());
                outlineEnds=0;
                chosenHouse=null;
                return;
            }
            int Shade(Piece p) => !good ? ColorUtil.ToRgba(90,60,60,220) : p.Role switch
            {
                "roof" or "ridge" => ColorUtil.ToRgba(50,80,140,220), "door" => ColorUtil.ToRgba(130,80,200,255),
                "window" => ColorUtil.ToRgba(90,255,220,160), "wall" => ColorUtil.ToRgba(70,200,200,200), _ => ColorUtil.ToRgba(110,120,220,120)
            };
            var cells=plan.Pieces.SelectMany(p=>p.Takes().Select(c=>(At:new BlockPos(c.X,c.Y,c.Z,who.Entity.Pos.Dimension),Color:Shade(p)))).ToArray();
            api.World.HighlightBlocks(who,OutlineSlot,cells.Select(c=>c.At).ToList(),cells.Select(c=>c.Color).ToList());
            long ends=outlineEnds=Environment.TickCount64+OutlineTime;
            api.Event.RegisterCallback(_=>{ if (outlineEnds==ends) Outline(who,null); },OutlineTime);
        }

        // A builder goes on by themself until the house stands. What is missing they say once.
        internal void GoOnBuilding(Resident who)
        {
            if (who.Read("trade")!="Builder") return;
            try
            {
                var v=Read();
                string id=who.Read("identity");
                if (v?.Buildings?.FirstOrDefault(b=>!b.Done && b.Person==id) is not { } house || !Current(who) || v.Active(id,Hour)?.Terms.Duty!="builder" ||
                    api.World.PlayerByUid(v.Owner) is not { } owner || owner.Entity?.Alive!=true || owner.Entity.Pos.Dimension!=who.Pos.Dimension || !who.MayGoOn()) return;
                var home=v.Home(id);
                try
                {
                    var plan=Standing(house);
                    // Somebody else may have put in the last part.
                    if (Resident.Missing(api.World,house,plan).Length==0)
                    {
                        Finished(who,house,plan);
                        return;
                    }
                    if (who.GaveUp() is { } reason) throw new InvalidOperationException(reason);
                    // A look into their own chest is enough most of the time.
                    if (home?.Duty=="builder" && home.Places.TryGetValue("supply",out var own) && new BlockPos(own.X,own.Y,own.Z,own.Dimension) is var chest &&
                        Resident.Storehouse(api.World,chest,owner)!=null && who.Short(house,plan,chest,owner) is { } problem) throw new InvalidOperationException(problem);
                    var waiting=chosenHouse; // For somebody else.
                    chosenHouse=null;
                    try { who.StartOrder("builder",owner,v.Centre,new Chosen(who.GetName(),home?.Duty=="builder" ? home : null),out _); }
                    finally { chosenHouse=waiting; }
                }
                catch (InvalidOperationException e) { if (who.Lacking(e.Message)) Say(owner,$"{who.GetName()}: {e.Message.TrimEnd('.')}."); }
            }
            catch (Exception ex) { api.Logger.Warning("Village building does not go on: {0}",ex.GetType().Name); }
        }
    }

    public partial class Resident
    {
        const int Again=15000, Later=300000;
        long nextLoad;
        string lacking;

        // Free for the next load, awake, and not asked about it all the time.
        internal bool MayGoOn()
        {
            if (MountedOn!=null || Read("result") is not ("deposit completed" or "order returned") || CannotStart("builder")!=null || World.ElapsedMilliseconds<nextLoad ||
                Rest.Night(World.Calendar.TotalHours,World.Calendar.HoursPerDay,out _)>=0) return false;
            nextLoad=World.ElapsedMilliseconds+Again;
            return true;
        }

        // Why they brought everything back. They try again after a while.
        internal string GaveUp()
        {
            if (Read("result")!="order returned" || gaveUp==Read("builderOrder")) return null;
            gaveUp=Read("builderOrder");
            nextLoad=World.ElapsedMilliseconds+Later;
            return Read("builderProblem") is {Length: >0} why ? why : "I had to stop building";
        }
        string gaveUp;

        // True when this is news.
        internal bool Lacking(string what)
        {
            Write("activity",what);
            if (lacking==what) return false;
            lacking=what;
            return true;
        }
    }
}
