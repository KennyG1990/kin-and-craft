using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #278. The villages of one open world, in the order in which they began. The first keeps its records under the names from
    // when a world could only have one. At the end there is always one that nobody has founded yet.
    internal sealed partial class Villages
    {
        const string CountKey="kinandcraft:villages";
        // Between two middles when the second one begins, and how far from its border somebody is still close to a village, or a stranger to all of them.
        internal const int Apart=128, Beside=16, Strange=80;
        static readonly ConditionalWeakTable<ISaveGame,Villages> open=new();
        readonly ICoreServerAPI api; readonly ISaveGame save;
        readonly List<Membership> all=new();

        // Null while the mod rests in this world.
        internal static Villages Of(ICoreServerAPI api)
        {
            var game=api.WorldManager.SaveGame;
            if (!Settings.Here(game)) return null;
            if (open.TryGetValue(game,out var here)) return here;
            open.Add(game,here=new(api,game));
            // A shared day looks at the villagers, and they ask for their village.
            foreach (var village in here.all) village.RestoreDay();
            return here;
        }
        internal static void Retire(ICoreServerAPI api)
        {
            if (api.WorldManager?.SaveGame is { } game && open.TryGetValue(game,out var here) && ReferenceEquals(here.api.World,api.World))
            {
                here.LeaveLots();
                foreach (var village in here.all) village.RetireDay();
            }
        }

        Villages(ICoreServerAPI api,ISaveGame game)
        {
            this.api=api; save=game;
            int count=Math.Max(1,game.GetData<int>(CountKey));
            for (int n=0;n<count;n++) all.Add(new(api,game,n));
            api.Event.PlayerDeath+=(who,_)=>{ if (who.Entity is { } dead) foreach (var village in all) village.Paid(dead); }; // #370
            WatchLots();
        }

        internal IEnumerable<Membership> Founded => all.Where(v=>v.Centre!=null);
        internal bool Has(Membership village) => all.Contains(village);
        internal Membership With(string id) => string.IsNullOrEmpty(id) ? null : Founded.FirstOrDefault(v=>v.Mark==id);
        // It has a record that nobody can read. Until somebody looks into that, no other village takes its place.
        Membership Broken => all.FirstOrDefault(v=>!v.Unfounded && v.Centre==null);
        // Nobody lives in two villages.
        internal bool Elsewhere(string id,Membership here) => all.Any(v=>!ReferenceEquals(v,here) && v.LivesHere(id));
        // The one that begins next.
        internal Membership Next
        {
            get
            {
                if (all.FirstOrDefault(v=>v.Unfounded) is { } free) return free;
                all.Add(new(api,save,all.Count));
                return all[^1];
            }
        }
        // Before the record of a new one is kept, so that nobody forgets to read it.
        internal void Begins(Membership village)
        {
            int count=all.IndexOf(village)+1;
            if (count>Math.Max(1,save.GetData<int>(CountKey))) save.StoreData(CountKey,count);
        }

        static double Far(Site middle,double x,double z) => Math.Max(Math.Abs(middle.X+.5-x),Math.Abs(middle.Z+.5-z));
        // The village whose land this is, or is close to.
        internal Membership At(EntityPos at,int beside=Beside)
        {
            int x=(int)Math.Floor(at.X), z=(int)Math.Floor(at.Z);
            return Founded.FirstOrDefault(v=>v.Centre.Dimension==at.Dimension && v.Estate.Has(x,z)) ??
                Founded.Where(v=>v.Centre.Dimension==at.Dimension && v.Estate.Has(x,z,beside)).MinBy(v=>Far(v.Centre,at.X,at.Z));
        }

        // The village of a player whose houses or whose middle this is. Camps have their land claimed, and the game itself keeps it. (#295)
        internal Membership Owning(Vintagestory.API.MathTools.BlockPos at,System.Func<Membership,bool> which=null) =>
            Founded.FirstOrDefault(v=>!v.Alone && v.Centre.Dimension==at.dimension && Far(v.Centre,at.X,at.Z)<=v.Estate.Reach+Strange && which?.Invoke(v)!=false && v.Grounds(at));
        // The closest one that a player founded, when this is on its land or beside it.
        internal Membership Around(Vintagestory.API.MathTools.BlockPos at) => Founded.Where(v=>!v.Alone && v.Centre.Dimension==at.dimension && v.Estate.Has(at.X,at.Z,Beside)).MinBy(v=>Far(v.Centre,at.X,at.Z));

        // Where somebody lives, or where they came to look for a home. A stranger far from every village could begin the next one.
        internal Membership Of(Resident who)
        {
            string id=who.Read("identity");
            return all.FirstOrDefault(v=>v.LivesHere(id)) ?? all.FirstOrDefault(v=>v.Awaits(id)) ?? At(who.Pos,Strange) ?? Next;
        }

        // Whom a player means who is not talking to anybody: the village where they stand, or else the closest one that is theirs.
        internal Membership For(IPlayer who,bool founding=false)
        {
            if (founding || who?.Entity is not { } here) return Next;
            Membership Close(IEnumerable<Membership> some) => some.OrderBy(v=>v.Centre.Dimension!=here.Pos.Dimension).ThenBy(v=>Far(v.Centre,here.Pos.X,here.Pos.Z)).FirstOrDefault();
            return At(here.Pos) ?? Close(Founded.Where(v=>v.HasRank(who))) ?? Broken ?? Close(Founded) ?? Next;
        }

        internal bool Taken(string name,Membership other) => Founded.Any(v=>!ReferenceEquals(v,other) && string.Equals(v.Title,name,StringComparison.OrdinalIgnoreCase));
        bool Named(string name) => Founded.Any(v=>string.Equals(v.Title,name,StringComparison.OrdinalIgnoreCase));
        VillageTitles titles;
        // #281. One that no other village has and that suits the land. The same one again as long as nothing changes, because the player has seen it.
        internal string Name(string seed,Site at)
        {
            try { titles??=api.Assets.TryGet(new AssetLocation("kinandcraft:config/villagertowns.json"))?.ToObject<VillageTitles>() ?? new(); }
            catch (Newtonsoft.Json.JsonException e) { api.Logger.Warning("Village: config/villagertowns.json cannot be read. {0}",e.Message); titles=new(); }
            const int about=32; // A few steps further it is still the same land.
            var land=at?.Dimension==0 ? Wilds.Land(Looks(),at.X/about*about+about/2,at.Z/about*about+about/2) : null;
            return Enumerable.Range(0,200).Select(n=>titles.Name(n==0 ? seed : seed+"/"+n,land)).FirstOrDefault(name=>!Named(name)) ?? TalkReplies.Name(seed);
        }

        // Why no village can begin here, or null.
        internal string Refuses(IPlayer who,Site middle,string name)
        {
            if (Broken!=null) return Membership.Unread;
            if (Named(name)) return $"There is a village with the name {name} already.";
            var close=Founded.Where(v=>v.Centre.Dimension==middle.Dimension && (Far(v.Centre,middle.X+.5,middle.Z+.5)<Apart || v.Estate.Has(middle.X,middle.Z,Apart/2))).Select(v=>v.Title).FirstOrDefault();
            if (close!=null) return $"This is too close to {close}. The middles of two villages are at least {Apart} blocks apart.";
            if (Founded.Count()>=Settings.Now.MostVillages) return Settings.Now.MostVillages==1 ? "This server allows only one village." : $"This server allows no more than {Settings.Now.MostVillages} villages.";
            return !who.HasPrivilege(Privilege.controlserver) && Founded.Any(v=>v.Begun==who.PlayerUID) ? "You have a village already." : null;
        }

        // Everybody who lives in some village, and who waits to be hired.
        internal int People => Founded.Sum(v=>v.Folk);
    }

    public partial class Resident
    {
        // The village that this is about for them. Null while the mod rests in this world.
        internal Membership OurVillage => Api is ICoreServerAPI server ? Villages.Of(server)?.Of(this) : null;
    }
}
