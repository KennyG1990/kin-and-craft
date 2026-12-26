using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace VillageSample
{
    // One line of config/villagerrooms.json. Least and most count what is in a room.
    internal sealed class RoomKind
    {
        [JsonProperty("name")] internal string Name;
        [JsonProperty("group")] internal string Group;
        [JsonProperty("least")] internal Dictionary<string,int> Least=new();
        [JsonProperty("most")] internal Dictionary<string,int> Most=new();
    }

    // What the shape of a room does not tell: whose beds these are, and what lies in the chests and hangs on the racks.
    internal sealed record RoomLife(System.Func<Cell,bool> Child=null,int Children=0,int Wood=0,int Material=0,int Weapons=0);

    // What a kind of room would still need here. Have is too little, or too much when Over.
    internal sealed record Lack(string What,int Have,int Need,bool Over)
    {
        internal int Gap => Math.Abs(Need-Have);
    }

    // #215. What makes a room that room.
    internal sealed class RoomKinds
    {
        sealed class File
        {
            [JsonProperty("things")] internal Dictionary<string,string[]> Things=new();
            [JsonProperty("places")] internal string[] Places=Array.Empty<string>();
            [JsonProperty("groups")] internal Dictionary<string,string[]> Groups=new();
            [JsonProperty("rooms")] internal RoomKind[] Rooms=Array.Empty<RoomKind>();
            [JsonProperty("named")] internal string[] Named=Array.Empty<string>();
        }
        static readonly string[] measures={"floor","doors","outside","side","narrow","high","sun","cool","pairs","childbeds","grownbeds","children","wood","material","arms","casks","rooms","stairs","up","furniture","walls","roof"};
        readonly File file; readonly ConcurrentDictionary<string,string> known=new(); // The village also asks beside the game.

        internal RoomKinds(string json)
        {
            file=JsonConvert.DeserializeObject<File>(json);
            foreach (var kind in file.Rooms)
            {
                kind.Least.TryAdd("walls",1); kind.Least.TryAdd("roof",1);
                foreach (string what in kind.Least.Keys.Concat(kind.Most.Keys))
                    if (!measures.Contains(what) && !file.Things.ContainsKey(what) && !file.Groups.ContainsKey(what)) throw new FormatException($"The room {kind.Name} needs {what}, but nothing is called that.");
            }
            foreach (var (group,names) in file.Groups) foreach (string name in names) if (!file.Things.ContainsKey(name)) throw new FormatException($"The group {group} has {name}, but nothing is called that.");
        }

        internal IReadOnlyList<RoomKind> All => file.Rooms;
        internal IReadOnlyDictionary<string,string[]> Things => file.Things;
        internal IReadOnlyDictionary<string,string[]> Groups => file.Groups;
        // Whether something is enough to make a room out of a roof or a fence.
        internal bool Place(string name) => name!=null && file.Places.Contains(name);
        // Everything that a player can call a room.
        internal IEnumerable<string> Names => file.Rooms.Select(r=>r.Name).Concat(file.Named).Distinct();
        internal string Group(string kind) => file.Rooms.FirstOrDefault(r=>r.Name==kind)?.Group ?? "community";

        // What a block is, or null when it does not matter for rooms. The code comes without its domain.
        internal string Name(string code)
        {
            if (code==null) return null;
            if (!known.TryGetValue(code,out string name))
                known[code]=name=file.Things.Where(t=>t.Value.Any(p=>Regex.IsMatch(code,"^"+Regex.Escape(p).Replace("\\*",".*")+"$"))).Select(t=>t.Key).FirstOrDefault();
            return name;
        }

        internal Dictionary<string,int> Facts(BuildingShape b,int n,RoomLife life=null)
        {
            life??=new(); var room=b.Rooms[n]; int doors=b.Doors(n);
            var facts=measures.ToDictionary(m=>m,_=>0);
            foreach (string thing in file.Things.Keys) facts[thing]=0;
            foreach (var (name,_) in room.Things) facts[name]++;
            foreach (var (group,names) in file.Groups) facts[group]=names.Sum(name=>facts[name]);
            var (x,z)=room.Size;
            var beds=room.Things.Where(t=>t.Name=="bed").Select(t=>t.At).ToList();
            facts["floor"]=room.Floor.Count; facts["doors"]=doors; facts["outside"]=b.Outside(n); facts["side"]=Math.Max(Math.Max(x,z),room.High); facts["narrow"]=Math.Min(x,z); facts["high"]=room.High;
            facts["sun"]=room.Lit*100/room.Floor.Count; facts["cool"]=room.Cool*100/Math.Max(1,room.Cool+room.Warm);
            facts["childbeds"]=life.Child==null ? 0 : beds.Count(life.Child); facts["grownbeds"]=beds.Count-facts["childbeds"];
            facts["children"]=life.Children; facts["wood"]=life.Wood; facts["material"]=life.Material;
            facts["arms"]=facts["stand"]+life.Weapons; facts["casks"]=facts["barrel"]*100/Math.Max(1,facts["storage"]); facts["rooms"]=b.Rooms.Count(r=>r.Cover is Cover.Closed or Cover.Roofless); facts["up"]=room.Floor.Min(f=>f.Y)-b.Rooms.Min(r=>r.Floor.Min(f=>f.Y)); facts["stairs"]=b.Stairs(n);
            facts["furniture"]=room.Things.Count(t=>!file.Groups["ornament"].Contains(t.Name) && t.Name!="soil");
            facts["walls"]=room.Cover is Cover.Closed or Cover.Roofless ? 1 : 0; facts["roof"]=room.Cover is Cover.Closed or Cover.Shelter ? 1 : 0;
            while (beds.Count>0) // Two beds beside each other are for a couple.
            {
                var bed=beds[0]; beds.RemoveAt(0);
                int other=beds.FindIndex(b=>b.Y==bed.Y && Math.Abs(b.X-bed.X)+Math.Abs(b.Z-bed.Z)==1);
                if (other>=0) { facts["pairs"]++; beds.RemoveAt(other); }
            }
            return facts;
        }

        internal static IEnumerable<Lack> Lacks(RoomKind kind,IReadOnlyDictionary<string,int> facts) =>
            kind.Least.Where(n=>facts[n.Key]<n.Value).Select(n=>new Lack(n.Key,facts[n.Key],n.Value,false)).Concat(
            kind.Most.Where(n=>facts[n.Key]>n.Value).Select(n=>new Lack(n.Key,facts[n.Key],n.Value,true)));

        // Everything that this room is, with its main use first. A room whose roof is missing is still what it is going to be.
        internal string[] Of(BuildingShape b,int n,RoomLife life=null)
        {
            var facts=Facts(b,n,life);
            string[] Fits() => file.Rooms.Where(k=>!Lacks(k,facts).Any()).Select(k=>k.Name).Distinct().ToArray();
            var kinds=Fits();
            if (kinds.Length==0 && b.Rooms[n].Cover==Cover.Roofless) { facts["roof"]=1; facts["sun"]=0; kinds=Fits(); }
            return kinds;
        }

        // What this room still needs to become that kind of room. With several ways, the shortest one.
        internal Lack[] Missing(string kind,BuildingShape b,int n,RoomLife life=null)
        {
            var facts=Facts(b,n,life);
            return file.Rooms.Where(k=>k.Name==kind).Select(k=>Lacks(k,facts).ToArray()).OrderBy(l=>l.Sum(n=>n.Gap)).FirstOrDefault() ?? Array.Empty<Lack>();
        }

        // What it could become with one or two more things, closest first.
        internal IEnumerable<(string Kind,Lack[] Lacks)> Nearly(BuildingShape b,int n,RoomLife life=null)
        {
            var now=Of(b,n,life); var facts=Facts(b,n,life);
            return file.Rooms.Where(k=>!now.Contains(k.Name)).Select(k=>(k.Name,Lacks:Lacks(k,facts).ToArray()))
                .Where(k=>k.Lacks.All(l=>!l.Over && !measures.Contains(l.What)) && k.Lacks.Sum(l=>l.Gap)<=2 && file.Rooms.First(r=>r.Name==k.Name).Least.Any(n=>!measures.Contains(n.Key) && facts[n.Key]>0))
                .OrderBy(k=>k.Lacks.Sum(l=>l.Gap)).DistinctBy(k=>k.Name);
        }
    }
}
