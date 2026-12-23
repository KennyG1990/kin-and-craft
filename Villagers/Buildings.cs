using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #163. A house that is being built, or stands. At is the corner of the plan, after so many quarter turns. Used says
    // which material each part is made of, from the first piece on, so that a house never looks patched.
    internal sealed record Building(string Id,string Plan,string Person,Site At,int Turn,Dictionary<string,string> Used)
    {
        public bool Done {get;init;}
        internal Cell Corner => new(At.X,At.Y,At.Z);
        internal bool Valid(Site centre) => Guid.TryParseExact(Id,"N",out _) && Guid.TryParseExact(Person,"N",out _) && !string.IsNullOrEmpty(Plan) &&
            At!=null && Turn is >=0 and <4 && Used!=null && SettlementLogic.InBounds(centre,At.Dimension,At.X,At.Y,At.Z);

        // One that cannot be read is forgotten. What stands of it stays.
        internal static Building[] Usable(Building[] saved,Site centre)
        {
            var kept=(saved ?? Array.Empty<Building>()).Where(b=>b?.Valid(centre)==true).DistinctBy(b=>b.Id).ToArray();
            return kept.Length>0 ? kept : null;
        }
    }

    // Which blocks a part can be made of. In a chest they have one direction, and in a house the one of the plan.
    internal static class Material
    {
        static readonly string[] walls={"cobblestone-","planks-*-ud","log-placed-*-ud","debarkedlog-*-ud","stonebricks-","drystone-","mudbrick-","packeddirt"};

        static bool Like(string code,string pattern)
        {
            int star=pattern.IndexOf('*');
            return star<0 ? code.StartsWith(pattern,StringComparison.Ordinal) :
                code.Length>=pattern.Length && code.StartsWith(pattern[..star],StringComparison.Ordinal) && code.EndsWith(pattern[(star+1)..],StringComparison.Ordinal);
        }

        // Whether something from a chest will do for this part.
        internal static bool Fits(string role,string code) => role switch
        {
            "wall" => walls.Any(w=>Like(code,w)),
            "window" => Like(code,"glass-"),
            "roof" => Like(code,"slantedroofing-*-east-free"),
            "ridge" => Like(code,"slantedroofingridge-*-ns-free"),
            "door" => Like(code,"door-solid-"),
            "bed" => Like(code,"bed-*-head-north"),
            "chest" => code=="chest-east",
            _ => false
        };

        static readonly string[] roles={"wall","window","roof","ridge","door","bed","chest"};
        internal static bool Any(string code) => roles.Any(r=>Fits(r,code));

        // How it stands in the house, with its foot for a bed.
        internal static string Placed(string role,string code,string side) => role switch
        {
            "roof" => code.Replace("-east-free",$"-{side}-free"),
            "ridge" => side is "north" or "south" ? code : code.Replace("-ns-free","-we-free"),
            "bed" => code.Replace("-head-north","-head-"+side),
            "chest" => "chest-"+side,
            _ => code
        };

        // Whether this part is there already, also when somebody else put it there, of something else or with snow on it.
        internal static bool Stands(string role,string code) => role switch
        {
            "wall" => Fits("wall",code),
            "window" => Fits("window",code) || Fits("wall",code),
            "roof" => Like(code,"slantedroofing-"),
            "ridge" => Like(code,"slantedroofingridge-"),
            _ => Like(code,role+"-")
        };

        internal static string Name(string role,int count) => (role,count==1) switch
        {
            ("wall",true) => "wall block", ("wall",false) => "wall blocks", ("window",true) => "window", ("window",false) => "windows",
            ("roof",true) => "roof block", ("roof",false) => "roof blocks", ("ridge",true) => "ridge block", ("ridge",false) => "ridge blocks",
            ("door",true) => "solid door", ("door",false) => "solid doors", ("bed",true) => "bed", ("bed",false) => "beds",
            ("chest",true) => "chest", _ => "chests"
        };
        // What the player can put in the chest for it.
        internal static string Example(string role) => role switch
        {
            "wall" => "such as cobblestone, planks or logs", "window" => "such as plain glass", "roof" => "such as thatch roofing",
            "ridge" => "of the same material as the roof", _ => ""
        };
    }

    // What the builder takes out of the chest for the next part of the work. Used says what each part is made of from
    // then on, and Lacks how much is not in the chest for the whole building.
    internal sealed record Load(Dictionary<string,int> Goods,Dictionary<string,string> Used,Dictionary<string,int> Lacks)
    {
        const int Slots=6; // Of their pack.
        Dictionary<string,string> Kinds {get;init;} // What is in the chest for the parts that are still to come.

        // Lowest level first. When something is missing they still finish what they can of that level, and no more.
        internal static Load Of(IEnumerable<Piece> missing,IReadOnlyDictionary<string,string> used,IReadOnlyDictionary<string,int> chest,
            System.Func<string,int> stack)
        {
            var goods=new Dictionary<string,int>();
            var made=new Dictionary<string,string>(used);
            var lacks=new Dictionary<string,int>();
            var left=new Dictionary<string,int>(chest);
            bool Carried(Dictionary<string,int> pack) => pack.Sum(g=>(g.Value+stack(g.Key)-1)/stack(g.Key))<=Slots;
            bool full=false;
            foreach (var level in missing.GroupBy(p=>p.Last ? int.MaxValue : p.At.Y).OrderBy(g=>g.Key))
            {
                bool later=full || lacks.Count>0;
                foreach (var piece in level)
                {
                    // A wall closes the opening of a window as long as nobody makes glass.
                    string role=piece.Role, code=Choose(role) ?? (role=="window" ? Choose(role="wall") : null);
                    if (code==null || left.GetValueOrDefault(code)<1) { lacks[role]=lacks.GetValueOrDefault(role)+1; continue; }
                    left[code]--;
                    if (role!="window") made[role]=code;
                    if (later || full) continue;
                    var more=new Dictionary<string,int>(goods) {[code]=goods.GetValueOrDefault(code)+1};
                    if (Carried(more)) goods=more; else full=true;
                }
            }
            // Nothing is settled about what they do not take along.
            var kinds=goods.Keys.ToHashSet();
            return new(goods,made.Where(m=>used.ContainsKey(m.Key) || kinds.Contains(m.Value)).ToDictionary(m=>m.Key,m=>m.Value),lacks) {Kinds=made};

            // The kind that was used before, or the one that there is most of. A ridge is made of the same as the roof.
            string Choose(string role)
            {
                if (made.TryGetValue(role,out string before)) return before;
                string roof=role=="ridge" && made.TryGetValue("roof",out string r) ? r.Split('-')[1] : null;
                return left.Where(c=>c.Value>0 && Material.Fits(role,c.Key) && (roof==null || c.Key.Split('-')[1]==roof))
                    .OrderByDescending(c=>c.Value).ThenBy(c=>c.Key,StringComparer.Ordinal).Select(c=>c.Key).FirstOrDefault();
            }
        }

        // In words, with the name of the block where it has to match.
        internal string Wanting(System.Func<string,string> name)
        {
            var words=Lacks.Select(l=>$"{l.Value} {Material.Name(l.Key,l.Value)}"+(Kinds.TryGetValue(l.Key,out string code) ? $" ({name(code)})" :
                Material.Example(l.Key) is {Length: >0} such ? " "+such : "")).ToArray();
            return words.Length<2 ? words.FirstOrDefault() ?? "" : string.Join(", ",words[..^1])+" and "+words[^1];
        }
    }
}
