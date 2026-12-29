using System;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    public partial class Resident
    {
        // This order uses the two plain, trait-free grid recipes only. The actual
        // output stays in the authorized chest. Creative flax is private to the batch.
        sealed record TextileBatch(IInventory Slots, ItemSlot Source, ItemStack Fibers, ItemStack Twine, int Spun);
        TextileBatch textiles;

        internal string Linen(IPlayer owner, BlockPos chest, IInventory slots)
        {
            bool creative=FreeProduction;
            if (!InVillageWorld() || !Alive || Assigned || HasDelivery || Settling || Read("trade")!="Weaver" ||
                slots == null || slots.Count < 3 || !ReferenceEquals(Storehouse(World,chest,owner),slots) ||
                (!creative && (slots[0].Itemstack?.Collectible.Code.ToString()!="game:flaxfibers" ||
                slots[0].StackSize != 16)) || !slots[1].Empty || !slots[2].Empty)
                throw new InvalidOperationException("Need 16 flax fibers in slot one and two empty output slots.");
            AssignDuty(chest,owner,"weave");
            var flax=creative ? new DummySlot(Ingredient("flaxfibers",16)) : slots[0];
            textiles = new TextileBatch(slots,flax,flax.Itemstack,null,0);
            Write("activity","Checking flax stock");
            return "Plain linen requested.";
        }

        bool Intact(TextileBatch t)
        {
            var slots = t.Slots;
            return (t.Source is not DummySlot || t.Spun==4 || FreeProduction) && slots[2].Empty && t.Source.StackSize == 16 - 4*t.Spun && slots[1].StackSize == t.Spun &&
                (t.Spun==4 ? t.Source.Empty : ReferenceEquals(t.Source.Itemstack,t.Fibers) &&
                    t.Fibers.Collectible.Code.ToString()=="game:flaxfibers") &&
                (t.Spun==0 ? slots[1].Empty : ReferenceEquals(slots[1].Itemstack,t.Twine) &&
                    t.Twine.Collectible.Code.ToString()=="game:flaxtwine");
        }

        ItemStack TextileRecipe(IPlayer owner, ItemStack input, string output)
        {
            var grid = Enumerable.Range(0,4).Select(i => {
                var unit = input.Clone();
                unit.StackSize = 1;
                return (ItemSlot)new DummySlot(unit);
            }).ToArray();
            var match = World.GridRecipes.Where(r => r.Enabled && r.Width==2 && r.Height==2 &&
                !r.Shapeless && r.RequiresTrait==null && r.Output?.Code?.ToString()==output &&
                r.Output.Quantity==1 && r.ResolvedIngredients?.Length==4 &&
                r.ResolvedIngredients.All(i => i!=null && !i.IsTool && i.ReturnedStack==null && i.Quantity==1) &&
                r.Matches(owner,World,grid,2)).Take(2).ToArray();
            if (match.Length!=1 || !match[0].ConsumeInput(owner,grid,2) || grid.Any(s=>!s.Empty)) return null;
            var product = match[0].Output.ResolvedItemStack?.Clone();
            return product?.StackSize==1 && product.Collectible.Code.ToString()==output ? product : null;
        }

        void TextileTick(Execution a, IPlayer owner, bool near, float dt)
        {
            var t = textiles;
            if (!ReferenceEquals(t.Slots,a.StationSlots) || !Intact(t))
            {
                Decline("Flax stock changed. Inspect the batch.");
                return;
            }
            bool spin = t.Spun < 4;
            string verb = spin ? "spin" : "weave";
            if (!ReadyAtChest(a,owner,near,dt,verb,spin ? new Effect("materials",25) : new Effect("order",100),
                spin ? "Spinning flax" : "Weaving linen")) return;
            ApplyTextile(a,owner,t,spin);
        }

        // A registered grid recipe needs a working position beside the material chest.
        bool ReadyAtChest(Execution a, IPlayer owner, bool near, float dt, string verb, Effect effect, string activity)
        {
            string site = $"{a.Site.dimension}-{a.Site.X}-{a.Site.Y}-{a.Site.Z}";
            if (a.Intent == null && a.Choice == null)
            {
                var option = near ? new Offer(verb,site,4,0,effect)
                    : new Offer("walk",site,1,1,new Effect("access",100));
                a.Choice = Task.Run(() => a.Engine.Choose(option));
                return false;
            }
            if (a.Choice != null && !AcceptChoice(a)) return false;
            a.Time += dt * Pace(a);
            if (a.Intent.Offer.Verb=="walk")
            {
                if (near)
                {
                    Halt();
                    if (a.Time>=.25f) Acknowledge(true,false);
                }
                else if (!PassageStep(a,owner,dt)) Approach(a.Site,dt);
                return false;
            }
            if (!near || a.Intent.Offer.Verb!=verb || a.Intent.Offer.Site!=site)
            {
                Decline("Work face or crafting action changed");
                return false;
            }
            Write("activity",activity);
            if (a.Time<.25f) return false;
            a.Time=0;
            return ++a.Ticks>=a.Intent.Offer.Duration;
        }

        void ApplyTextile(Execution a, IPlayer owner, TextileBatch t, bool spin)
        {
            var input = spin ? t.Source : t.Slots[1];
            var target = t.Slots[spin ? 1 : 2];
            string output = spin ? "game:flaxtwine" : "game:linen-normal-down";
            var product = TextileRecipe(owner,input.Itemstack,output);
            if (product==null || !target.CanHold(new DummySlot(product)) ||
                (!target.Empty && (!target.Itemstack.Equals(World,product) || target.StackSize>=product.Collectible.MaxStackSize)))
            {
                Decline("Textile recipe or destination unavailable");
                return;
            }
            Write("unsettled",a.Intent.Token);
            try
            {
                if (input.TakeOut(4)?.StackSize!=4) { StopForReview("Textile input changed"); return; }
                if (target.Empty) target.Itemstack=product;
                else target.Itemstack.StackSize++;
                input.MarkDirty();
                target.MarkDirty();
                World.BlockAccessor.GetBlockEntity(a.Site).MarkDirty(true);
                if (spin) textiles = t with { Spun=t.Spun+1, Twine=target.Itemstack };
                if (spin ? !Intact(textiles) : !input.Empty || target.StackSize!=1 ||
                    target.Itemstack.Collectible.Code.ToString()!=output)
                {
                    StopForReview("Inspect textile output");
                    return;
                }
            }
            catch (Exception ex) { StopForReview("Textile work interrupted: "+ex.GetType().Name); return; }
            if (!spin)
            {
                textiles = null;
                Write("job","done");
                Write("activity","Stored one plain linen");
                Stat("orders",Stat("orders")+1);
                Write("memory","I spun sixteen flax fibers and made one plain linen at "+Membership.DisplayLocation(World,a.Site)+".");
                Write("work-"+Stat("orders"),Read("memory"));
                RememberWork("weave","linen",a.Site);
            }
            Acknowledge(true,!spin);
        }
    }
}
