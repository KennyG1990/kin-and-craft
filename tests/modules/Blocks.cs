using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace VillageSample.Library
{
    // The blocks of the installed game, read from its own files. No game is started.
    internal sealed class Blocks
    {
        internal sealed record Info(string Code,bool Burns,bool Cool,HashSet<string> Solid,int Light);
        readonly Dictionary<string,(JObject File,(string Name,string Value)[] State)> all=new(StringComparer.Ordinal);
        readonly string assets, own; // Own: the blocks of this mod (#627).
        readonly Dictionary<string,Info> known=new();
        internal int Count => all.Count;
        internal string[] Names => all.Keys.ToArray();

        internal Blocks(string game,string own=null)
        {
            assets=Path.Combine(game,"assets"); this.own=own;
            string[] Property(string path)
            {
                var file=new[] {"survival","game"}.Select(d=>Path.Combine(assets,d,"worldproperties",path+".json")).FirstOrDefault(File.Exists);
                return file==null ? Array.Empty<string>() : Read(file)["variants"].Select(v=>(string)Of((JObject)v,"code")).ToArray();
            }
            foreach (var file in Directory.EnumerateFiles(Path.Combine(assets,"survival","blocktypes"),"*.json",SearchOption.AllDirectories).Concat(own==null ? Array.Empty<string>() : Directory.GetFiles(Path.Combine(own,"blocktypes"),"*.json")))
            {
                var type=Read(file);
                if ((bool?)Of(type,"enabled")==false) continue; // Such as the workbench, which only has a file.
                IEnumerable<(string,string)[]> states=new[] {Array.Empty<(string,string)>()};
                foreach (var group in (JArray)Of(type,"variantgroups") ?? new JArray())
                {
                    var g=(JObject)group;
                    string from=(string)Of(g,"loadFromProperties");
                    var here=(Of(g,"states")?.Select(s=>(string)s) ?? Array.Empty<string>()).Concat(from==null ? Array.Empty<string>() : Property(from))
                        .Concat(Of(g,"loadFromPropertiesCombine")?.SelectMany(p=>Property((string)p)) ?? Array.Empty<string>()).ToArray();
                    var before=states; string name=(string)Of(g,"code") ?? from?.Split('/')[^1] ?? "";
                    states=((string)Of(g,"combine")=="add" ? before.Concat(here.Select(h=>new[] {(name,h)})) : before.SelectMany(b=>here.Select(h=>b.Append((name,h)).ToArray()))).ToArray();
                }
                var (allow,skip)=(List(type,"allowedVariants"),List(type,"skipVariants"));
                foreach (var state in states)
                {
                    string code=string.Join('-',state.Select(s=>s.Item2).Prepend((string)Of(type,"code")));
                    if ((allow.Length==0 || allow.Any(a=>Like(code,a))) && !skip.Any(s=>Like(code,s))) all.TryAdd(own!=null && file.StartsWith(own,StringComparison.Ordinal) ? "kinandcraft:"+code : code,(type,state));
                }
            }
        }

        static JObject Read(string file)
        {
            using var reader=new Newtonsoft.Json.JsonTextReader(new StreamReader(file));
            return JObject.Load(reader);
        }
        static JToken Of(JObject o,string name) => o.GetValue(name,StringComparison.OrdinalIgnoreCase);
        static string[] List(JObject o,string name) => Of(o,name)?.Select(v=>(string)v).ToArray() ?? Array.Empty<string>();
        static bool Like(string code,string pattern) => pattern.StartsWith('@') ? Regex.IsMatch(code,"^("+pattern[1..]+")$") :
            Regex.IsMatch(code,"^"+Regex.Escape(pattern).Replace("\\*",".*")+"$");
        // A property, or the one of the first pattern in its ByType that fits.
        static JToken Get(JObject o,string name,string code) => (Of(o,name+"ByType") as JObject)?.Properties().FirstOrDefault(p=>Like(code,p.Name))?.Value ?? Of(o,name);

        internal bool Any(System.Func<string,bool> what) => all.Keys.Any(what);
        internal bool Has(string code) => all.ContainsKey(code);
        internal IEnumerable<string> Named(string pattern) => all.Keys.Where(k=>Regex.IsMatch(k,pattern)).OrderBy(k=>k,StringComparer.Ordinal);

        // How a block looks, for the pictures: its shape and its textures, with the names of its kind filled in.
        internal object Look(string code)
        {
            var (file,state)=all[code];
            JToken Fill(JToken t) { string text=t.ToString(); foreach (var (name,value) in state) text=text.Replace("{"+name+"}",value); return JToken.Parse(text); }
            var shape=Get(file,"shape",code) as JObject;
            // What grass grows on is drawn as it lies in a bag, or the grass would be missing.
            var textures=(Of(file,"texturesInventory") is JObject bag && (Get(file,"textures",code) as JObject)?["specialSecondTexture"]!=null ? bag : null) ?? (Get(file,"textures",code) as JObject) ?? (Get(file,"texture",code) is JObject one ? new JObject {["all"]=one} : new JObject());
            foreach (var t in textures.Properties().Select(p=>p.Value).OfType<JObject>())
                if (Of(t,"baseByType") is JObject by) t["base"]=by.Properties().FirstOrDefault(p=>Like(code,p.Name))?.Value;
            return new {shape=shape==null ? null : Fill(shape),textures=Fill(textures),draw=(string)Get(file,"drawtype",code)};
        }
        internal JObject Shape(string path) => new[] {"survival","game"}.Select(d=>Path.Combine(assets,d)).Append(own ?? "").Select(d=>Path.Combine(d,"shapes",path.Replace("game:","").Replace("kinandcraft:","").Replace("*","1")+".json")).FirstOrDefault(File.Exists) is { } file ? Read(file) : null;

        // #542. The bodies of a block that nobody walks through, as the game turns them, and whether an animal can step onto it.
        internal sealed record Body(double X1,double Y1,double Z1,double X2,double Y2,double Z2);
        readonly System.Collections.Concurrent.ConcurrentDictionary<string,(Body[] All,bool Step)> bodies=new();
        internal (Body[] All,bool Step) Bodies(string code) => bodies.GetOrAdd(code,_=>
        {
            var file=all[code].File;
            bool step=(bool?)((Of(file,"attributes") as JObject)?["canStep"]) ?? true;
            foreach (string name in new[] {"collisionSelectionBoxes","collisionSelectionBox","collisionBoxes","collisionBox"})
            {
                var by=(Of(file,name+"ByType") as JObject)?.Properties().FirstOrDefault(p=>Like(code,p.Name))?.Value;
                if ((by ?? Of(file,name)) is not { } there) continue;
                if (there.Type==JTokenType.Null) return (Array.Empty<Body>(),step);
                return ((there is JArray many ? many.OfType<JObject>() : new[] {(JObject)there}).Select(o=>
                {
                    double At(string key) => (double?)Of(o,key) ?? 0;
                    var b=new Body(At("x1"),At("y1"),At("z1"),At("x2"),At("y2"),At("z2"));
                    for (int turn=(((int)Math.Round((double?)Get(o,"rotateY",code) ?? 0)/90)%4+4)%4;turn>0;turn--) b=new(b.Z1,b.Y1,1-b.X2,b.Z2,b.Y2,1-b.X1);
                    return b;
                }).ToArray(),step);
            }
            return (new[] {new Body(0,0,0,1,1,1)},step);
        });
        // The sizes of a kind of animal, and how high it steps: the narrowest and the broadest, with the longest legs that one of them has.
        internal (double Wide,double Tall,double Step)[] Beast(string path)
        {
            var file=Read(Path.Combine(assets,"survival","entities","animal",path+".json"));
            var sizes=((Of(file,"hitboxSizeByType") as JObject)?.Properties().Select(p=>p.Value) ?? new[] {Of(file,"hitboxSize")}).OfType<JObject>().Select(o=>((double)Of(o,"x"),(double)Of(o,"y"))).ToArray();
            var steps=file.Descendants().OfType<JProperty>().Where(p=>p.Name.StartsWith("stepHeight",StringComparison.OrdinalIgnoreCase)).SelectMany(p=>p.Value is JObject by ? by.Properties().Select(q=>(double)q.Value) : new[] {(double)p.Value}).ToArray();
            return sizes.OrderBy(s=>s.Item1).ThenBy(s=>s.Item2).Select(s=>(s.Item1,s.Item2,steps.Max())).ToArray();
        }

        internal Info this[string code]
        {
            get
            {
                if (known.TryGetValue(code,out var info)) return info;
                var file=all[code].File;
                var solid=(Get(file,"sidesolid",code) ?? Get(file,"sideSolidOpaqueAo",code)) as JObject;
                bool rest=solid==null || ((bool?)Of(solid,"all") ?? true);
                var sides=new[] {"north","east","south","west","up","down"}.Where(s=>solid==null || ((bool?)Of(solid,s) ?? rest)).ToHashSet();
                return known[code]=new(code,Get(file,"combustibleProps",code) is JObject,
                    ((string)Get(file,"blockmaterial",code))?.ToLowerInvariant() is "stone" or "ore" or "soil" or "ceramic",sides,Get(file,"lightHsv",code) is JArray { Count: 3 } hsv ? (int)hsv[2] : 0);
            }
        }
    }
}
