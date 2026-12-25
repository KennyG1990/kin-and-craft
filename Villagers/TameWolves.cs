using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #368. The tame wolves of a village. They look like those of the game, and hunt nobody: they go for what the guards go for.
    internal sealed partial class Membership
    {
        internal const string Belongs="village:belongs", With="village:with", PetName="village:name", Friend="guardedPlayerUid"; // The second is what the game calls it.
        const int Leads=3000, Porch=20, Raised=8;
        Entity[] pack=Array.Empty<Entity>(); long led=long.MinValue/2; double healed;

        internal static bool Tame(Entity e) => e.Code.Domain=="villagersample" && e.Code.Path.StartsWith("tamewolf-",StringComparison.Ordinal);
        static bool Grown(Entity wolf) => wolf.Code.Path.Contains("-adult-",StringComparison.Ordinal);
        // Once it has left the fight it stays out of it until it is nearly well.
        internal static bool Strong(Entity wolf)
        {
            if (wolf.GetBehavior<EntityBehaviorHealth>() is not { } own) return false;
            bool hurt=Pack.Hurt(own.Health/own.MaxHealth,wolf.Attributes.GetBool("village:hurt"));
            wolf.Attributes.SetBool("village:hurt",hurt);
            return !hurt;
        }
        int Wolves(Entity foe) => pack.Count(w=>w.Alive && Grown(w) && Strong(w) && Danger.Off(foe,w.Pos.XYZ)<=Watch.Leaves);
        bool Growls(Entity foe) => pack.Any(w=>w.Alive && Grown(w) && w.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager?.ActiveTasksBySlot.Any(t=>t is AiTaskVillageHunt hunt && ReferenceEquals(hunt.TargetEntity,foe))==true);

        // Whom each of them goes with. A pup stays with whoever raised it, and a grown one with a guard.
        void LeadPack(Resident[] people)
        {
            long now=api.World.ElapsedMilliseconds;
            if (now-led<Leads) return;
            led=now;
            // One that was born here, or has just grown up, does not know yet where it belongs.
            foreach (var e in api.World.LoadedEntities.Values.Where(e=>e.Alive && Tame(e) && !e.WatchedAttributes.HasAttribute(Belongs) && Within(e.Pos.AsBlockPos)).ToArray())
            {
                e.WatchedAttributes.SetString(Belongs,Mark);
                // Where a pup was a moment ago, and is no longer. The game puts a new animal there when one grows up.
                if (Grown(e) && pack.Where(p=>!Grown(p) && api.World.GetEntityById(p.EntityId)==null && Herd.Female(p.Code.Path)==Herd.Female(e.Code.Path) && p.Pos.DistanceTo(e.Pos)<Raised)
                    .OrderBy(p=>p.Pos.DistanceTo(e.Pos)).FirstOrDefault() is { } young) e.WatchedAttributes.SetString(PetName,young.WatchedAttributes.GetString(PetName));
            }
            pack=api.World.LoadedEntities.Values.Where(e=>e.Alive && Tame(e) && e.WatchedAttributes.GetString(Belongs)==Mark).OrderBy(e=>e.EntityId).ToArray();
            double hour=api.World.Calendar.TotalHours, since=Math.Clamp(hour-healed,0,1);
            healed=hour;
            if (pack.Length==0) return;
            foreach (var wolf in pack.Where(w=>string.IsNullOrEmpty(w.WatchedAttributes.GetString(PetName)))) wolf.WatchedAttributes.SetString(PetName,Pack.Name(pack.Select(w=>w.WatchedAttributes.GetString(PetName)).ToArray(),api.World.Rand));
            var all=people.Where(p=>p.Read("identity")!="").GroupBy(p=>p.Read("identity")).ToDictionary(g=>g.Key,g=>g.First());
            var guards=all.Values.Where(p=>p.Guards).Select(p=>p.Read("identity")).ToHashSet();
            var homes=Homes(all.Values);
            // Every guard has one before anybody has one for company.
            var with=new Dictionary<Entity,string>();
            foreach (var wolf in pack.Where(Grown)) if (wolf.WatchedAttributes.GetString(With) is { } own && (guards.Contains(own) || homes.Contains(own) && !with.ContainsValue(own))) with[wolf]=own;
            foreach (var guard in guards.Where(g=>!with.ContainsValue(g)))
                if (with.Where(w=>!guards.Contains(w.Value) || with.Values.Count(o=>o==w.Value)>1).Select(w=>w.Key).FirstOrDefault() is { } other) with[other]=guard;
            foreach (var wolf in pack)
            {
                if (Grown(wolf) && !with.ContainsKey(wolf) && Pack.Leader(guards,homes,with.Values) is { } next) with[wolf]=next;
                var whom=with.TryGetValue(wolf,out var mine) ? all[mine] : people.FirstOrDefault(p=>p.Read("trade")=="Breeder") ?? people.OrderBy(p=>p.EntityId).First();
                if (wolf.WatchedAttributes.GetString(With)!=whom.Read("identity")) { wolf.WatchedAttributes.SetString(With,whom.Read("identity")); wolf.WatchedAttributes.SetString("guardedName",whom.GetName()); }
                // Nobody opens a door for it. While they sleep it stays near the house. And a hurt one does not follow into a fight.
                long to=whom.InBed && wolf.Pos.DistanceTo(whom.Pos)<Porch || whom.Fights && !Strong(wolf) ? 0 : whom.EntityId;
                if (wolf.WatchedAttributes.GetLong("guardedEntityId")!=to) wolf.WatchedAttributes.SetLong("guardedEntityId",to);
                // They find their own food. A pair has young until there are enough of them.
                if (Grown(wolf))
                {
                    var eaten=wolf.WatchedAttributes.GetOrAddTreeAttribute("hunger"); float full=pack.Length<Pack.Most(guards.Count,homes.Length) ? 5 : 0;
                    if (eaten.GetFloat("saturation",-1)!=full) { eaten.SetFloat("saturation",full); wolf.WatchedAttributes.MarkPathDirty("hunger"); }
                }
                if (wolf.GetBehavior<EntityBehaviorHealth>() is { } body && body.Health<body.MaxHealth) body.Health=Math.Min(body.MaxHealth,body.Health+(float)(body.MaxHealth*since/Pack.Heals));
            }
        }

        string[] Homes(IEnumerable<Resident> people) => Pack.Homes(people.Where(p=>!p.Guards && p is not Child && Lodging(p)?.Terms.Ends>=Proposal.Never).Select(p=>
        {
            string id=p.Read("identity"); var two=Families.With(id);
            return (id,two?.Mother ?? id,p.Sheet.Likes=="animals",p.Sheet.Hates=="animals",p.Sheet.Gift("animals"),Families.Kids.Count(k=>k.Age!=Family.Grown && two!=null && (two.Has(k.Mother) || two.Has(k.Father))));
        }));
        // What the one of their home is called, or null.
        internal string Pet(string id) => pack.FirstOrDefault(w=>w.Alive && Grown(w) && w.WatchedAttributes.GetString(With) is { } whose && (whose==id || Families.With(id)?.Has(whose)==true || Families.Of(id) is { Settled: false } kid && (kid.Mother==whose || kid.Father==whose)))
            ?.WatchedAttributes.GetString(PetName);

        // Whom one of them goes for: a player only for the reason that a guard has (#370).
        internal bool Preys(Entity wolf,Entity on)
        {
            if (!on.Alive || on is Resident || !Grown(wolf) || !Strong(wolf)) return false;
            if (on is EntityPlayer) return Angry(on) && Danger.Off(on,wolf.Pos.XYZ)<=Watch.Leaves;
            if (!Danger.Of(on)) return false;
            double off=Danger.Off(on,wolf.Pos.XYZ);
            if (off>Watch.Sees || off>Watch.Close && !Within(on.Pos.AsBlockPos)) return false;
            if (stays.TryGetValue(on.EntityId,out var there) && there.Shut) return false;
            return Watch.Dares(Resident.Health(on),Near(on));
        }
        // An accident of somebody who belongs here.
        internal bool Forgives(Entity by) => by is Resident || by is EntityPlayer who && Read()?.Managed(who.PlayerUID)==true && !Angry(by);

        // #369. One that they can do without: every guard has one, and there is still a pair.
        Entity SpareWolf()
        {
            // One that lives with a family goes last.
            var grown=pack.Where(w=>w.Alive && Grown(w)).OrderBy(w=>Loaded(w.WatchedAttributes.GetString(With))?.Guards==true).ToArray();
            int guards=api.World.LoadedEntities.Values.OfType<Resident>().Count(r=>r.Guards && Ours(r));
            return Pack.Spare(guards,grown.Select(w=>w.Code.Path).ToArray()) is >=0 and var n ? grown[n] : null;
        }
        string GiveWolf(IPlayer who,Register v)
        {
            Require(Manages(v,who),"We only give our wolves to people who belong to the village.");
            var wolf=SpareWolf();
            Require(wolf!=null,pack.Length==0 ? "We have no wolves." : "We need the wolves that we have. Ask me again when there are more of them.");
            var its=wolf.WatchedAttributes;
            its.SetString(Belongs,"");
            its.RemoveAttribute("guardedEntityId");
            its.RemoveAttribute(With);
            its.SetString(Friend,who.PlayerUID);
            its.SetString("guardedName",who.PlayerName);
            pack=pack.Where(w=>w!=wolf).ToArray();
            led=long.MinValue/2;
            return $"Take {(Herd.Female(wolf.Code.Path)==true ? "her" : "him")}. {(Herd.Female(wolf.Code.Path)==true ? "She" : "He")} goes with you from now on, and waits where you tell {(Herd.Female(wolf.Code.Path)==true ? "her" : "him")} to.";
        }

        // A wolf pup without its mother.
        Entity Stray(Resident who,IPlayer owner,string code=null)
        {
            if (Read() is not { } v) return null;
            int guards=api.World.LoadedEntities.Values.OfType<Resident>().Count(r=>r.Guards && Ours(r));
            if (guards==0) return null;
            var own=pack.Where(w=>w.Alive).Select(w=>w.Code.Path).ToArray();
            var wild=api.World.LoadedEntities.Values.Where(e=>e.Alive && e.Code.Domain=="game" && e.Code.Path.StartsWith("wolf-",StringComparison.Ordinal) && e.Pos.Dimension==v.Centre.Dimension).ToArray();
            return wild.Where(e=>(code==null || e.Code.ToString()==code) && Pack.Wants(guards,own,e.Code.Path) && Resident.CatchChance(e)>0 && e.WatchedAttributes.GetInt("generation")==0 && !Released(e) && SettlementLogic.InBounds(v.Centre,e.Pos.Dimension,(int)e.Pos.X,(int)e.Pos.Y,(int)e.Pos.Z) &&
                    !wild.Any(w=>!Pack.Pup(w.Code.Path) && w.Pos.DistanceTo(e.Pos)<Pack.Lone) && !Shunned((int)e.Pos.X,(int)e.Pos.Z))
                .OrderBy(e=>e.Pos.SquareDistanceTo(who.Pos.XYZ)).Take(3).FirstOrDefault(e=>who.CanWalkTo(e,owner) && About(e).All(p=>Danger.Room(api.World,p,1,Broad)==null)); // One in a pen is somebody's.
        }

        // Raised by hand it is as used to people as one of the tenth generation, which is when the game takes an animal for tame.
        internal bool Adopt(string pup,BlockPos at)
        {
            string sex=Herd.Female(pup)==true ? "female" : "male";
            if (api.World.GetEntityType(new AssetLocation("villagersample:tamewolf-baby-"+sex)) is not { } kind || api.World.ClassRegistry.CreateEntity(kind) is not { } wolf) return false;
            wolf.Pos.SetPos(at.X+.5,at.Y+.05,at.Z+.5);
            wolf.Pos.Dimension=at.dimension;
            wolf.WatchedAttributes.SetInt("generation",10);
            wolf.WatchedAttributes.SetString(Belongs,Mark);
            api.World.SpawnEntity(wolf);
            led=long.MinValue/2;
            if (Read() is { } v) Tell(v,$"{v.Name}: A wolf pup grows up with us now.");
            return true;
        }
    }

    // What makes a tame wolf different from a wild one: whom it hunts and whom it bites.
    public class AiTaskVillageHunt : AiTaskSeekEntity
    {
        public AiTaskVillageHunt(EntityAgent entity,JsonObject taskConfig,JsonObject aiConfig) : base(entity,taskConfig,aiConfig) {}
        public override bool IsTargetableEntity(Entity e,float range) => TameWolves.Preys(entity,e);
        public override bool IsTargetableEntityNoTagsAll(Entity e,float range) => TameWolves.Preys(entity,e);
        public override bool IsTargetableEntityNoTagsNoAll(Entity e,float range) => TameWolves.Preys(entity,e);
        public override bool IsTargetableEntityWithTags(Entity e,float range) => TameWolves.Preys(entity,e);
        public override bool IgnoreDamageFrom(Entity by) => TameWolves.Forgives(entity,by) || base.IgnoreDamageFrom(by);
    }
    public class AiTaskVillageBite : AiTaskMeleeAttack
    {
        public AiTaskVillageBite(EntityAgent entity,JsonObject taskConfig,JsonObject aiConfig) : base(entity,taskConfig,aiConfig) {}
        public override bool IsTargetableEntity(Entity e,float range) => TameWolves.Preys(entity,e);
        public override bool IgnoreDamageFrom(Entity by) => TameWolves.Forgives(entity,by) || base.IgnoreDamageFrom(by);
        public override void OnEntityHurt(DamageSource source,float damage)
        {
            TameWolves.Hurt(entity,source,damage); // First, because then it knows whether to bite back.
            base.OnEntityHurt(source,damage);
        }
    }
    static class TameWolves
    {
        static Membership Home(Entity wolf) => wolf.Api is ICoreServerAPI server ? Villages.Of(server)?.With(wolf.WatchedAttributes.GetString(Membership.Belongs)) : null;
        internal static bool Preys(Entity wolf,Entity on) => Home(wolf) is { } village ? village.Preys(wolf,on) : Friend(wolf) is { } friend && Near(friend,wolf,on);
        // It bites people only when the guards go for them as well, also when somebody hits the wolf itself.
        internal static bool Forgives(Entity wolf,Entity by) => by is EntityPlayer or Resident && !Preys(wolf,by) || Home(wolf)?.Forgives(by)==true || by is EntityPlayer who && who.PlayerUID==wolf.WatchedAttributes.GetString(Membership.Friend);
        // #370. Whoever hurts a wolf of the village hurts the village.
        internal static void Hurt(Entity wolf,DamageSource source,float damage)
        {
            if (damage>0 && source.Type!=EnumDamageType.Heal && (source.GetCauseEntity() ?? source.SourceEntity) is EntityPlayer rough) Home(wolf)?.Wronged(wolf,rough,damage);
        }
        internal static EntityPlayer Friend(Entity wolf) => wolf.WatchedAttributes.GetString(Membership.Friend) is { Length: >0 } uid ? wolf.World.PlayerByUid(uid)?.Entity : null;
        // #369. It goes for what is dangerous and close to its friend. People are none of its business.
        const int Guarded=12;
        static bool Near(EntityPlayer friend,Entity wolf,Entity on) => on.Alive && on is not (EntityPlayer or Resident) && !wolf.WatchedAttributes.GetBool("commandSit") && friend.Pos.DistanceTo(wolf.Pos)<=2*Guarded &&
            Membership.Strong(wolf) && Danger.Of(on) && Danger.Off(on,friend.Pos.XYZ)<=Guarded;
    }

    // Sitting down and getting up, but only for its friend. The wolves of a village listen to nobody else.
    public class EntityBehaviorVillageWolf : EntityBehaviorCommandable
    {
        long told;
        public EntityBehaviorVillageWolf(Entity entity) : base(entity) {}
        public override string PropertyName() => "villagersample.wolf";
        // Bramble, tame wolf (female).
        public override string GetName(ref EnumHandling handled)
        {
            if (!entity.Alive || entity.WatchedAttributes.GetString(Membership.PetName) is not { Length: >0 } name) return null;
            handled=EnumHandling.PreventDefault;
            return Vintagestory.API.Config.Lang.Get("villagersample:wolf-called",name,Vintagestory.API.Config.Lang.GetMatching("villagersample:item-creature-"+entity.Code.Path));
        }
        public override void AfterInitialized(bool first) {} // The server says whom it follows. On the other side that one may be too far away to be known.
        bool Listens(Entity to) => to is EntityPlayer who && who.PlayerUID==entity.WatchedAttributes.GetString(Membership.Friend);
        public override void OnInteract(EntityAgent by,ItemSlot slot,Vec3d hit,EnumInteractMode mode,ref EnumHandling handled)
        {
            // The game repeats this while the button is held down.
            long now=entity.World.ElapsedMilliseconds; bool again=now-told<700;
            told=now;
            if (mode!=EnumInteractMode.Interact || again || !Listens(by)) return;
            base.OnInteract(by,slot,hit,mode,ref handled);
        }
        public override Vintagestory.API.Client.WorldInteraction[] GetInteractionHelp(Vintagestory.API.Client.IClientWorldAccessor world,EntitySelection es,Vintagestory.API.Client.IClientPlayer player,ref EnumHandling handled) =>
            Listens(player.Entity) ? base.GetInteractionHelp(world,es,player,ref handled) : null;
    }
}
