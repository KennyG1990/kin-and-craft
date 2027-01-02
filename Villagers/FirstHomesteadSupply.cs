using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;

namespace VillageSample
{
    public partial class Resident
    {
        // LookForWork consumes nextLook even if construction lacks the first block.
        // The basket has its own retry interval. Keep the ordered-work safety checks.
        internal bool CanSupplyHome() =>
            !Afraid && MountedOn==null && CannotStart("builder")==null && !Tired("builder") &&
            !Attributes.HasAttribute(Key+"slept") &&
            Rest.Night(World.Calendar.TotalHours,World.Calendar.HoursPerDay,out _)<0;
    }

    internal sealed partial class Membership
    {
        // The first builder can be their own supplier. Work only from the basket they
        // made for this order. Leave unrelated chests, later houses and camps alone.
        long nextForage;
        internal bool FirstSupplies(Resident who,IPlayer owner)
        {
            if (who.Read("trade").Equals("cook",StringComparison.OrdinalIgnoreCase))
                return FirstFood(who,owner);
            if (who.Read("trade").Equals("arborist",StringComparison.OrdinalIgnoreCase))
                return FirstTimber(who,owner);
            string tagged=who.Read("firstBasket");
            if (api.World.ElapsedMilliseconds<nextForage ||
                !who.Alive || who.Guest || who.Helpless || who.InBed || who.Assigned || who.Fights ||
                who.Careful || who.OpenOrder!=null || Alone || CreativeConstruction || Called(who) ||
                Read() is not { } v || owner.PlayerUID!=v.Owner || !Current(who) ||
                who.Pos.Dimension!=v.Centre.Dimension || !Ours(who)) return false;
            string id=who.Read("identity");
            if (v.Active(id,Hour)?.Terms.Duty!="builder" || Unfinished(v,id) is not { Drawing:not null } house ||
                house.Person!=id || house.Land || house.Was!=null)
                return false;
            nextForage=api.World.ElapsedMilliseconds+15000;
            if (string.IsNullOrEmpty(tagged)) return FirstReeds(who,owner,v,house);
            if (!tagged.StartsWith(house.Id+" ",StringComparison.Ordinal)) return false;
            if (tagged.Split(' ') is not [_,var x,var y,var z,var d] ||
                !int.TryParse(x,out int a) || !int.TryParse(y,out int b) || !int.TryParse(z,out int c) ||
                !int.TryParse(d,out int dimension) || !SettlementLogic.InBounds(v.Estate,dimension,a,b,c)) return false;
            var at=new Site(a,b,c,dimension);
            if (ChestAt(at,owner) is not { Count:8 } box ||
                api.World.BlockAccessor.GetBlock(Block(at)).Code.ToString()!="game:stationarybasket-east" ||
                who.FreePockets("builder")!=6 || !who.CanSupplyHome()) return false;
            var plan=Standing(house);
            if (!SuppliesCottage(house)) return false;
            var missing=who.Needing(house,plan,box);
            if (missing.Lacks.Count==0) return false;

            var slots=Resident.Contents(box);
            var have=slots.Where(s=>s.Code!=null && s.Holds==null)
                .GroupBy(s=>Codes.Short(s.Code)).ToDictionary(g=>g.Key,g=>g.Sum(s=>s.Count));
            if (!ReserveFoundation(missing,have)) return false;
            var others=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
            if (others.Any(r=>r.Uses(at))) return false;
            var left=Resident.Missing(api.World,house,plan);
            string guest=GuestCot(who,owner,v,at,house,plan,left,slots,others);
            bool bed=guest!=null || NeedsFirstCot(who,owner,v,at,missing,box,others);
            if (bed && box.FirstOrDefault(s=>!s.Empty && s.Itemstack.Collectible.Code.ToString()==Codes.Full(FirstCot)) is { } cot)
            {
                try { if (SetFirstCot(who,owner,v,at,plan,cot,guest,house.Id)) return true; }
                catch (InvalidOperationException e) { who.Lacking(e.Message); return false; }
            }
            var land=Look(v);
            bool AxeDue() => others.Any(r=>r.CarriesAxe || r.OpenOrder?.Makes is "axehead-flint" or Handwork.FlintAxe)
                || Bringing(others,at,c=>Codes.Short(c) is "axehead-flint" or Handwork.FlintAxe)>0
                || ToolChest(v,"axe",owner)!=null;
            bool Available(string code) => code switch
            {
                "flint" or "stick" => Patch(land,v,who,owner,code,at,others)!=null,
                _ => Handwork.Earth(code) ? Dug(land,code) : land.Count(code)>0
            };
            var (raw,make)=CottageWork(missing,plan,have,
                w=>w.Tools.All(t=>box.Any(s=>Resident.IsTool(s,t,w.Wear))),Available,AxeDue,bed,
                left.Any(p=>p.Role=="firepit"),left);
            bool Begin()
            {
                if (make is { } step && BasketCraft(slots,step,who.StackOf(step.Work.Makes)) &&
                    who.Make("builder",owner,at,at,step)) return true;
                foreach (var (code,amount) in raw)
                {
                    if (Find.For(code) is not { Eaten:false } find || (find.Digs && !Handwork.Earth(code))) continue;
                    int need=amount-Bringing(others,at,k=>k==Codes.Full(code))-(Handwork.Earth(code) ? missing.Spoil : 0);
                    int trip=BasketTrip(slots,code,Math.Min(need,find.Trip),who.StackOf(code));
                    if (trip<=0) continue;
                    var target=Handwork.Earth(code) ? CottageEarth(land,v,who,owner,code,at,others)
                        : Patch(land,v,who,owner,code,at,others)?.At;
                    if (target==null && code==Handwork.Grass)
                        target=SmallGrass(land,v,who,owner,at,others);
                    if (target!=null)
                        return who.Gather("builder",owner,at,target,code,trip);
                }
                return !bed && FirstCopper(v,who,owner,house,at,left,slots,others,land);
            }
            try
            {
                if (!bed && ProvideBoard(v,who,owner,house,plan,at,left,slots,box,others)) return true;
                if (!Begin()) return false;
                who.Write("errand",who.Read("builderOrder"));
                who.Write("lacking","");
                return true;
            }
            catch (InvalidOperationException e)
            {
                who.Lacking(e.Message);
                return false;
            }
        }

