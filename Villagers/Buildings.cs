using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace VillageSample
{
    // #163. A house that is being built, or stands. At is the corner of the plan, after so many quarter turns. Used says
    // which material each part is made of, from the first piece on, so that a house never looks patched.
    internal sealed record Building(string Id,string Plan,string Person,Site At,int Turn,Dictionary<string,string> Used)
    {
        public bool Done {get;init;}
        // #197. A house that a villager thought of, instead of a plan that a person drew.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public string Drawing {get;init;}
        // The order of the parts in which somebody can build it there, thought through to the end before the first one.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public int[] Order {get;init;}
        // Every part, the first one first.
        internal Piece[] InOrder(Plan plan) => Order?.Length==plan.Pieces.Length && Order.All(n=>n>=0 && n<plan.Pieces.Length) && Order.Distinct().Count()==Order.Length ?
            Order.Select(n=>plan.Pieces[n]).ToArray() : plan.Pieces.OrderBy(p=>p.Last ? int.MaxValue : p.At.Y).ToArray();
        // #202. A room that somebody furnishes for their trade, which Plan says then. At is the cell in front of its door,
        // Things says what goes where, and nothing before they have looked at the room. The things come out of From.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public Piece[] Things {get;init;}
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string,Site> Places {get;init;}
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public Site From {get;init;}
        internal bool Room => Things!=null;
        // The player said that nobody may use this room.
        internal bool Kept(string village) => Room && Done && Person==village;
        internal Cell Corner => new(At.X,At.Y,At.Z);
        internal bool Valid(Site centre) => Guid.TryParseExact(Id,"N",out _) && Guid.TryParseExact(Person,"N",out _) && !string.IsNullOrEmpty(Plan) &&
            At!=null && Turn is >=0 and <4 && Used!=null && (!Room || From!=null && Places!=null && Furnishing.For(Plan)!=null &&
                Things.All(t=>t?.Role!=null && Material.Known(t.Role))) && (Drawing==null || Drawn(Drawing)!=null) && SettlementLogic.InBounds(centre,At.Dimension,At.X,At.Y,At.Z);

        // The plan of a drawing, or null when nobody can read it.
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string,Plan> drawn=new();
        internal static Plan Drawn(string drawing)
        {
            if (drawn.TryGetValue(drawing,out var known)) return known;
            Plan plan=null;
            try { plan=VillageSample.Plan.Read(drawing); if (plan.Pieces.Length==0 || !plan.Pieces.All(p=>Material.Known(p.Role))) plan=null; }
            catch (Exception e) when (e is System.Text.Json.JsonException or FormatException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException or ArgumentException) { }
            return drawn[drawing]=plan;
        }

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
        static readonly string[] walls={"cobblestone-","planks-*-ud","log-placed-*-ud","debarkedlog-*-ud","stonebricks-","drystone-","mudbrick-","packeddirt","daub-*-normal"};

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
            "valley" => Like(code,"slantedroofingcornerinner-*-east-free"),
            "hip" => Like(code,"slantedroofingcornerouter-*-east-free"),
            "door" => Like(code,"door-solid-"),
            "bed" => Like(code,"bed-*-head-north"),
            "chest" => code=="chest-east",
            "forge" => code=="forge",
            "anvil" => Like(code,"anvil-"),
            "mold" => Like(code,"ingotmold-*-fired"),
            "oven" => Like(code,"clayoven-"),
            "bloomery" => Like(code,"bloomerybase-"),
            "chimney" => Like(code,"bloomerychimney"),
            "firewood" => code=="firewood",
            "grass" => code=="drygrass",
            _ => false
        };

        static readonly string[] roles={"wall","window","roof","ridge","valley","hip","door","bed","chest"};
        internal static bool Any(string code) => roles.Any(r=>Fits(r,code));
        static readonly string[] things={"forge","anvil","mold","oven","bloomery","chimney","firepit"};
        internal static bool Known(string role) => roles.Contains(role) || things.Contains(role);

        // What has to be at hand for one part. As in the game, a firepit starts with dry grass and four pieces of
        // firewood, and the wood can be used again.
        internal static (string Role,int Count,bool Stays)[] Takes(string role) => role=="firepit" ?
            new[] {("grass",1,true),("firewood",4,false)} : new[] {(role,1,true)};

        // How it stands in the house, with its foot for a bed.
        internal static string Placed(string role,string code,string side) => role switch
        {
            "roof" or "valley" or "hip" => code.Replace("-east-free",$"-{side}-free"),
            "ridge" => side is "north" or "south" ? code : code.Replace("-ns-free","-we-free"),
            "bed" => code.Replace("-head-north","-head-"+side),
            "chest" => "chest-"+side,
            "oven" => "clayoven-"+side,
            "bloomery" => "bloomerybase-"+side,
            "firepit" => "firepit-cold",
            _ => code
        };

        // Whether this part is there already, also when somebody else put it there, of something else or with snow on it.
        internal static bool Stands(string role,string code) => role switch
        {
            "wall" => Fits("wall",code),
            "window" => Fits("window",code) || Fits("wall",code),
            "roof" => Like(code,"slantedroofing-"),
            "ridge" => Like(code,"slantedroofingridge-"),
            "valley" => Like(code,"slantedroofingcornerinner-"),
            "hip" => Like(code,"slantedroofingcornerouter-"),
            "forge" or "anvil" or "mold" or "oven" or "bloomery" or "chimney" => Fits(role,code),
            _ => Like(code,role+"-")
        };

        internal static string Name(string role,int count) => (role,count==1) switch
        {
            ("wall",true) => "wall block", ("wall",false) => "wall blocks", ("window",true) => "window", ("window",false) => "windows",
            ("roof",true) => "roof block", ("roof",false) => "roof blocks", ("ridge",true) => "ridge block", ("ridge",false) => "ridge blocks",
            ("valley",true) => "inner roof corner", ("valley",false) => "inner roof corners", ("hip",true) => "outer roof corner", ("hip",false) => "outer roof corners",
            ("door",true) => "solid door", ("door",false) => "solid doors", ("bed",true) => "bed", ("bed",false) => "beds",
            ("chest",true) => "chest", ("chest",false) => "chests", ("grass",_) => "dry grass", ("firewood",_) => "firewood",
            ("mold",_) => "ingot mold", ("oven",_) => "clay oven", ("chimney",_) => "bloomery chimney", _ => role
        };
        // What the player can put in the chest for it.
        internal static string Example(string role) => role switch
        {
            "wall" => "such as cobblestone, planks or logs", "window" => "such as plain glass", "roof" => "such as thatch roofing",
            "ridge" or "valley" or "hip" => "of the same material as the roof", _ => ""
        };
    }

    // What the builder takes out of the chest for the next part of the work. Used says what each part is made of from
    // then on, and Lacks how much is not in the chest for the whole building.
    internal sealed record Load(Dictionary<string,int> Goods,Dictionary<string,string> Used,Dictionary<string,int> Lacks)
    {
        const int Slots=6; // Of their pack.
        Dictionary<string,string> Kinds {get;init;} // What is in the chest for the parts that are still to come.

        // The parts come in the order in which they are built. Where something is missing for the walls or the roof they stop,
        // because what comes after it may have to lean on it, or be in the way. Furniture can wait for a later round.
        internal static Load Of(IEnumerable<Piece> missing,IReadOnlyDictionary<string,string> used,IReadOnlyDictionary<string,int> chest,
            System.Func<string,int> stack)
        {
            var goods=new Dictionary<string,int>();
            var made=new Dictionary<string,string>(used);
            var lacks=new Dictionary<string,int>();
            var left=new Dictionary<string,int>(chest);
            bool Carried(Dictionary<string,int> pack) => pack.Sum(g=>(g.Value+stack(g.Key)-1)/stack(g.Key))<=Slots;
            bool full=false;
            foreach (var piece in missing.OrderBy(p=>p.Last))
            {
                // A wall closes the opening of a window as long as nobody makes glass.
                var takes=Material.Takes(piece.Role=="window" && Choose("window")==null ? "wall" : piece.Role)
                    .Select(t=>(t.Role,t.Count,Code:Choose(t.Role))).ToArray();
                var missed=takes.Where(t=>t.Code==null || left.GetValueOrDefault(t.Code)<t.Count).ToArray();
                foreach (var (role,count,_) in missed) lacks[role]=lacks.GetValueOrDefault(role)+count;
                if (missed.Length>0) { full|=!piece.Last; continue; }
                var more=new Dictionary<string,int>(goods);
                foreach (var (role,count,code) in takes)
                {
                    left[code]-=count;
                    if (role!="window") made[role]=code;
                    more[code]=more.GetValueOrDefault(code)+count;
                }
                if (full) continue;
                if (Carried(more)) goods=more; else full=true;
            }
            // Nothing is settled about what they do not take along.
            var kinds=goods.Keys.ToHashSet();
            return new(goods,made.Where(m=>used.ContainsKey(m.Key) || kinds.Contains(m.Value)).ToDictionary(m=>m.Key,m=>m.Value),lacks) {Kinds=made};

            // The kind that was used before, or the one that there is most of. A ridge is made of the same as the roof.
            string Choose(string role)
            {
                if (made.TryGetValue(role,out string before)) return before;
                string roof=role is "ridge" or "valley" or "hip" && made.TryGetValue("roof",out string r) ? r.Split('-')[1] : null;
                return left.Where(c=>c.Value>0 && Material.Fits(role,c.Key) && (roof==null || c.Key.Split('-')[1]==roof))
                    .OrderByDescending(c=>c.Value).ThenBy(c=>c.Key,StringComparer.Ordinal).Select(c=>c.Key).FirstOrDefault();
            }
        }

        // Which of the things in their pack is right for this part, or null.
        internal static string For(Piece piece,IReadOnlyDictionary<string,int> pack,IReadOnlyDictionary<string,string> used)
        {
            string Of(string role) => pack.Where(g=>g.Value>0 && (used.TryGetValue(role,out string code) ? g.Key==code : Material.Fits(role,g.Key))).Select(g=>g.Key).FirstOrDefault();
            var takes=Material.Takes(piece.Role);
            if (takes.Any(t=>Of(t.Role) is not { } code || pack[code]<t.Count)) return piece.Role=="window" ? Of("wall") : null;
            return Of(takes[0].Role);
        }

        // The parts that can come now with what is in their pack, the next one first. They keep to the order for the same
        // reason as above.
        internal static IEnumerable<Piece> Usable(IEnumerable<Piece> missing,System.Func<Piece,bool> can)
        {
            foreach (var piece in missing.OrderBy(p=>p.Last))
                if (can(piece)) yield return piece;
                else if (!piece.Last) yield break;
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
