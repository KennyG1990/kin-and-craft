using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace VillageSample.Library
{
    // #540. The land around communities of a test server, as it wrote it down (/host land), and the line that Ringwork finds there. Ringworks.Lands reads the same files.
    internal sealed class RealLand
    {
        internal string Name; internal (int X,int Y,int Z) Middle; internal (int X,int Z)[] Keep;
        internal Land Land; // For whoever wants to get in. Trunks and houses are pillars that nobody gets onto.
        internal Ringwork Line; internal string Why;
        int span; int?[,] level,beneath; int[,] under,loam; bool[,] tree,mine,wild; string[,] top;

        bool Has(int x,int z) => Math.Abs(x-Middle.X)<=span && Math.Abs(z-Middle.Z)<=span;
        T Of<T>(T[,] of,int x,int z) => of[x-Middle.X+span,z-Middle.Z+span];
        // Where somebody can build, under the crowns of trees too. The mod asks the same way.
        internal int? Level(int x,int z) => Has(x,z) && !Of(mine,x,z) && (Of(level,x,z) ?? Of(beneath,x,z)) is { } y && Math.Abs(y-Middle.Y)<=18 ? y : null;
        internal bool Tight(int x,int z) => Has(x,z) && (Of(mine,x,z) || Of(level,x,z)==null);
        internal int Loam(int x,int z) => Has(x,z) ? Of(loam,x,z) : 0;
        internal bool Wild(int x,int z) => Has(x,z) && Of(wild,x,z);
        internal (int Stand,int Water)? Ground(int x,int z) => Level(x,z) is { } y ? (y,0) : null;

        internal static IEnumerable<RealLand> Read(IEnumerable<string> files)
        {
            var seen=new HashSet<string>();
            foreach (string file in files.OrderBy(f=>f))
                foreach (var l in JsonDocument.Parse(File.ReadAllText(file)).RootElement.EnumerateArray())
                {
                    int span=l.GetProperty("Wide").GetInt32(), size=2*span+1; var c=l.GetProperty("Centre"); var rows=l.GetProperty("Rows");
                    var r=new RealLand {Name=l.GetProperty("Name").GetString(),Middle=(c[0].GetInt32(),c[1].GetInt32(),c[2].GetInt32()),span=span,level=new int?[size,size],beneath=new int?[size,size],under=new int[size,size],loam=new int[size,size],
                        tree=new bool[size,size],mine=new bool[size,size],wild=new bool[size,size],top=new string[size,size],Keep=l.GetProperty("Keep").EnumerateArray().Select(k=>(k[0].GetInt32(),k[1].GetInt32())).ToArray()};
                    if (!seen.Add(r.Name+r.Keep.Length)) continue; // Two files tell of the same day.
                    for (int z=0;z<size;z++) for (int x=0;x<size;x++)
                    {
                        var a=rows[z][x]; bool old=a.GetArrayLength()<8;
                        r.level[x,z]=a[0].ValueKind==JsonValueKind.Null ? null : a[0].GetInt32(); r.loam[x,z]=a[1].GetInt32(); r.under[x,z]=a[2].GetInt32(); r.tree[x,z]=a[3].GetInt32()==1; r.top[x,z]=a[4].GetString() ?? ""; r.mine[x,z]=a[5].GetInt32()==1;
                        r.beneath[x,z]=old ? r.top[x,z].StartsWith("leaves") && !r.tree[x,z] ? r.under[x,z] : null : a[6].ValueKind==JsonValueKind.Null ? null : a[6].GetInt32();
                        r.wild[x,z]=old ? r.top[x,z]=="water" || r.tree[x,z] : a[7].GetInt32()==1;
                    }
                    r.Land=new(r.Name,r.Top,(_,_)=>4,(x,z)=>r.Has(x,z) && r.Of(r.top,x,z)=="water" ? r.Of(r.under,x,z)-1 : -999);
                    r.Line=Ringwork.Find((r.Middle.X,r.Middle.Z),r.Keep,r.Level,(x,z)=>r.Has(x,z) ? r.Of(r.loam,x,z) : 0,58,null,out r.Why,r.Tight,r.Wild);
                    yield return r;
                }
        }
        // The highest block that somebody stands on. Nobody wrote down how deep the water is.
        int Top(int x,int z) => !Has(x,z) ? Middle.Y-1 : Of(level,x,z) is { } y ? y-1 : Of(top,x,z)=="water" ? Of(under,x,z)-4 : Of(top,x,z).StartsWith("leaves") && !Of(tree,x,z) ? Of(under,x,z)-1 : Middle.Y+40;

        // The same land for a picture, without pillars. What stands there is as high as the ground beside it, and the trunks come extra.
        internal Land Shown => new(Name,(x,z)=>Top(x,z) is var y && y<Middle.Y+40 ? y : Enumerable.Range(1,9).SelectMany(far=>new[] {(x+far,z),(x-far,z),(x,z+far),(x,z-far)}).Select(c=>Top(c.Item1,c.Item2)).Where(t=>t<Middle.Y+40).DefaultIfEmpty(Middle.Y-1).First(),(_,_)=>4,(x,z)=>Has(x,z) && Of(top,x,z)=="water" ? Of(under,x,z)-1 : -999);
        internal bool Trunk(int x,int z) => Has(x,z) && Of(tree,x,z);

        // How the line runs: straight pieces and slanting ones, and what is narrow there.
        internal string Shape()
        {
            var line=Line.Line; int many=line.Length; var ways=Enumerable.Range(0,many).Select(n=>(line[(n+1)%many].X-line[n].X,line[(n+1)%many].Z-line[n].Z)).ToArray();
            int first=Enumerable.Range(0,many).First(n=>ways[n]!=ways[(n+many-1)%many]); var runs=new List<string>();
            for (int n=0;n<many;) { int k=n; while (k<many && ways[(first+k)%many]==ways[(first+n)%many]) k++; var w=ways[(first+n)%many]; int thin=Enumerable.Range(n,k-n).Count(i=>Line.Narrow.Contains(line[(first+i)%many])); runs.Add($"{(w.Item1!=0 && w.Item2!=0 ? "/" : "")}{k-n}{(thin>0 ? $"({thin})" : "")}"); n=k; }
            return string.Join(" ",runs);
        }
    }
}