        // #797. After the dense stands are cut, two more handfuls can still
        // finish a bed. Keep the normal survey, reach and gathering rules.
        Site SmallGrass(Lying land,Register v,Resident who,IPlayer owner,Site chest,Resident[] people)
        {
            var grass=land.High.GetValueOrDefault(Handwork.Grass) ?? new int[2*Wide+1,2*Wide+1];
            var busy=people.Where(r=>r.OpenOrder?.Gathers==true)
                .SelectMany(r=>new[]{r.OpenOrder.Places["patch"],r.Headed,Place(r.Pos.AsBlockPos)})
                .Where(p=>p!=null).ToArray();
            var walkable=Reach(who,owner,v.Centre);
            bool CanCut(Site at)
            {
                var block=Block(at);
                var map=api.World.BlockAccessor;
                return !Shunned(at.X,at.Z) && map.GetChunkAtBlockPos(block)!=null &&
                    Gives(map.GetBlock(block)).Goods==Handwork.Grass &&
                    map.GetBlock(block,BlockLayersAccess.Fluid).Id==0 && walkable(at) &&
                    who.MayTake(block,Find.Straw,owner,null);
            }
            // #811. In forest the rain map often stops at the leaves. The
            // terrain map only suggests a height. Check for real, dry grass
            // there today before ranking the stand, then check access again.
            var world=api.World.BlockAccessor;
            var pos=Block(v.Centre);
            (int Ground,int Rain)? Heights(int x,int z)
            {
                pos.Set(x,v.Centre.Y,z);
                if (world.GetChunkAtBlockPos(pos)==null) return null;
                return (world.GetTerrainMapheightAt(pos),world.GetRainMapHeightAt(x,z));
            }
            bool Tuft(int x,int y,int z)
            {
                pos.Set(x,y,z);
                return world.GetChunkAtBlockPos(pos)!=null &&
                    Gives(world.GetBlock(pos)).Goods==Handwork.Grass &&
                    world.GetBlock(pos,BlockLayersAccess.Fluid).Id==0;
            }
            var all=UnderTrees(grass,v.Centre,Heights,Tuft);
            return ThinStand(all,v.Centre,chest,busy,CanCut,includeDense:true);
        }

