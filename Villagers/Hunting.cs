using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #203. When a camp has little to eat, somebody goes hunting with a spear, and brings home the meat and the hide.
    internal sealed partial class Membership
    {
        const int Afield=40; // So far beyond the edge of the village they go for it.

        // The animal that is worth the way most, or one that they have killed already and did not cut up.
        internal Entity Prey(Resident who,IPlayer owner)
        {
            if (Read() is not { } v) return null;
            var all=api.World.LoadedEntities.Values.Where(e=>e is EntityAgent && e.Code.Domain=="game" && Meat.Game(e.Code.Path) && e.Pos.Dimension==v.Centre.Dimension && Within(e.Pos.AsBlockPos,Afield)).ToArray();
            if (all.Where(e=>!e.Alive && e.Attributes.GetString(Prize)==v.Id && Resident.Whole(e)).Take(2).FirstOrDefault(e=>who.CanWalkTo(e,owner)) is { } lies) return lies;
            double Off(Entity e) => Math.Sqrt(e.Pos.SquareDistanceTo(who.Pos.XYZ));
            // What somebody bred, caught, tamed or gave a name is not game, and neither is what stands in a pen or on the land of a player.
            var wild=all.Where(e=>e.Alive && e.WatchedAttributes.GetInt("generation")==0 && !Released(e) && string.IsNullOrEmpty(e.GetBehavior<EntityBehaviorNameTag>()?.DisplayName)).ToArray();
            return wild.Where(e=>Resident.Harmless(e) && Resident.Yields(e)>0 && !Shunned(e.Pos.X,e.Pos.Z) && who.MayHandle(e.Pos.AsBlockPos,owner)).OrderByDescending(e=>Resident.Yields(e)/(30+Off(e))).Take(4)
                .FirstOrDefault(e=>!Penned(e) && !Meat.Spared(e.Code.Path,wild.Where(o=>Herd.Kind(o.Code.Path)==Herd.Kind(e.Code.Path) && (o==e || !Penned(o))).Take(3).Select(o=>o.Code.Path)) && who.CanWalkTo(e,owner));
        }
        internal const string Prize="villageGame";
        // Also while somebody goes through the gate.
        internal bool Penned(Entity e) => About(e).Any(p=>Danger.Room(api.World,p,1,Broad,true)!=null);

        // Lacks: how much food there is too little. True when they went for something, or made the spear for it.
        bool GoHunting(Register v,Resident who,string duty,IPlayer owner,Resident[] people,double lacks)
        {
            const string game="game";
            bool spare=duty is not ("builder" or "arborist");
            // #837. In the smallest camps nobody else is there. They go when there is nothing left to pick either.
            if (!Netting.Goes(duty,Hands(people)) || !spare && Fruits(v).High.Count>0 || duty!="butcher" && people.Any(r=>Butchers(r) && r.Willing && !r.InBed) || lacks<Meat.Each || who.Careful || !who.Fit || !who.Willing || Hour%Day is < Meat.From or > Meat.Until || Beyond(who,game) ||
                people.Any(r=>r.OpenOrder is { } o && (o.Stalks && !o.Slaughters || o.Makes is "spearhead-flint" or "spear-generic-flint"))) return false; // One at a time.
            var chests=Kitchen(v).Append(Trunk).Where(p=>p!=null).Distinct().Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null).ToArray();
            var arms=chests.FirstOrDefault(c=>c.Chest.Any(Resident.Spear));
            bool Has(IInventory chest,string code) => chest.Any(s=>Resident.Plain(s)==code);
            if (!CreativeConstruction && arms.Chest==null && !chests.Any(c=>Has(c.Chest,"stick") && (Has(c.Chest,"flint") || Has(c.Chest,"spearhead-flint"))) || Pantry(v,owner) is not { } home) return false;
            if (Prey(who,owner) is not { } beast) { Beyond(who,game,InVain); return false; } // The search costs a lot. They look again after a while.
            if (arms.Chest!=null) return who.Stalk(duty,owner,arms.At,home,arms.Chest.Where(Resident.Spear).OrderByDescending(Resident.Bite).First(),beast);
            return Prepare(who,duty,owner,chests,"spear-generic-flint",v);
        }

        // Somebody makes a thing for which there is everything in one chest, or first a part of it, or brings together what lies in several.
        // Count is how many more of it there have to be, so what is finished already does not count. (#425)
        bool Prepare(Resident who,string duty,IPlayer owner,(Site At,IInventory Chest)[] chests,string code,Register v,int count=1,Site to=null)
        {
            if (CreativeConstruction && count>0 && chests.Length>0 && Handwork.Of(code) is { } recipe)
            {
                var bench=chests[0].At;
                return who.Make(duty,owner,bench,bench,new(recipe,(count+recipe.Count-1)/recipe.Count),to);
            }
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
            var all=chests.Select(c=>(c.At,c.Chest,Name:c.At==Trunk ? Shelf.House : Shelf.Common)).Concat(Timbers(v,owner).Select(t=>(t.At,Chest:t.Chest,Name:t.Of.Name))).DistinctBy(c=>c.At)
                .Select(c=>(c.At,c.Name,Lies:Resident.Contents(c.Chest.Where(s=>!Recipes.Rest(s.Itemstack))).Where(s=>s.Code!=null && s.Holds==null).GroupBy(s=>s.Code).Select(g=>(Code:Codes.Short(g.Key),Count:g.Sum(s=>s.Count)-people.Sum(r=>r.Promised(c.At,g.Key))))
                    .Where(g=>g.Count>0 && g.Code!=code).ToDictionary(g=>g.Code,g=>g.Count))).ToArray();
            // What this chest lacks for so many of them, what somebody can do at it now, and what they have to bring from the other chests.
            (Dictionary<string,int> Raw,Handwork.Step Step,Dictionary<string,int> Fetch) Planned(Site at,int many,bool coming)
            {
                var have=new Dictionary<string,int>(all.First(c=>c.At==at).Lies); var near=new Dictionary<string,int>(); var fetch=new Dictionary<string,int>();
                if (coming) foreach (var (part,n) in OnTheWay(people,at)) have[part]=have.GetValueOrDefault(part)+n;
                foreach (var c in all.Where(c=>c.At!=at)) foreach (var (part,n) in c.Lies) near[part]=near.GetValueOrDefault(part)+n;
                string wood=have.Keys.Concat(near.Keys).Select(k=>Handwork.Star(k,Handwork.Logs)).FirstOrDefault(w=>!string.IsNullOrEmpty(w)) ?? "oak";
                var (raw,now,little)=Handwork.Plan(new[] {KeyValuePair.Create(code,many)},have,w=>ToolChest(v,w,owner)!=null,wood,near:near,fetch:fetch);
                return (raw,now ?? little,fetch);
            }
            // When their own chest is full it stays where its parts were, because these leave room behind.
            var keeps=to!=null && chests.FirstOrDefault(c=>c.At==to).Chest is { } own && Space(own,code)>0 ? to : null;
            foreach (var (at,_) in chests)
            {
                // A part that somebody is making is not made once more.
                if (Planned(at,count,false).Step is not { } step || step.Work.Makes!=code && people.Any(r=>r.OpenOrder?.Makes==step.Work.Makes)) continue;
                if ((step.Work.Tool==null ? at : ToolChest(v,step.Work,owner)) is { } bench && who.Make(duty,owner,at,bench,step,step.Work.Makes==code ? keeps ?? at : at)) return true;
            }
            // #493. The parts of it lie in different chests, such as the head of a hoe and a stick. They bring together what is there, where the
            // least is missing. When there is not enough for all of them, then at least for one.
            int free=who.FreePockets(duty);
            if (free==0) return false;
            foreach (int many in new[] {count,1}.Distinct())
                foreach (var (at,chest,plan) in chests.Select(c=>(c.At,c.Chest,Plan:Planned(c.At,many,true)))
                    .Where(c=>c.Plan.Raw.Count==0).OrderBy(c=>c.Plan.Fetch.Values.Sum()).ThenByDescending(c=>c.At==to))
                {
                    if (plan.Fetch.Count==0) return false; // Somebody is on the way with the last of it.
                    // A chest without a free slot still takes more of what lies in it.
                    var (part,lack)=plan.Fetch.FirstOrDefault(f=>Space(chest,f.Key)>0);
                    if (part==null) continue;
                    var from=all.Where(c=>c.At!=at).OrderByDescending(c=>Math.Min(lack,c.Lies.GetValueOrDefault(part))).First();
                    int load=Math.Min(Math.Min(lack,from.Lies[part]),Math.Min(free*who.StackOf(part),Space(chest,part)));
                    who.StartErrand(duty,owner,new(from.At,at,from.Name,new[] {new Parcel(Codes.Full(part),load,Find.Name(part,who.NameOf(part)))}));
                    return true;
                }
            return false;
            int Space(IInventory chest,string part) => chest.Sum(s=>s.Empty ? who.StackOf(part) : s.Itemstack.Collectible.Code.ToString()==Codes.Full(part) ? Math.Max(0,s.Itemstack.Collectible.MaxStackSize-s.StackSize) : 0);
        }
        // What the others are bringing to this chest. What somebody takes along to make something of it is not for the chest.
        static Dictionary<string,int> OnTheWay(Resident[] people,Site chest) => people.Where(r=>r.OpenOrder is { Carries: { },Makes: null } note && note.Places["store"]==chest).SelectMany(r=>r.OpenOrder.Carries)
            .GroupBy(c=>Codes.Short(c.Code)).ToDictionary(g=>g.Key,g=>g.Sum(c=>c.Count));
    }

    public partial class Resident
    {
        const float Stab=1.2f, CutUp=6; // Seconds between two blows, and to cut up what they killed.
        const int Tracks=240000; // ms after which they give it up.
        const int Outing=40; // Beyond the edge of the village, and twice as far after one that is hurt.

        internal static bool Spear(ItemSlot s) => !s.Empty && s.Itemstack.Collectible.Code is { Domain: "game" } code && code.Path.StartsWith("spear-",StringComparison.Ordinal) && s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack)>4;
        // How deep a spear goes that somebody drives home with all their weight. The game counts that for one that is thrown.
        internal static float Bite(ItemSlot s) => s.Empty ? 1 : Math.Max(s.Itemstack.Collectible.GetAttackPower(s.Itemstack),s.Itemstack.Collectible.Attributes?["damage"].AsFloat() ?? 0);
        // It runs from whoever hurts it, and does not fight.
        internal static bool Harmless(Entity e) => e.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager is not { } tasks || !tasks.AllTasks.Any(t=>t is AiTaskMeleeAttack or AiTaskMeleeAttackTargetingEntity);

        static readonly FieldInfo drops=typeof(EntityBehaviorHarvestable).GetField("jsonDrops",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);
        static BlockDropItemStack[] Drops(Entity e) => e.GetBehavior<EntityBehaviorHarvestable>() is { } meat ? drops?.GetValue(meat) as BlockDropItemStack[] ?? Array.Empty<BlockDropItemStack>() : Array.Empty<BlockDropItemStack>();
        // How many pieces of meat it gives, about.
        internal static float Yields(Entity e) => Drops(e).Where(d=>d.Code!=null && Meat.Raw(d.Code.Path)).Sum(d=>d.Quantity.avg);

        // Nobody has cut it up yet.
        internal static bool Whole(Entity e) => e.GetBehavior<EntityBehaviorHarvestable>() is { IsHarvested: false };
        internal bool MayHandle(BlockPos at,IPlayer owner) => MayHandle(World,at,owner);

        internal bool Stalk(string duty,IPlayer owner,Site arms,Site store,ItemSlot spear,Entity beast)
        {
            string code=SmithCode(spear);
            StartAside(Society.Actions.HuntJob(duty,NewTicket()),owner,new() {["tools"]=Block(arms),["patch"]=beast.Pos.AsBlockPos,["store"]=Block(store)},new[] {new Parcel(beast.Code.ToString(),1,Beast(beast)),new Parcel(code,1,"spear")},VillageSample.Shelf.Game);
            if (aside?.Stalks!=true) return false;
            aside.Beast=beast;
            aside.Slain=!beast.Alive;
            World.Logger.Notification("Village: {0} goes hunting, for a {1} at {2}.",GetName(),Beast(beast),Membership.DisplayLocation(World,beast.Pos.AsBlockPos));
            return true;
        }

        // The spear out of the chest.
        void TakeArms(Execution a,SideJob b,IPlayer owner,string duty)
        {
            var chest=Storehouse(World,a.Site,owner) ?? throw new InvalidOperationException($"I cannot open the chest at {Membership.DisplayLocation(World,a.Site)}");
            var pockets=Pockets(b.Pack,duty).ToArray();
            VerifyCook(pockets.All(s=>s.Empty),"Empty the pack first");
            var spear=chest.Where(b.Fishes ? Net : b.Slaughters ? Knife : Spear).OrderByDescending(s=>SmithCode(s)==b.Goods[^1].Code).ThenByDescending(Bite).FirstOrDefault() ?? throw new InvalidOperationException($"There is no {(b.Fishes ? "dip net" : b.Slaughters ? "knife" : "spear")} left in the chest");
            Write("unsettled",a.Intent.Token);
            spear.TryPutInto(World,pockets[0],1);
            Settle(b,chest,a.Site);
        }

        // Whether they are close enough: with the spear, or to cut it up.
        bool AtPrey(SideJob b) => b.Beast is { } e && (b.Slain ? Gap(e)<=1.2 && Math.Abs(e.Pos.Y-Pos.Y)<1.6 : Reaches(e,Reach));

        // One blow after the other. Then they cut it up. True when the meat is in their pack.
        bool Bring(Execution a,SideJob b)
        {
            var beast=b.Beast; var spear=b.Pack.FirstOrDefault(b.Slaughters ? Knife : Spear);
            Pos.Yaw=(float)Math.Atan2(beast.Pos.X-Pos.X,beast.Pos.Z-Pos.Z);
            if (b.Slain)
            {
                Write("ambient","balanced-knife-cutgrass");
                if (a.Time-b.Last<CutUp) return false;
                Write("ambient","");
                Loot(b);
                return true;
            }
            if (spear==null) { b.Lost=true; return false; }
            if (b.Hops==0 && a.Time-b.Last>=Stab && (b.Slaughters ? OurVillage?.CanSpare(beast)!=true : OurVillage?.Penned(beast)!=false)) { b.Lost=true; return false; } // Meanwhile it went into a pen, or somebody led it there.
            Write("ambient",b.Slaughters ? "balanced-melee-attack" : "balanced-spear-attack");
            if (a.Time-b.Last<Stab) return false;
            b.Last=a.Time;
            // The first one comes as a surprise, and goes deep.
            float force=(float)(Bite(spear)*Sheet.Trade("fighting"))*(b.Hops++==0 ? 2 : 1);
            if (b.Slaughters) force=Math.Max(force,(beast.GetBehavior<EntityBehaviorHealth>()?.Health ?? 0)*2+1); // One cut, and it is over.
            b.Name??=Beast(beast);
            beast.ReceiveDamage(new DamageSource {Source=EnumDamageSource.Entity,SourceEntity=this,Type=EnumDamageType.PiercingAttack,DamageTier=spear.Itemstack.Collectible.ToolTier,KnockbackStrength=.2f},force);
            spear.Itemstack.Collectible.DamageItem(World,this,spear,1);
            spear.MarkDirty();
            Carrier().storeInv();
            if (beast.Alive) return false;
            b.Slain=true;
            beast.Attributes.SetString(Membership.Prize,Read("village")); // Whatever happens now, somebody comes for it.
            Stat("kills",Stat("kills")+1);
            World.Logger.Notification("Village: {0} killed a {1} ({2}) after {3} blows.",GetName(),b.Name,beast.Code,b.Hops);
            return false;
        }

        // What a player with a knife would get. The meat first, and then as much of the rest as they can carry.
        void Loot(SideJob b)
        {
            var beast=b.Beast; var body=beast.GetBehavior<EntityBehaviorHarvestable>();
            if (body==null || body.IsHarvested) { b.Lost=true; return; }
            var got=new List<ItemStack>();
            foreach (var drop in Drops(beast))
            {
                if (drop.Tool is { } tool && tool!=EnumTool.Knife) continue;
                if (!drop.Resolve(World,"hunting ",beast.Code)) continue;
                bool food=drop.ResolvedItemstack.Collectible.NutritionProps!=null || Meat.Raw(drop.ResolvedItemstack.Collectible.Code.Path);
                if (drop.GetNextItemStack(food ? body.AnimalWeight : 1) is { StackSize: >0 } stack) { got.Add(stack); if (drop.LastDrop) break; }
            }
            // What is left of it lies there, as after a player.
            body.DropsGenerated=true;
            beast.WatchedAttributes.SetBool("harvested",true);
            beast.WatchedAttributes.MarkPathDirty("harvested");
            foreach (var stack in got.OrderByDescending(s=>Meat.Raw(s.Collectible.Code.Path)).ThenByDescending(s=>s.Collectible.Code.Path.StartsWith("hide-",StringComparison.Ordinal)))
            {
                var slot=new DummySlot(stack);
                foreach (var to in Pockets(b.Pack,b.Job.Duty).Where(s=>s.Empty || s.CanTakeFrom(slot)).OrderBy(s=>s.Empty).ToArray()) if (!slot.Empty) slot.TryPutInto(World,to,slot.StackSize);
                if (!slot.Empty) World.SpawnItemEntity(slot.Itemstack,beast.Pos.XYZ);
            }
            foreach (var s in b.Pack) s.MarkDirty();
            Carrier().storeInv();
            b.Lost=!b.Pack.Any(s=>!s.Empty && !Spear(s) && !Knife(s));
        }
    }
}
