using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace VillageSample
{
    // What the page with the map of the land asks for, and what it gets. Ground and Rest say what the window knows already.
    internal sealed record LandAsk(string Of=null,string What=null,string Kind=null,int[] Box=null,int Id=0,string Text=null,int Ground=0,int Rest=0);
    // Something that stands, is being built or is planned. Rows are its blocks as x, z and how long each row is.
    internal sealed record LandPlace(string Plan,string State,int[] Rows)
    {
        internal IEnumerable<(int X,int Z)> Cells { get { for (int n=0;n+2<Rows.Length;n+=3) for (int x=0;x<Rows[n+2];x++) yield return (Rows[n]+x,Rows[n+1]); } }
    }
    internal sealed record LandPerson(string Name,string Trade,int X,int Z);
    // A shared chest that somebody clicked on. Set: the kind that a player has given it, or nothing when the villagers decide.
    internal sealed record LandChest(int X,int Y,int Z,string Leads,string Set,Dictionary<string,int> Kinds,int Empty);
    // Around: x and z of each plot of ground that is new, and its number. Without Plots nothing but the ground and the people is new.
    internal sealed record LandReply(string Id,string Name,int X,int Y,int Z,int[] Around,byte[] Ground,bool More,LandPerson[] People,int Rest,int[] Plots=null,int Due=0,LandPlace[] Places=null,Zone[] Zones=null,bool Draws=false,string Problem=null,
        int Price=0,int Bought=0,bool Buys=false,LandChest[] Goods=null,bool Sorts=false);

    // What the ground looks like from above.
    internal enum GroundLook : byte { Unknown, Grass, Soil, Sand, Gravel, Rock, Snow, Forest, Water, Deep, Field, Path, Timber, Masonry, Roof, Ice, Other }

    // What the window knows about the land, and which part of it lies on the paper. X and Z are the block in the middle of the paper, and Scale is how wide a block is there.
    internal sealed class LandView
    {
        internal const int PlotBytes=Estate.Size*Estate.Size*2, Around=16; // For each block what lies on top and how high. Around: so far one can look past the border.
        internal const double Nearest=28, Farthest=.6;
        internal string Id { get; private set; } internal string Name { get; private set; }
        internal Site Middle { get; private set; } internal Estate Estate { get; private set; } internal int Due { get; private set; }
        internal LandPlace[] Places { get; private set; }=Array.Empty<LandPlace>(); internal LandPerson[] People { get; private set; }=Array.Empty<LandPerson>();
        internal Zones Zones { get; private set; }=Zones.None;
        internal bool Inside { get; private set; } internal bool Draws { get; private set; } internal bool More { get; private set; } // Inside: they may see who lives here and what is planned.
        internal int Price { get; private set; } internal int Bought { get; private set; } internal bool Buys { get; private set; } // What the next plot costs, how many they have bought, and whether this player may.
        internal string Problem;
        internal bool Sorts { get; private set; } // They may say what a chest is for.
        internal LandChest[] Goods { get; private set; }=Array.Empty<LandChest>(); // What lies in the shared chests of the building that they clicked on.
        internal int GroundAt { get; private set; } internal int Rest { get; private set; } internal int Turn { get; private set; } // Turn goes on with everything but the people.
        readonly Dictionary<(int X,int Z),byte[]> ground=new();
        readonly Dictionary<(int X,int Z),LandPlace> over=new();
        internal IReadOnlyDictionary<(int X,int Z),byte[]> Ground => ground;

        internal LandAsk Next(string what=null,string kind=null,int[] box=null,int id=0,string text=null) => new(Id,what,kind,box,id,text,GroundAt,Rest);

        internal void Take(LandReply r)
        {
            if (r==null) return;
            if (r.Id==null) { Forget(); Problem=r.Problem; Turn++; return; }
            if (r.Id!=Id) { Forget(); Id=r.Id; }
            (Name,Middle,More,Inside)=(r.Name,new(r.X,r.Y,r.Z,0),r.More,r.People!=null); People=r.People ?? Array.Empty<LandPerson>();
            if (r.Around is { Length: >0 } around && r.Ground!=null)
            {
                using var from=new DeflateStream(new MemoryStream(r.Ground),CompressionMode.Decompress);
                for (int n=0;n+2<around.Length;n+=3)
                {
                    var look=new byte[PlotBytes];
                    if (from.ReadAtLeast(look,PlotBytes,false)<PlotBytes) break; // The rest comes with the next answer.
                    ground[(around[n],around[n+1])]=look; GroundAt=Math.Max(GroundAt,around[n+2]);
                }
                Turn++;
            }
            if (r.Problem!=null) Problem=r.Problem;
            if (r.Goods!=null) Goods=r.Goods;
            if (r.Plots==null) return;
            bool first=Estate==null;
            (Estate,Due,Places,Zones,Draws,Rest)=(Estate.Read(Middle,r.Plots),r.Due,r.Places ?? Array.Empty<LandPlace>(),new((r.Zones ?? Array.Empty<Zone>()).Where(z=>z?.Rows!=null)),r.Draws,r.Rest);
            (Price,Bought,Buys,Sorts)=(r.Price,r.Bought,r.Buys,r.Sorts);
            over.Clear(); foreach (var p in Places) foreach (var c in p.Cells) if (!over.TryGetValue(c,out var there) || there.State=="planned") over[c]=p;
            if (first) Scale=0; // The paper shows all of it at first.
            Turn++;
        }
        internal void NoGoods() => Goods=Array.Empty<LandChest>();
        void Forget()
        {
            NoGoods();
            ground.Clear(); over.Clear(); (Id,Name,Estate,Places,People,Zones,Draws,More,Problem,GroundAt,Rest,Due)=(null,null,null,Array.Empty<LandPlace>(),Array.Empty<LandPerson>(),Zones.None,false,false,null,0,0,0);
        }

        internal (GroundLook Look,int Y)? At(int x,int z)
        {
            if (!ground.TryGetValue(Estate.Plot(x,z),out var look)) return null;
            int n=((z&15)*Estate.Size+(x&15))*2;
            return look[n]==0 ? null : ((GroundLook)look[n],look[n+1]-128+Middle.Y);
        }
        internal LandPlace Place(int x,int z) => over.GetValueOrDefault((x,z));

        // ---- The part of it on the paper
        internal double X { get; private set; } internal double Z { get; private set; } internal double Scale { get; private set; }
        internal bool Shown => Scale>0;
        internal (double X,double Z) Block(double px,double py,double wide,double high) => (X+(px-wide/2)/Scale,Z+(py-high/2)/Scale);
        internal (double X,double Y) Paper(double x,double z,double wide,double high) => ((x-X)*Scale+wide/2,(z-Z)*Scale+high/2);
        internal void Fit(double wide,double high)
        {
            var (west,north,east,south)=Estate.Edge;
            (X,Z)=((west+east+1)/2d,(north+south+1)/2d);
            Scale=Math.Clamp(Math.Min(wide/(east-west+1+Around),high/(south-north+1+Around)),Farthest,Nearest);
        }
        internal void Whole() => Scale=0; // The paper shows all of it again.
        // What lies below the mouse stays there.
        internal void Zoom(double by,double px,double py,double wide,double high)
        {
            var (x,z)=Block(px,py,wide,high);
            Scale=Math.Clamp(Scale*by,Farthest,Nearest);
            Grab(x,z,px,py,wide,high);
        }
        // Puts a place of the land below a point of the paper. They cannot lose the land out of sight.
        internal void Grab(double x,double z,double px,double py,double wide,double high)
        {
            var (west,north,east,south)=Estate.Edge;
            (X,Z)=(Math.Clamp(x-(px-wide/2)/Scale,west-Around,east+1+Around),Math.Clamp(z-(py-high/2)/Scale,north-Around,south+1+Around));
        }
        internal void Go(double x,double z,double scale) { Scale=Math.Clamp(scale,Farthest,Nearest); Grab(x,z,0,0,0,0); }

        // The outline of some blocks, as lines from x and z to x and z. What lies in one line is one of them.
        internal static List<(int X,int Z,int ToX,int ToZ)> Rim(IEnumerable<(int X,int Z)> of)
        {
            var all=of.ToHashSet(); var rim=new List<(int,int,int,int)>();
            void Lines(IEnumerable<(int Row,int At)> edges,Func<int,int,int,(int,int,int,int)> line)
            {
                foreach (var row in edges.GroupBy(e=>e.Row))
                {
                    int from=0,to=int.MinValue;
                    foreach (int at in row.Select(e=>e.At).OrderBy(a=>a))
                    {
                        if (at!=to) { if (to!=int.MinValue) rim.Add(line(row.Key,from,to)); from=at; }
                        to=at+1;
                    }
                    if (to!=int.MinValue) rim.Add(line(row.Key,from,to));
                }
            }
            Lines(all.Where(c=>!all.Contains((c.X,c.Z-1))).Select(c=>(c.Z,c.X)),(z,a,b)=>(a,z,b,z));
            Lines(all.Where(c=>!all.Contains((c.X,c.Z+1))).Select(c=>(c.Z+1,c.X)),(z,a,b)=>(a,z,b,z));
            Lines(all.Where(c=>!all.Contains((c.X-1,c.Z))).Select(c=>(c.X,c.Z)),(x,a,b)=>(x,a,x,b));
            Lines(all.Where(c=>!all.Contains((c.X+1,c.Z))).Select(c=>(c.X+1,c.Z)),(x,a,b)=>(x,a,x,b));
            return rim;
        }
    }
}