        internal static int[,] UnderTrees(int[,] known,Site centre,
            System.Func<int,int,(int Ground,int Rain)?> heights,System.Func<int,int,int,bool> tuft)
        {
            if (centre.Dimension!=0) return known;
            var all=(int[,])known.Clone();
            int w=all.GetLength(0),d=all.GetLength(1);
            for (int i=0;i<w;i++) for (int j=0;j<d;j++)
            {
                if (all[i,j]!=0) continue;
                int x=centre.X+i-w/2,z=centre.Z+j-d/2;
                if (heights(x,z) is not { } column || column.Ground<=0) continue;
                int y=column.Ground+1;
                if (y<column.Rain && Math.Abs(y-centre.Y)<=8 && tuft(x,y,z)) all[i,j]=y;
            }
            return all;
        }

        internal static Site ThinStand(int[,] grass,Site centre,Site chest,Site[] busy,System.Func<Site,bool> canCut,bool includeDense=false)
        {
            const int reach=Resident.Swath;
            int width=grass.GetLength(0),depth=grass.GetLength(1);
            var options=new List<(Site At,double Cost)>();
            for (int x=reach;x<width-reach;x++) for (int z=reach;z<depth-reach;z++)
            {
                int y=grass[x,z];
                if (y<=0) continue;
                var at=new Site(centre.X+x-width/2,y,centre.Z+z-depth/2,centre.Dimension);
                if (busy.Any(p=>Math.Abs(p.X-at.X)+Math.Abs(p.Z-at.Z)<=2*reach+1)) continue;
                int nearby=0;
                for (int i=-reach;i<=reach;i++) for (int j=-reach;j<=reach;j++)
                    if (i*i+j*j<=reach*reach && grass[x+i,z+j]>0 && Math.Abs(grass[x+i,z+j]-y)<=1) nearby++;
                if (!includeDense && nearby>=Find.Straw.Least) continue;
                var distance=Math.Sqrt(Math.Pow(chest.X-at.X,2)+Math.Pow(chest.Z-at.Z,2));
                options.Add((at,(distance+12)/nearby));
            }
            return options.OrderBy(p=>p.Cost).Take(400).Select(p=>p.At).FirstOrDefault(canCut);
        }

        // #790. A load of loose earth fills holes, but cannot on its own
        // identify the building chest. Keep it aside while making the first
        // wall blocks. Only change the local tally, never the actual slots.
        internal static bool ReserveFoundation(Load missing,Dictionary<string,int> have)
        {
            if (missing.Goods.Count==0) return true;
            if (have.Any(p=>p.Value>0 && Material.Any(p.Key)) ||
                missing.Goods.Any(p=>!Handwork.Earth(p.Key) || p.Value>have.GetValueOrDefault(p.Key)))
                return false;
            foreach (var (code,count) in missing.Goods) have[code]-=count;
            return true;
        }

