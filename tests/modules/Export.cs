using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VillageSample.Library
{
    // Buildings as data, for draw.py and for the plan files that the mod reads today.
    internal static class Export
    {
        internal static void Pictures(string file,Shared shared,Blocks blocks,Style[] styles,IReadOnlyDictionary<string,Module> modules,Assembler assembler,(Building B,Check C)[] buildings)
        {
            object One(Building b) => new
            {
                name=b.Name, style=b.Style.Name, group=b.Group, modules=b.Modules.Select(m=>m.M.Name).ToArray(),
                floors=b.Modules.Select(m=>new[] {m.Y,m.Ceiling}).DistinctBy(f=>f[0]).OrderBy(f=>f[0]).ToArray(),
                plan=b.Modules.Select(m=>new {y=m.Y,cells=m.M.Ground.Select(g=>new[] {g.X+m.X,g.Z+m.Z})}).GroupBy(m=>m.y).ToDictionary(g=>g.Key,g=>g.SelectMany(m=>m.cells)),
                lofts=b.Modules.Where(m=>m.M.Closed && m.M.High>4).GroupBy(m=>m.Y+4).ToDictionary(g=>g.Key,g=>g.SelectMany(m=>m.M.Ground.Select(c=>new[] {c.X+m.X,c.Z+m.Z}))),
                dug=b.Dug.Select(c=>new[] {c.X,c.Y,c.Z}).ToArray(),
                room=b.Modules.Where(m=>!m.M.Yard && m.Y==0).SelectMany(m=>m.M.Ground.Select(g=>new[] {g.X+m.X,g.Z+m.Z})).ToArray(),
                parts=b.Parts.Values.Select(p=>new object[] {p.At.X,p.At.Y,p.At.Z,p.Role,p.Side,Joined(b,p,Code(b.Style,shared.Roles[p.Role],p,blocks))}).ToArray()
            };
            // Every module by itself, also when it could not stand alone.
            var alone=modules.Values.SelectMany(m=>styles.Reverse().Where(s=>m.Styles.Contains("all") || m.Styles.Contains(s.Name)).Take(1).Select(s=>
            {
                var b=new Building {Name=m.Title,Style=s,Group=m.Category};
                foreach (var p in m.Parts.Concat(m.Below)) b.Parts[p.At]=p;
                foreach (var p in m.Ports) if (p.Closed!="" && p.Upright) foreach (var c in p.Cells) b.Parts[c]=new(c,p.Closed);
                b.Modules.Add(new(m,0,0,0));
                foreach (var p in b.Parts.Values) b.Taken[p.At]=p;
                return (m,b);
            })).ToArray();
            var used=buildings.Select(x=>x.B).Concat(alone.Select(a=>a.b)).SelectMany(b=>b.Parts.Values.SelectMany(p=>new[] {Code(b.Style,shared.Roles[p.Role],p,blocks)}.SelectMany(c=>p.Role=="fence" ? Ends.Select(e=>c.Replace("-empty-","-"+e+"-")) : new[] {c}))).Distinct().Where(blocks.Has).ToArray();
            // Seen from another corner a block has another name. The foot of a bed is a block of its own.
            used=used.SelectMany(c=>Dir.All.SelectMany(d=>Dir.All.Select(e=>c.Replace("-"+d,"-"+e))).Append(c.Replace("-ns","-we")).Append(c.Replace("-we","-ns")).Append(c))
                .SelectMany(c=>new[] {c,c.Replace("-head-","-feet-")}).Distinct().Where(blocks.Has).ToArray();
            var looks=used.ToDictionary(c=>c,blocks.Look);
            var shapes=looks.Values.Select(l=>(string)JObject.FromObject(l).SelectToken("shape.base")).Where(s=>s!=null).Distinct().ToDictionary(s=>s,blocks.Shape);
            File.WriteAllText(file,JsonConvert.SerializeObject(new {looks,shapes,buildings=buildings.Select(x=>One(x.B)),modules=alone.Select(a=>new {a.m.Name,a.m.Category,a.m.Title,a.m.High,storey=a.m.Storey,
                ports=a.m.Ports.SelectMany(p=>p.Cells.Select(c=>new object[] {c.X,c.Y,c.Z,p.Kind,p.Side})),wide=a.m.Wide,deep=a.m.Deep,building=One(a.b)})}));
        }
        // The game joins a fence to its neighbours by itself.
        static readonly string[] Ends=Enumerable.Range(0,16).Select(n=>n==0 ? "empty" : string.Concat("nesw".Where((_,i)=>(n>>i&1)==1))).ToArray();
        internal static string Joined(Building b,Put p,string code) => p.Role!="fence" ? code : code.Replace("-empty-","-"+Ends[Dir.All.Select((d,i)=>b.Taken.TryGetValue(Dir.Step(p.At,d),out var n) && n.Role is "fence" or "wall" or "stone" or "post" or "gate" ? 1<<i : 0).Sum()]+"-");
        internal static string Code(Style style,Role role,Put p,Blocks blocks) => role.Blocks.Length==0 && !style.Blocks.ContainsKey(role.Name) ? role.Name :
            style.Choices(role,p.Side=="" ? "north" : p.Side,p.Look).FirstOrDefault(blocks.Has) ?? role.Name;

        // A building as maps, one level beside the other, to see where something is.
        internal static string Levels(Building b)
        {
            var (x0,z0,x1,z1)=Check.Edge(b,0);
            var ys=b.Taken.Keys.Select(c=>c.Y).Distinct().OrderBy(y=>y).ToArray();
            char Sign(Cell c) => !b.Taken.TryGetValue(c,out var p) ? b.Dug.Contains(c) ? ',' : '.' : p.Role switch {"wall"=>'#',"stone"=>'%',"window"=>'o',"door"=>'D',"stairs"=>'S',"floor"=>'_',"ridge"=>'=',"fence"=>'+',"roof"=>"v<^>"[Array.IndexOf(Dir.All,Dir.Back(p.Side))],"valley"=>'V',"post"=>'|',_=>p.Role[0]};
            return $"from {x0},{z0}. levels {string.Join(' ',ys)}\n"+string.Join("\n",Enumerable.Range(z0,z1-z0+1).Select(z=>string.Join("  ",ys.Select(y=>new string(Enumerable.Range(x0,x1-x0+1).Select(x=>Sign(new(x,y,z))).ToArray())))));
        }

        // A plan file like small-house.json. Only for buildings that stand on the ground.
        internal static string Plan(Building b,Shared shared,IEnumerable<Put> parts)
        {
            var all=parts.ToArray();
            var taken=all.SelectMany(p=>p.Takes(shared.Roles[p.Role]).Select(c=>(c,p))).ToArray();
            var (x0,z0,x1,z1,y1)=(b.Taken.Keys.Min(c=>c.X),b.Taken.Keys.Min(c=>c.Z),b.Taken.Keys.Max(c=>c.X),b.Taken.Keys.Max(c=>c.Z),b.Taken.Keys.Max(c=>c.Y));
            var signs=new Dictionary<string,char>();
            const string letters="#oDbc><|ABCEFGHIJKLMNOPQRSTUVWXYZadefghijklmnpqrstuvwxyz0123456789+-*/=%&@!?;:,()[]{}^~";
            var maps=Enumerable.Range(0,y1+1).Select(_=>Enumerable.Range(z0,z1-z0+1).Select(_=>Enumerable.Repeat('.',x1-x0+1).ToArray()).ToArray()).ToArray();
            foreach (var (c,p) in taken)
            {
                string what=p.Side=="" ? p.Role : p.Role+" "+p.Side;
                if (!signs.TryGetValue(what,out char sign)) signs[what]=sign=signs.Count<letters.Length ? letters[signs.Count] : (char)(0x100+signs.Count-letters.Length);
                maps[c.Y][c.Z-z0][c.X-x0]=c==p.At ? sign : '"';
            }
            return JsonConvert.SerializeObject(new {name=b.Name,signs=signs.ToDictionary(s=>s.Value.ToString(),s=>s.Key),levels=maps.Select(m=>m.Select(r=>new string(r)))});
        }
    }
}
