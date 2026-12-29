using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #703. People who live by themselves fish in their own pond when food runs short. Whoever comes to the gate also clears it, because a pond behind weeds or ice goes bad.
    internal sealed partial class Membership
    {
        // The gate of their pond, as long as it stands and somebody is near enough to see it.
        internal FishGate PondGate() => Read() is { } v && ThePond is { } site && Of(v,site) is { Done: true } ? api.World.BlockAccessor.GetBlockEntity(Block(site.Gate)) as FishGate : null;

        // The trades of all others who could do it just as well.
        static System.Collections.Generic.IEnumerable<string> Hands(Resident[] people) => people.Where(r=>r is not Child && r.Fit && !r.Careful).Select(r=>Duties.Training(r.Read("trade")));

        // Lacks: how much food there is too little, with the meat that is still raw. True when they went there, or made the net for it.
        bool GoFishing(Register v,Resident who,string duty,IPlayer owner,Resident[] people,double lacks)
        {
            const string angling="angling";
            if (!Netting.Goes(duty,Hands(people)) || who.Careful || !who.Willing || Beyond(who,angling) ||
                people.Any(r=>r.OpenOrder is { } o && (o.Fishes || o.Makes==Netting.Net))) return false; // One at a time.
            if (PondGate() is not { Sound: true } gate) return false;
            bool eats=lacks>=Meat.Worth(Netting.Catch) && Netting.Worth(gate.Hope(Netting.Soon),gate.Grown);
            if (!eats && !gate.Busy) return false;
            var at=Place(gate.Pos.UpCopy()); // They stand on the wall beside it.
            if (Shunned(at.X,at.Z) || !who.MayHandle(Block(at),owner) || Pantry(v,owner) is not { } home) return false;
            var chests=Kitchen(v).Append(Trunk).Append(ToolChest(v,"knife",owner)).Where(p=>p!=null).Distinct().Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null).ToArray();
            var nets=chests.FirstOrDefault(c=>c.Chest.Any(Resident.Net));
            if (nets.Chest==null)
            {
                if (Prepare(who,duty,owner,chests,Netting.Net,v)) return true;
                Beyond(who,angling,InVain); // Sticks or reeds are missing. They look again after a while.
                return false;
            }
            if (!Reach(who,owner,v.Centre)(at)) { Beyond(who,angling,InVain); return false; }
            return who.Fish(duty,owner,nets.At,home,nets.Chest.Where(Resident.Net).OrderBy(s=>s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack)).First(),at,eats);
        }
    }

    public partial class Resident
    {
        internal static bool Net(ItemSlot s) => !s.Empty && Netting.Is(SmithCode(s)) && s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack)>2;

        // Eats: they want fish. Otherwise they only clear the gate.
        internal bool Fish(string duty,IPlayer owner,Site tools,Site store,ItemSlot net,Site gate,bool eats)
        {
            StartAside(Society.Actions.FishJob(duty,NewTicket()),owner,new() {["tools"]=Block(tools),["patch"]=Block(gate),["store"]=Block(store)},
                new[] {new Parcel(Codes.Full(Netting.Catch),eats ? Netting.Fish : 0,"fish"),new Parcel(SmithCode(net),1,"dip net")},VillageSample.Shelf.Pond);
            if (aside?.Fishes!=true) return false;
            World.Logger.Notification("Village: {0} {1} at {2}.",GetName(),eats ? "goes fishing in the pond" : "goes to clear the gate of the pond",Membership.DisplayLocation(World,Block(gate)));
            return true;
        }

        // One dip after the other, while the tide runs. True when they go home. Whoever takes too long goes home too: a step of the simulation has an end.
        bool Dip(Execution a,SideJob b)
        {
            Write("ambient","");
            var net=b.Pack.FirstOrDefault(Net);
            if (OurVillage?.PondGate() is not { Sound: true } gate || net==null) return true;
            if (gate.Busy) { Write("ambient",Dipping); gate.Clear(); return false; }
            if (b.Goods[0].Count==0 || Netting.Enough(b.Hops,b.Cuts,a.Time,gate.Hope(),gate.Hope(Netting.Soon),gate.Grown)) return true;
            if (gate.Hope()<Netting.Poor) return false; // They wait for the tide.
            Write("ambient",Dipping);
            b.Cuts++;
            net.Itemstack.Collectible.DamageItem(World,this,net,1);
            net.MarkDirty();
            World.PlaySoundAt(new AssetLocation("game:sounds/environment/smallsplash"),a.Site.X+.5,a.Site.Y,a.Site.Z+.5,null,true,16,.6f);
            if (gate.Take(World.Rand.NextDouble(),World.Rand.NextDouble()) is { } fish)
            {
                b.Hops++;
                Stat("fish",Stat("fish")+1);
                foreach (var stack in Cleaned(fish))
                {
                    var slot=new DummySlot(stack);
                    foreach (var to in Pockets(b.Pack,b.Job.Duty).Where(s=>s.Empty || s.CanTakeFrom(slot)).OrderBy(s=>s.Empty).ToArray()) if (!slot.Empty) slot.TryPutInto(World,to,slot.StackSize);
                    if (!slot.Empty) World.SpawnItemEntity(slot.Itemstack,Pos.XYZ);
                }
                foreach (var s in b.Pack) s.MarkDirty();
            }
            Carrier().storeInv();
            return false;
        }
        const string Dipping="balanced-hoe-till";

        // What a player with a knife makes of it.
        static ItemStack[] Cleaned(ItemStack fish)
        {
            var parts=fish.Collectible.GetBehavior<CollectibleBehaviorGroundStoredProcessable>()?.ProcessedStacks?.Where(d=>d?.ResolvedItemstack!=null).Select(d=>d.GetNextItemStack()).Where(s=>s is { StackSize: >0 }).ToArray();
            return parts is { Length: >0 } ? parts : new[] {fish};
        }
    }
}
