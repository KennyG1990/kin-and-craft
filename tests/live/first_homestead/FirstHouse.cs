using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.GameContent;
namespace VillageSample
{
    internal sealed partial class Membership
    {
        static int CountChecks;
        static void Must(bool ok,string title)
        {
            if (!ok) throw new Exception(title);
            CountChecks++;
        }
        static int Main(string[] args)
        {
            if (args is ["native"]) return NativeSamples.Run().GetAwaiter().GetResult();
            if (args.Length!=0) return 2;
            CheckCosts();
            CheckChoices();
            return 0;
        }

        // Check shape independently of Cottage and ExactCottage. The ridge runs
        // north/south. Every lower roof tile rises toward it by exactly one cell.
        static bool RoofFits(Plan plan)
        {
            var tiles=plan.Pieces.Where(p=>p.Role is "roof" or "ridge").ToArray();
            if (tiles.Length!=25) return false;
            int[] levels={2,3,4,3,2};
            string[] sides={"east","east","north","west","west"};
            for (int z=0;z<5;z++)
            for (int x=0;x<5;x++)
                if (tiles.Count(t=>t.At==new Cell(x,levels[x],z) && t.Side==sides[x] &&
                    t.Role==(x==2 ? "ridge" : "roof"))!=1) return false;
            return true;
        }

        static void CheckChoices()
        {
            Thought[] regular={new("other","normal",null)};
            Thought[] first={new(Cottage(1),"one",null)};
            Must(FirstChoices(false,regular,()=>throw new Exception("unnecessary search"))==regular,"regular wins if stocked");
            Must(FirstChoices(true,regular,()=>first).SequenceEqual(first.Concat(regular)),"prefer viable small cottage, preserve normal fallback");
            Must(FirstChoices(true,regular,()=>Array.Empty<Thought>())==regular,"keep valid normal work");
            Must(FirstChoices(true,Array.Empty<Thought>(),()=>first).SequenceEqual(first),"hillside");
            Must(FirstChoices(false,Array.Empty<Thought>(),()=>first).SequenceEqual(first),"original fallback");
            Must(FirstChoices(true,Array.Empty<Thought>(),()=>Array.Empty<Thought>()).Length==0,"no site");
            Must(!SuppliesCottage(null),"missing");
            Must(StarterDrawings.Known.Count==4,"four real designs");
            var centre=new Site(500,120,500,0);
            foreach (int n in new[]{1,2})
            foreach (bool legacy in new[]{true,false})
            for(int turn=0;turn<4;turn++)
            {
                string drawing=Cottage(n,legacy);
                var original=Plan.Read(drawing);
                Must(RoofFits(original),"all roof blocks rise to ridge");
                var wrong=original.Pieces.Select(p=>p.Role=="roof" ?
                    p with {Side=p.Side=="east" ? "west" : "east"} : p).ToArray();
                var flipped=Plan.Draw(original.Name,wrong,original.Floor,
                    wrong.Single(p=>p.Role=="door").At,original.Style);
                Must(!RoofFits(Plan.Read(flipped)) && !StarterDrawings.Known.Contains(flipped),
                    "reversed slopes with unchanged bill");
                var plan=original.Turned(turn).Moved(new(505,120,502));
                var step=Footholds.Number(plan,new(505,119,502));
                var h=new Building(Guid.NewGuid().ToString("N"),"home",Guid.NewGuid().ToString("N"),new(505,120,502,0),turn,new()) {Drawing=drawing, Ground=new[]{step}};
                var copy=JsonSerializer.Deserialize<Building>(JsonSerializer.Serialize(h));
                var approved=Building.Usable(new[]{copy},centre);
                Must(approved is [var saved] && SuppliesCottage(saved) && saved.Turn==turn && saved.Ground.SequenceEqual(h.Ground),"original drawing on reload");
                Must(ExactCottage(plan.Levelled(copy.Ground),legacy),"same turned and graded geometry");
                Must(!SuppliesCottage(h with {Drawing=null}),"blank drawing");
                Must(!SuppliesCottage(h with {Done=true}),"finished house");
                Must(!SuppliesCottage(h with {Land=true}),"camp");
                Must(!SuppliesCottage(h with {Quit=true}),"cancelled");
                Must(!SuppliesCottage(h with {Razes=true}),"demolition");
                Must(!SuppliesCottage(h with {Was=h}),"addition");
                Must(!SuppliesCottage(h with {Things=Array.Empty<Piece>()}),"room");
                Must(!SuppliesCottage(h with {Plan="workshop"}),"wrong assignment");
                var fake=drawing.Replace("cob-none","planks-oak-ud");
                Must(fake!=drawing && Plan.Read(fake).Name==plan.Name && !SuppliesCottage(h with {Drawing=fake}),"same label, different bill");
                Must(!SuppliesCottage(h with {Drawing=drawing.Replace("woodland cottage","house")}),"different label");
            }
            foreach (string side in new[]{"east","west","north","south"})
            foreach (bool personal in new[]{true,false})
            foreach (bool loot in new[]{true,false})
            foreach (string type in new[]{"reed","ruin"})
            {
                var b=new BlockEntityGenericTypedContainer { type=type,isPerPlayer=personal,retrieveOnly=loot };
                bool shared=!personal && !loot;
                Must(Resident.FirstStoreKind("game:stationarybasket-"+side,b)==(shared && type=="reed"),"reed station");
                Must(Resident.FirstStoreKind("game:chest-"+side,b)==shared,"shared chest");
                Must(!Resident.FirstStoreKind("mod:chest-"+side,b),"foreign block");
                Must(!Resident.FirstStoreKind("game:stationarybasket-oops",b),"unrecognised basket");
                Must(!Resident.FirstStoreKind(null,b),"unknown block");
            }
            Must(!Resident.FirstStoreKind("game:chest-east",null),"absent entity");
            Console.WriteLine("PASS "+CountChecks+" first-house site, storage kind and building round-trip checks");
        }
    }
}
