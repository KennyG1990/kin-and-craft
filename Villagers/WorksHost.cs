using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        internal Building[] Open(Register v) => Works.InOrder(v?.Buildings,()=>Members(v).Any(g=>!Indoors(g.Terms.Bed) && !Unsure(g.Terms.Bed)),
            // What a player asked for only waits for wood anyway when no tree is left. Otherwise nothing goes before it (#892).
            b=>Nearly(b) && (!v.Buildings.Any(o=>o.Asked && !o.Done && !o.Quit) || Felled(v)));

        // #910. Whether a house lacks only its last few parts, such as the door. They count that now and then.
        readonly Dictionary<string,(long Until,bool Yes)> nearly=new();
        bool Nearly(Building b)
        {
            if (!Works.Home(b) || b.Was!=null) return false;
            long now=api.World.ElapsedMilliseconds;
            if (nearly.TryGetValue(b.Id,out var known) && now<known.Until) return known.Yes;
            var plan=Standing(b); bool yes=InSight(plan,b.At.Dimension) && Resident.Missing(api.World,b,plan).Length is >0 and <=Works.Last;
            nearly[b.Id]=(now+10000,yes);
            return yes;
        }

        // What this builder goes on with. Where nothing is there for the first of theirs it is the next one.
        internal Building Own(Register v,Resident who)
        {
            string id=who.Read("identity"); var mine=Open(v).Where(b=>b.Person==id).ToArray();
            if (mine.Length<2 || Trunk is not { } trunk || Rights(v) is not { } owner || ChestAt(trunk,owner) is not { } chest) return mine.FirstOrDefault();
            return mine.FirstOrDefault(b=>Standing(b) is var plan && (Resident.Missing(api.World,b,plan).Length==0 || who.Needing(b,plan,chest) is { } load && (load.Goods.Count>0 || load.Lacks.Count==0))) ?? mine[0];
        }

        // How many parts a building lacks, and since when that is so.
        readonly Dictionary<string,(int Left,double Since,double Next)> still=new();
        // So many parts are missing, and for a day and a half nobody has got any further with it. Else null. What only waits for its turn is not stuck.
        int? Halted(Register v,Building b)
        {
            bool known=still.TryGetValue(b.Id,out var s);
            if (known && Hour<s.Next && s.Next-Hour<1) return null;
            // #841. Land that is out of sight looks like air. Nobody works there then, and nobody is stuck: the time begins again when they are back.
            if (!InSight(Standing(b),b.At.Dimension)) { still.Remove(b.Id); return null; }
            int left=Resident.Missing(api.World,b,Standing(b)).Length; bool waits=Open(v) is { Length: >1 } open && open[0].Id!=b.Id;
            still[b.Id]=s=(left,known && left==s.Left && Hour>=s.Since && !waits ? s.Since : Hour,Hour+.25);
            if (Hour-s.Since<Day*1.5) return null;
            still.Remove(b.Id);
            return left;
        }
        bool InSight(Plan plan,int dimension) { var at=new BlockPos(dimension); return plan.Pieces.All(p=>api.World.BlockAccessor.GetChunkAtBlockPos(at.Set(p.At.X,p.At.Y,p.At.Z))!=null); }
        // Nothing stays of what is finished or given up. A piece of the wall that is mended later begins anew.
        void Forget(Building[] open)
        {
            foreach (string id in still.Keys.Concat(shutOut.Keys).Concat(meant.Keys).Concat(nearly.Keys).Distinct().Where(id=>open.All(b=>b.Id!=id)).ToArray()) { still.Remove(id); shutOut.Remove(id); meant.Remove(id); nearly.Remove(id); }
        }

        // #608. Stones and clay that lie around the village. Clay counts only where somebody can dig it up.
        (long Until,Dictionary<string,int> All) loose;
        Dictionary<string,int> Loose(Register v)
        {
            long now=api.World.ElapsedMilliseconds;
            if (loose.All!=null && now<loose.Until) return loose.All;
            var land=Look(v); var all=land.Much.Where(m=>Stony(m.Key)).ToDictionary(m=>m.Key,m=>m.Value); HashSet<(int X,int Z)> spoken=null;
            foreach (string clay in all.Keys.Where(Handwork.Clays.Contains).ToArray())
            {
                var high=land.High[clay]; int count=0; spoken??=Spoken(v);
                for (int x=0;x<=2*Wide;x++) for (int z=0;z<=2*Wide;z++)
                    if (high[x,z]!=0 && new BlockPos(v.Centre.X-Wide+x,high[x,z],v.Centre.Z-Wide+z,v.Centre.Dimension) is var at && !spoken.Contains((at.X,at.Z)) && Resident.Diggable(api.World.BlockAccessor,at,b=>Gives(b).Find)) count++;
                all[clay]=count;
            }
            loose=(now+20000,all);
            return all;
        }
        // These, and what is in the chests where they put what they find.
        Dictionary<string,int> Rubble(Register v)
        {
            var all=Loose(v).Where(m=>!Barren(m.Key)).ToDictionary(m=>m.Key,m=>m.Value);
            if (Rights(v) is { } owner)
                foreach (var good in Piles.Append(Trunk).Where(p=>p!=null).Distinct().Select(p=>ChestAt(p,owner)).Where(c=>c!=null).SelectMany(Resident.Contents))
                    if (good.Code!=null && Codes.Short(good.Code) is var code && Stony(code)) all[code]=all.GetValueOrDefault(code)+good.Count;
            return all;
        }
        // What of it no other building that they are at still needs.
        Dictionary<string,int> Untold(Register v,string id=null)
        {
            var all=Rubble(v);
            foreach (var b in Open(v).Where(b=>b.Id!=id && b.Used?.Values.Any(u=>u!=null && Handwork.Rock(u)!=null)==true))
                foreach (var part in Resident.Missing(api.World,b,Standing(b)).GroupBy(p=>b.Used.GetValueOrDefault(p.Kind) ?? b.Used.GetValueOrDefault(p.Role) ?? "").Where(g=>g.Key!=""))
                    if (Handwork.Rock(part.Key) is { } rock)
                    {
                        int rounds=(part.Count()+1)/2; string clay=Handwork.Clays.OrderByDescending(c=>all.GetValueOrDefault(c)).First();
                        foreach (var (code,count) in new[] {("stone-"+rock,8*rounds),(clay,rounds)}) all[code]=Math.Max(0,all.GetValueOrDefault(code)-count);
                    }
            return all;
        }
        static bool Stony(string code) => code.StartsWith("stone-",StringComparison.Ordinal) || Handwork.Clays.Contains(code);
        // What the parts on the ground are made of from the beginning.
        Dictionary<string,string> Footing(Register v,Building b) => b.Pattern!=null ? Masonry.Needed(Standing(b),Untold(v,b.Id)) ?? new() : Masonry.Used(Standing(b),Members(v).Any(g=>!Indoors(g.Terms.Bed) && !Unsure(g.Terms.Bed)),()=>Untold(v,b.Id));

        // Raw goods in the chest of the builders that somebody is going to make parts of, for each building, as of the last look.
        readonly Dictionary<string,(Dictionary<string,int> Goods,double At)> meant=new();
        // What of the goods in that chest is there for this building.
        internal IReadOnlyDictionary<string,int> Left(Building house,IReadOnlyDictionary<string,int> lies,Resident who,Func<Building,Plan,IReadOnlyDictionary<string,int>,Load> load)
        {
            if (Read() is not { } v || Open(v) is var open && (open.Length<2 || open[0].Id==house.Id || open.All(b=>b.Id!=house.Id))) return lies;
            foreach (var first in open.TakeWhile(b=>b.Id!=house.Id))
            {
                var plan=Standing(first); bool gathers=first.Land;
                var theirs=meant.TryGetValue(first.Id,out var m) && Hour>=m.At && Hour-m.At<1 ? m.Goods : null;
                lies=Works.Rest(lies,load(first,plan,lies),c=>gathers && who.Makes(c,plan.Style),theirs);
            }
            return lies;
        }
    }
}
