using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #349. Whoever in a camp has nothing better to do helps the builder with the house.
    public partial class Resident
    {
        const string Others="Waiting for the others at the house";
        // Whether they wait at the house for the others. With nothing that is still of use there they fetch the next load.
        static bool Lingers(BuilderBatch b,Piece[] missing,System.Func<Piece,bool> has) => b.Since<(missing.Any(p=>!p.Clears && has(p)) ? 8 : 1);
        double noHelp; // Until when they do not ask again, in hours of the world.

        // Who else works on this house now. Somebody who is resting or running away still has their load with them.
        Resident[] Crew(string house) => ((Vintagestory.API.Server.IServerWorldAccessor)World).LoadedEntities.Values.OfType<Resident>().Where(r=>r!=this && r.Alive && r.OpenOrder is { Furnishes: false } note && note.House==house).ToArray();
        Dictionary<string,int> Packed() => Carrier()?.Inventory is { } pack ? pack.Where(s=>Plain(s)!=null).GroupBy(Plain).ToDictionary(g=>g.Key,g=>g.Sum(s=>s.StackSize)) : new();

        Construction Site(Building house,Plan plan,IPlayer owner,Resident[] crew) => new(FillOf(World.BlockAccessor,house.At.Dimension),(fill,more,from)=>SiteWays(plan,fill,more,from,(float)Pos.Y,
            (ground,c,level,dir)=>Gate(ground,c,level,dir,owner) is { } gate ? (At(gate.At),At(gate.Exit)) : null)) {Others=crew.Select(r=>At(r.Pos.AsBlockPos)).ToArray()};

        internal bool Shared(string house) => Crew(house).Length>0;
        internal int Stacks => Carrier()?.Inventory?.Count(s=>!s.Empty) ?? 0;

        // Whether the others have everything with them that is missing. Whoever brings it back does not count.
        internal bool Covered(Building house,Plan plan) => Crew(house.Id).Where(r=>r.recovery?.Ending!=true).ToArray() is {Length: >0} crew && Missing(World,house,plan) is {Length: >0} missing &&
            Together.Open(missing,crew.SelectMany(r=>r.Packed()),house.Used).Length==0;

        // True when they went to help.
        internal bool Help(string duty,IPlayer owner,Building house,Plan plan,BlockPos chest,BlockPos front)
        {
            if (World.Calendar.TotalHours<noHelp || CannotStart(duty)!=null || Carrier()?.Inventory is not { } pack || pack.Any(s=>!s.Empty) || Storehouse(World,chest,owner) is not { } supply) return false;
            var crew=Crew(house.Id);
            // Somebody has to know how a house is built, and there is not room for everybody.
            if (crew.Length>=Together.Most || !crew.Any(r=>r.builderBatch is {Helper: null,Trade: null,Tired: false} && r.OpenOrder.Stage!="deposit")) return false;
            if (Missing(World,house,plan).Any(p=>p.Ground) || LoadFor(house,plan,supply,true).Goods.Sum(g=>g.Value)<Least) return false;
            GetUp();
            var batch=new BuilderBatch {Helper=duty,Ticket=NewTicket(),Stage="gather",Slots=Array.Empty<int>(),Pack=pack,SupplyPos=chest,SitePos=front,House=house.Id,Supply=supply};
            AssignDuty(front,owner,duty);
            aside=null;
            builderBatch=batch;
            Begin(batch,duty,owner,$"Going to help with the {plan.Name}");
            return true;
        }
        const int Least=6; // For less than that nobody walks to the house.

        // Back at the chest with what is left.
        void Helped(BuilderBatch b,Membership service)
        {
            builderBatch=null;
            string at=Membership.DisplayLocation(World,b.SitePos);
            Write("job","done");
            if (b.Put==0) noHelp=World.Calendar.TotalHours+.5;
            bool planned=service.Planned(b.House);
            string name=planned ? service.House(b.House).Item2.Name : "house";
            Write("activity",$"Helped with the {name}");
            // The builder may have given up for a while, with what they had in the chest. Now there is less to do. (#349)
            if (b.Put>0) foreach (var r in ((Vintagestory.API.Server.IServerWorldAccessor)World).LoadedEntities.Values.OfType<Resident>().Where(r=>r!=this && r.Alive && r.Read("village")==Read("village"))) r.failed.Clear();
            if (b.Put>0) Write("memory",$"I helped to build the {name} at {at}.");
        }
    }

    internal sealed partial class Membership
    {
        // The house of a camp that several people can build at the same time. A room for a house that stands is work for one.
        internal bool Many(Building house) => Alone && house.Order!=null && house.Was==null && !house.Room && Members(Read()).Count(g=>g.Terms.Duty is not ("builder" or "guard" or "home"))>0;

        bool Help(Register v,Resident who,string duty,IPlayer owner)
        {
            if (duty is "builder" or "guard" || Trunk is not { } trunk || ChestAt(trunk,owner)==null || v.Buildings?.FirstOrDefault(b=>!b.Done && !b.Room && !b.Quit) is not { } house || !Many(house)) return false;
            var plan=Standing(house);
            return who.Help(duty,owner,house,plan,Block(trunk),Front(house,plan));
        }
    }
}
