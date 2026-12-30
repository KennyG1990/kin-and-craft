using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #205. An animal breeder raises animals, and a butcher takes those that the herd can spare. In a camp without a butcher the cook does it.
    internal sealed partial class Membership
    {
        // The pens of the animal breeders. Nobody touches an animal of a player that stands somewhere else.
        IEnumerable<Entity[]> Herds(Register v)
        {
            var seen=new HashSet<Cell>();
            foreach (var at in (v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Duty=="breeder").Select(w=>w.Places.GetValueOrDefault("trough")).Where(p=>p!=null).Distinct())
                if (PenAt(new(at.X,at.Y,at.Z,at.Dimension)) is { Count: >0 } pen && !pen.Overlaps(seen))
                {
                    seen.UnionWith(pen);
                    yield return Animals(pen,at.Dimension);
                }
        }

        // One that the herd can spare, or one that they have killed already and did not cut up.
        internal Entity Surplus(Resident who,IPlayer owner,bool hungry=true)
        {
            if (Read() is not { } v) return null;
            if (api.World.LoadedEntities.Values.Where(e=>e is EntityAgent && !e.Alive && e.Code.Domain=="game" && Meat.Game(e.Code.Path) && e.Attributes.GetString(Prize)==v.Id && Within(e.Pos.AsBlockPos,Afield) && Resident.Whole(e)).Take(2).FirstOrDefault(e=>who.CanWalkTo(e,owner)) is { } lies) return lies;
            foreach (var herd in Herds(v))
            {
                var kept=new HashSet<Entity>();
                // Several times, because nobody may be able to walk to the first one.
                for (int tries=0;tries<3;tries++)
                {
                    int one=Herd.Spare(herd.Select(e=>new Herd.Head(e.Code.Path,kept.Contains(e) || Keeps(e),Resident.Yields(e)*(e.GetBehavior<EntityBehaviorHarvestable>()?.AnimalWeight ?? 1))).ToArray(),hungry);
                    if (one<0) break;
                    if (who.MayHandle(herd[one].Pos.AsBlockPos,owner) && who.CanWalkTo(herd[one],owner)) return herd[one];
                    kept.Add(herd[one]);
                }
            }
            return null;
        }
        // It will have young, a player owns it, or somebody gave it a name. In the game itself only a riding animal has an owner, but mods change that.
        static bool Keeps(Entity e) => e.WatchedAttributes.GetTreeAttribute("multiply")?.GetBool("isPregnant")==true || e.WatchedAttributes.GetTreeAttribute("ownedby")!=null || !string.IsNullOrEmpty(e.GetBehavior<EntityBehaviorNameTag>()?.DisplayName);
        // Whether it can still go, just before they do it. One of the others may have died or been taken meanwhile.
        internal bool CanSpare(Entity beast) => Read() is { } v && Herds(v).FirstOrDefault(h=>h.Contains(beast)) is { } herd && Herd.Spares(herd.Select(e=>new Herd.Head(e.Code.Path,Keeps(e),1)).ToArray(),Array.IndexOf(herd,beast));

        static bool Butchers(Resident r) => Duties.Training(r.Read("trade"))=="butcher" && r.Fit && !r.Careful && r.Tends==null;

        // There may be several chests around, and the player has to know which one they mean.
        string Named(Site at) => at==null ? "" : $" at {DisplayLocation(api.World,Block(at))}";

        // Lacks: how much food there is too little, with the meat that is still raw. True when they went for one, or made the knife for it.
        bool Slaughter(Register v,Resident who,string duty,Workshop home,IPlayer owner,Resident[] people,double lacks,bool full)
        {
            const string stock="stock"; bool hungry=lacks>=Meat.Each;
            if (duty!="butcher" && !(Alone && duty=="cook" && !people.Any(Butchers)) || !hungry && !full || who.Careful || !who.Fit || !who.Willing || who.FreePockets(duty)<3 || Beyond(who,stock) ||
                people.Any(r=>r.OpenOrder is { } o && (o.Stalks || o.Makes is "knifeblade-flint" or Handwork.FlintKnife))) return false; // One at a time.
            var own=home?.Places.GetValueOrDefault(Trade.Chest);
            // The knife lies in the work chest or with the tools of all of them (#908).
            var chests=new[] {own}.Concat(Kitchen(v)).Append(Trunk).Append(ToolChest(v,"knife",owner)).Where(p=>p!=null).Distinct().Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null).ToArray();
            var knives=chests.FirstOrDefault(c=>c.Chest.Any(Resident.Knife));
            bool Has(IInventory chest,string code) => chest.Any(s=>Resident.Plain(s)==code);
            if (!CreativeConstruction && knives.Chest==null && !chests.Any(c=>Has(c.Chest,"stick") && (Has(c.Chest,"flint") || Has(c.Chest,"knifeblade-flint"))))
                return own==null ? false : throw new InvalidOperationException($"I need a knife in my work chest{Named(own)}");
            bool Holds(Site p) => ChestAt(p,owner)?.Count(s=>s.Empty)>=4;
            if (new[] {own,Pantry(v,owner)}.FirstOrDefault(p=>p!=null && Holds(p)) is not { } store) return own==null ? false : throw new InvalidOperationException($"I need four free slots in my work chest{Named(own)}");
            if (Surplus(who,owner,hungry) is not { } beast) { Beyond(who,stock,InVain); return false; } // The search costs a lot. They look again after a while.
            if (knives.Chest!=null) return who.Butcher(duty,owner,knives.At,store,knives.Chest.First(Resident.Knife),beast);
            return Prepare(who,duty,owner,chests,Handwork.FlintKnife,v);
        }

        // In a village of a player a butcher works out of one chest. They go for the next one when the meat of the last one is gone.
        void Butchery(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (home?.Places.GetValueOrDefault(Trade.Chest) is not { } at || ChestAt(at,owner)==null)
            {
                var (places,problem)=who.Settle(duty,owner,v.Centre,new Chosen(who.GetName(),home));
                if (places?.ContainsKey(Trade.Chest)!=true) throw new InvalidOperationException(problem ?? "I have no work chest here");
                if (Settle(who,duty,places) is { } news) Say(owner,news);
                home=Read().Home(who.Read("identity"));
                at=home.Places[Trade.Chest];
            }
            if (Looking(home,Trade.Chest)) return; // Somebody has it open just now.
            bool gone=ChestAt(at,owner)?.Any(s=>!s.Empty && Meat.Raw(s.Itemstack.Collectible.Code.Path))==false;
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
            if (gone && Slaughter(v,who,duty,home,owner,people,2*Meat.Each,true)) who.Started();
            else if (gone && v.Workplaces?.Any(w=>w.Duty=="breeder")!=true) throw new InvalidOperationException("Nobody here looks after animals, so there is none that I could take");
        }
    }

    public partial class Resident
    {
        internal static bool Knife(ItemSlot s) => !s.Empty && s.Itemstack.Collectible.Code is { Domain: "game" } code && code.Path.StartsWith("knife-",StringComparison.Ordinal) && s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack)>4;

        internal bool Butcher(string duty,IPlayer owner,Site knives,Site store,ItemSlot knife,Entity beast)
        {
            string code=SmithCode(knife);
            StartAside(Society.Actions.SlaughterJob(duty,NewTicket()),owner,new() {["tools"]=Block(knives),["patch"]=beast.Pos.AsBlockPos,["store"]=Block(store)},new[] {new Parcel(beast.Code.ToString(),1,Beast(beast)),new Parcel(code,1,"knife")},VillageSample.Shelf.Stock);
            if (aside?.Slaughters!=true) return false;
            aside.Beast=beast;
            aside.Slain=!beast.Alive;
            World.Logger.Notification("Village: {0} slaughters a {1} at {2}.",GetName(),Beast(beast),Membership.DisplayLocation(World,beast.Pos.AsBlockPos));
            return true;
        }

        // Which animal comes next for this order.
        Entity NextBeast(bool slaughters,IPlayer owner) => slaughters ? OurVillage?.Surplus(this,owner) : OurVillage?.Prey(this,owner);
    }
}
