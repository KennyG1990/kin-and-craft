using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace VillageSample
{
    // What a player has begun: who set most of it, how many blocks, and the columns that it takes with everything in between.
    // Long: a wall or a road.
    internal sealed record Lot(string Who,int Blocks,HashSet<(int X,int Z)> Cells,bool Long);

    // #911. Where players build. A house without a door or a roof looks like open land to everybody else, so this notes for each square of
    // land how many blocks players have put there. It never holds more than so many squares, and it lets go of what nobody works on any more.
    internal sealed class Lots
    {
        const int Shift=2;
        internal const int Side=1<<Shift, Most=16384; // Blocks along a square, and squares of one world.
        internal const int Enough=8; // Fewer blocks are no building.
        internal const int Widest=32; // What is wider is a wall or a road, and what lies between its parts is not part of it.
        internal const int Room=3; // Blocks around it that stay free too.
        internal const double Idle=10; // Days that its owner is there and does not build on it.

        // Day is when somebody last built there, and Own the days that they had been in the world by then.
        readonly record struct Square(ushort Blocks,ushort Who,float Day,float Own);
        readonly Dictionary<(int X,int Z,int D),Square> squares=new();
        readonly List<string> people=new(); readonly List<double> days=new();
        readonly int most;
        internal Lots(int most=Most) => this.most=most;

        internal int Count => squares.Count;
        internal int Turn {get;private set;} // Another number after each change.

        static (int,int,int) Of(int x,int z,int d) => (x>>Shift,z>>Shift,d);
        int Number(string who)
        {
            int n=people.IndexOf(who);
            if (n>=0) return n;
            people.Add(who); days.Add(0);
            return people.Count-1;
        }

        internal bool Has(int x,int z,int d) => squares.ContainsKey(Of(x,z,d));
        internal void Put(string who,int x,int z,int d,double day)
        {
            var at=Of(x,z,d); int n=Number(who);
            if (!squares.TryGetValue(at,out var s) && squares.Count>=most)
                foreach (var old in squares.OrderBy(o=>o.Value.Day).Take(Math.Max(1,most/16)).Select(o=>o.Key).ToArray()) squares.Remove(old);
            squares[at]=new((ushort)Math.Min(s.Blocks+1,ushort.MaxValue),(ushort)n,(float)day,(float)days[n]);
            Turn++;
        }
        internal void Take(string who,int x,int z,int d,double day)
        {
            var at=Of(x,z,d);
            if (!squares.TryGetValue(at,out var s)) return;
            if (s.Blocks<=1) squares.Remove(at);
            else squares[at]=people[s.Who]==who ? s with {Blocks=(ushort)(s.Blocks-1),Day=(float)day,Own=(float)days[s.Who]} : s with {Blocks=(ushort)(s.Blocks-1)};
            Turn++;
        }
        // Somebody has been in the world for so many days more. Only those who have built something count.
        internal void Here(string who,double more) { if (more>0 && people.IndexOf(who) is >=0 and var n) days[n]+=more; }

        bool Alive(Square s,double day,double year) => day-s.Day<year && days[s.Who]-s.Own<Idle;

        // Squares that touch each other, or have one between them.
        IEnumerable<List<(int X,int Z,int D)>> Together(IEnumerable<(int X,int Z,int D)> of)
        {
            var left=of.ToHashSet(); var next=new Queue<(int X,int Z,int D)>();
            while (left.Count>0)
            {
                var first=left.First(); left.Remove(first); next.Enqueue(first);
                var one=new List<(int,int,int)>();
                while (next.TryDequeue(out var s))
                {
                    one.Add(s);
                    for (int a=-2;a<=2;a++) for (int b=-2;b<=2;b++) if (left.Remove((s.X+a,s.Z+b,s.D))) next.Enqueue((s.X+a,s.Z+b,s.D));
                }
                yield return one;
            }
        }

        // What players have begun on this land. A year is the longest that anything stays without somebody who builds on it.
        internal List<Lot> Begun((int West,int North,int East,int South) land,int d,double day,double year)
        {
            const int beyond=2*Widest; // To know how wide something is that begins outside.
            var (west,north,_)=Of(land.West-beyond,land.North-beyond,d); var (east,south,_)=Of(land.East+beyond,land.South+beyond,d);
            var all=new List<Lot>();
            foreach (var lot in Together(squares.Keys.Where(s=>s.D==d && s.X>=west && s.X<=east && s.Z>=north && s.Z<=south)))
            {
                int blocks=lot.Sum(s=>squares[s].Blocks);
                if (blocks<Enough || !lot.Any(s=>Alive(squares[s],day,year))) continue;
                int wide=Math.Max(lot.Max(s=>s.X)-lot.Min(s=>s.X),lot.Max(s=>s.Z)-lot.Min(s=>s.Z))+1;
                var flat=lot.Select(s=>(s.X,s.Z)).ToArray();
                var cells=(wide*Side>Widest ? flat : Between(flat)).SelectMany(s=>from a in Enumerable.Range(0,Side) from b in Enumerable.Range(0,Side) select (X:s.X*Side+a,Z:s.Z*Side+b)).ToHashSet();
                if (cells.All(c=>c.X<land.West || c.X>land.East || c.Z<land.North || c.Z>land.South)) continue;
                all.Add(new(people[lot.GroupBy(s=>squares[s].Who).OrderByDescending(g=>g.Sum(s=>squares[s].Blocks)).ThenBy(g=>g.Key).First().Key],blocks,cells,wide*Side>Widest));
            }
            return all;
        }

        // Everything within a line around these squares.
        static IEnumerable<(int X,int Z)> Between((int X,int Z)[] of)
        {
            long Bend((int X,int Z) a,(int X,int Z) b,(int X,int Z) c) => (long)(b.X-a.X)*(c.Z-a.Z)-(long)(b.Z-a.Z)*(c.X-a.X);
            var sorted=of.OrderBy(s=>s.X).ThenBy(s=>s.Z).ToArray();
            List<(int X,int Z)> Half(IEnumerable<(int X,int Z)> way)
            {
                var line=new List<(int X,int Z)>();
                foreach (var s in way)
                {
                    while (line.Count>1 && Bend(line[^2],line[^1],s)<=0) line.RemoveAt(line.Count-1);
                    line.Add(s);
                }
                return line;
            }
            var ring=Half(sorted).SkipLast(1).Concat(Half(sorted.Reverse()).SkipLast(1)).ToArray();
            for (int x=of.Min(s=>s.X);x<=of.Max(s=>s.X);x++) for (int z=of.Min(s=>s.Z);z<=of.Max(s=>s.Z);z++)
                if (ring.Length<2 || Enumerable.Range(0,ring.Length).All(n=>Bend(ring[n],ring[(n+1)%ring.Length],(x,z))>=0)) yield return (x,z);
        }

        internal static HashSet<(int X,int Z)> Around(IEnumerable<(int X,int Z)> cells,int room=Room)
        {
            var all=new HashSet<(int X,int Z)>(cells);
            foreach (var (x,z) in all.Where(c=>!all.Contains((c.X-1,c.Z)) || !all.Contains((c.X+1,c.Z)) || !all.Contains((c.X,c.Z-1)) || !all.Contains((c.X,c.Z+1))).ToArray()) for (int a=-room;a<=room;a++) for (int b=-room;b<=room;b++) all.Add((x+a,z+b));
            return all;
        }

        // Lets go of everything that nobody works on any more.
        internal void Forget(double day,double year)
        {
            var gone=Together(squares.Keys).Where(lot=>!lot.Any(s=>Alive(squares[s],day,year))).SelectMany(lot=>lot).ToArray();
            foreach (var s in gone) squares.Remove(s);
            if (gone.Length>0) Turn++;
        }

        const byte Version=1;
        internal byte[] Save()
        {
            using var to=new MemoryStream(); using var w=new BinaryWriter(to);
            w.Write(Version);
            w.Write(people.Count);
            for (int n=0;n<people.Count;n++) { w.Write(people[n]); w.Write(days[n]); }
            w.Write(squares.Count);
            foreach (var ((x,z,d),s) in squares) { w.Write(x); w.Write(z); w.Write((short)d); w.Write(s.Blocks); w.Write(s.Who); w.Write(s.Day); w.Write(s.Own); }
            w.Flush();
            return to.ToArray();
        }
        // One that nobody can read is a new one. Players have to build a little more then before anybody notices it.
        internal static Lots Read(byte[] saved,int most=Most)
        {
            if (saved is not { Length: >0 }) return new(most);
            try
            {
                var all=new Lots(most);
                using var from=new BinaryReader(new MemoryStream(saved,false));
                if (from.ReadByte()!=Version) return new(most);
                for (int n=from.ReadInt32();n>0;n--) { all.people.Add(from.ReadString()); all.days.Add(from.ReadDouble()); }
                for (int n=from.ReadInt32();n>0;n--)
                {
                    var at=(from.ReadInt32(),from.ReadInt32(),(int)from.ReadInt16());
                    var s=new Square(from.ReadUInt16(),from.ReadUInt16(),from.ReadSingle(),from.ReadSingle());
                    if (s.Who<all.people.Count && s.Blocks>0) all.squares[at]=s;
                }
                return all;
            }
            catch (Exception e) when (e is IOException or ArgumentException or FormatException) { return new(most); }
        }
    }
}