        // #788. Only plan against the contents of this builder's own basket.
        // The roof consumes much more grass than the walls. Once a batch of
        // cob is within reach, fetch its other ingredient before more thatch.
        internal static (KeyValuePair<string,int>[] Fetch,Handwork.Step Make) CottageWork(
            Load missing,Plan plan,IReadOnlyDictionary<string,int> have,
            System.Func<Handwork.Work,bool> tool,System.Func<string,bool> available,System.Func<bool> axeDue=null,
            bool needCot=false,bool needsHearth=false,Piece[] open=null)
        {
            if (needCot && have.GetValueOrDefault(FirstCot)==0)
            {
                var request=new Dictionary<string,int> { [FirstCot]=1 };
                var (grass,whole,batch)=Handwork.Plan(request,have,tool,lies:available);
                if (grass.Count==0 && (whole??batch) is { } task) return (Array.Empty<KeyValuePair<string,int>>(),task);
                // An exhausted surface scan still allows the checked under-tree search.
                if (grass.Count==1 && grass.ContainsKey(Handwork.Grass))
                    return (grass.ToArray(),null);
            }
            // #818. Once the walls stand, bring home enough grass to finish
            // the next recipe. A partial bale can use the only slot needed for
            // the rest of its grass. The hearth gets its loose grass separately.
            if (open is {Length:>0} &&
                open.All(p=>p.Role is "roof" or "ridge" or "bed" or "firepit" or "door"))
            {
                foreach (var (kind,count) in missing.Lacks)
                {
                    if (count<=0 || kind.Split('.')[0] is not ("roof" or "ridge" or "bed")) continue;
                    var code=Handwork.For(kind,missing.Kinds,plan.Style,"oak");
                    if (code is not ("slantedroofing-thatch-east-free" or "slantedroofingridge-thatch-ns-free" or FirstCot))
                        break;
                    var batch=new Dictionary<string,int> { [code]=have.GetValueOrDefault(code)+1 };
                    var (more,ready,small)=Handwork.Plan(batch,have,tool,lies:available);
                    if (more.Count==1 && more.ContainsKey(Handwork.Grass)) return (more.ToArray(),null);
                    if (more.Count==0 && (ready??small) is { } item)
                        return (Array.Empty<KeyValuePair<string,int>>(),item);
                    break;
                }
            }
            var wants=new Dictionary<string,int>();
            foreach (var (kind,count) in missing.Lacks)
            {
                string role=kind.Split('.')[0];
                string code=role=="earth" ? Handwork.Soils.FirstOrDefault(available) :
                    Handwork.For(kind,missing.Kinds,plan.Style,"oak");
                if (role=="door" && code==null)
                {
                    // Material.Kinds gives a prefix for a solid door. The grid takes
                    // six planks of one wood, never a sum of incompatible stacks.
                    var wood=have.Where(p=>p.Value>0 && Handwork.Star(p.Key,"plank-*")!=null)
                        .OrderByDescending(p=>p.Value).ThenBy(p=>p.Key,StringComparer.Ordinal)
                        .Select(p=>Handwork.Star(p.Key,"plank-*")).FirstOrDefault()
                        ?? have.Where(p=>p.Value>0).Select(p=>Handwork.Star(p.Key,Handwork.Logs))
                            .FirstOrDefault(k=>k!=null) ?? "oak";
                    code="door-solid-"+wood;
                }
                // #809. Load already allocated any matching stock before
                // reporting this shortage. Plan will deduct it once itself.
                if (code!=null) wants[code]=(wants.TryGetValue(code,out int requested)
                    ? requested : have.GetValueOrDefault(code))+count;
            }
            // #809. A firepit consumes one loose grass directly. It can be
            // allocated by Load without appearing in Lacks. Count it last
            // so a full basket can still turn eight soil and ten grass into cob.
            if (needsHearth) wants.TryAdd(Handwork.Grass,1);
            // A roof-first plan must not commit the grass to hay before
            // the walls. The wall batch can free slots for the next craft.
            var (raw,now,little)=Handwork.Plan(wants.OrderByDescending(p=>p.Key==Handwork.Cob),
                have,tool,lies:available);
            // #792. Split wood for the hearth needs an axe. Secure both parts
            // before knapping. Never strand the rest of the house on missing flint.
            if (raw.ContainsKey("firewood") && !tool(Handwork.Of("firewood")) && axeDue?.Invoke()!=true)
            {
                var axe=new Dictionary<string,int> { [Handwork.FlintAxe]=1 };
                var (parts,ready,part)=Handwork.Plan(axe,have,tool,lies:available);
                if (parts.Count==0 && (ready??part) is { } step)
                    return (Array.Empty<KeyValuePair<string,int>>(),step);
                if (parts.Count>0 && parts.Keys.All(k=>k is "flint" or "stick" && available(k)))
                    return (parts.OrderByDescending(p=>p.Key=="flint").ToArray(),null);
            }
            bool walls=wants.ContainsKey(Handwork.Cob) && Handwork.Of(Handwork.Cob) is { } cob &&
                have.GetValueOrDefault(Handwork.Grass)>=cob.From.Single(f=>f.Code==Handwork.Grass).Count;
            int Priority(string key) => walls && Handwork.Earth(key) ? 2 : key==Handwork.Grass ? 1 : 0;
            return (raw.OrderByDescending(r=>Priority(r.Key)).ToArray(),now??little);
        }
    }
}
