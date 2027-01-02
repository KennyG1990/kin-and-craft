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
        // #250. What they like about the place, in the words of Settling.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public string[] Why {get;init;}
        // The order of the parts in which somebody can build it there, thought through to the end before the first one.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public int[] Order {get;init;}
        // #287. What has to be done to the ground first, as Plan.Levelled reads it.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public int[] Ground {get;init;}
        // The ground has been level. What somebody digs there or puts there since is theirs.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public bool Evened {get;init;}
        // #911. A villager has begun with it. Before that a player can still build there.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public bool Begun {get;init;}
        // #602. A piece of the wall that stood already, and has a hole now.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public bool Mends {get;init;}
        // #225. The blocks that a builder stands on, with the numbers of Footholds. Only these are ever taken away again.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public int[] Steps {get;init;}
        // Nobody builds on. Somebody only takes these blocks away.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public bool Quit {get;init;}
        // #302. They gather and make themselves what this house takes.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public bool Land {get;init;}
        // #892. Somebody asked for this one. It comes before all that the village wants by itself.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public bool Asked {get;init;}
        // #454. Nobody needs this house any more, and somebody takes it down.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public bool Razes {get;init;}
        // Its floor stays then: it is of packed earth, or there was no earth to put in its place.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public bool Floored {get;init;}
        // #875. The design of the pattern book that it was built from, when it was finished, and whether what stands inside is still packed.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public string Pattern {get;init;}
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public double Since {get;init;}
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public bool Unfurnished {get;init;}
        // #199. The house that stands there while somebody adds a room to it.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public Building Was {get;init;}
        // Every part, the first one first.
        internal Piece[] InOrder(Plan plan) => Ordered(plan) ? Order.Where(n=>n>=0).Select(n=>plan.Pieces[n]).ToArray() : plan.Pieces.OrderBy(p=>p.Stage).ThenBy(p=>p.At.Y).ToArray();
        internal bool Ordered(Plan plan) => Order!=null && Order.Where(n=>n>=0).ToArray() is var parts && parts.Length==plan.Pieces.Length && parts.All(n=>n<plan.Pieces.Length) && parts.Distinct().Count()==parts.Length;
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
        internal bool Valid(Estate land) => Guid.TryParseExact(Id,"N",out _) && Guid.TryParseExact(Person,"N",out _) && !string.IsNullOrEmpty(Plan) &&
            At!=null && Turn is >=0 and <4 && Used!=null && (!Room || From!=null && Places!=null && Furnishing.For(Plan)!=null &&
                Things.All(t=>t?.Role!=null && Material.Known(t.Role))) && (Drawing==null || Drawn(Drawing)!=null) && (Was==null || Was.Id==Id && Was.Was==null && !Room && !Was.Room && Was.Valid(land)) && SettlementLogic.InBounds(land,At.Dimension,At.X,At.Y,At.Z,Ringwork.Outward(Plan));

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
        internal static Building[] Usable(Building[] saved,Estate land)
        {
            // The chimney of a bloomery had another name once.
            var kept=(saved ?? Array.Empty<Building>()).Select(b=>b?.Things?.Any(t=>t?.Role=="chimney")!=true ? b : b with {Things=b.Things.Select(t=>t?.Role=="chimney" ? t with {Role="flue"} : t).ToArray()})
                .Where(b=>b?.Valid(land)==true).DistinctBy(b=>b.Id).ToArray();
            return kept.Length>0 ? kept : null;
        }
    }

    // Which blocks a part can be made of. In a chest they have one direction, and in a house the one of the plan.
    internal static class Material
    {
        static readonly string[] walls={"cobblestone-","planks-*-ud","log-placed-*-ud","debarkedlog-*-ud","stonebricks-","drystone-","mudbrick-","packeddirt","daub-*-normal","cob-","claybricks-","brickcourse-","rammed-","plaster-"};

        static readonly string[] paved={"stonebricks-","cobblestone-","polishedrock-","drystone-"};

        // The star is for a kind of rock or wood, and so is what comes after a - at the end.
        internal static bool Like(string code,string pattern)
        {
            int star=pattern.IndexOf('*');
            return star<0 ? pattern.EndsWith('-') ? code.StartsWith(pattern,StringComparison.Ordinal) : code==pattern :
                code.Length>=pattern.Length && code.StartsWith(pattern[..star],StringComparison.Ordinal) && code.EndsWith(pattern[(star+1)..],StringComparison.Ordinal);
        }

        // How what a part can be made of lies in a chest.
        static readonly Dictionary<string,string[]> first=new()
        {
            ["wall"]=walls, ["window"]=new[] {"glass-"}, ["roof"]=new[] {"slantedroofing-*-east-free"}, ["ridge"]=new[] {"slantedroofingridge-*-ns-free"},
            ["valley"]=new[] {"slantedroofingcornerinner-*-east-free"}, ["hip"]=new[] {"slantedroofingcornerouter-*-east-free"},
            ["door"]=new[] {"door-solid-"}, ["bed"]=new[] {"bed-*-head-north"}, ["chest"]=new[] {"chest-east"}, ["woodfloor"]=new[] {"planks-*-ud"}, ["stonefloor"]=paved,
            ["forge"]=new[] {"forge"}, ["anvil"]=new[] {"anvil-"}, ["mold"]=new[] {"ingotmold-*-fired"}, ["oven"]=new[] {"clayoven-"}, ["bloomery"]=new[] {"bloomerybase-"},
            ["firewood"]=new[] {"firewood"}, ["grass"]=new[] {"drygrass"}, [Footholds.Role]=walls,
            ["earth"]=new[] {"soil-*-none","packeddirt","drypackeddirt"}
        };
        static string[] From(string role) => first.TryGetValue(role,out var list) ? list : more.TryGetValue(role,out var part) ? part.From : Array.Empty<string>();
        internal static IEnumerable<string> Kinds(string role) => From(role);
        // The parts of a roof that have to be of the same material as the rest of it.
        internal static bool Topped(string role) => role is "ridge" or "valley" or "hip" or "tip";
        internal static IEnumerable<string> All => first.Keys.Concat(more.Keys).Except(new[] {"firewood","grass","earth",Footholds.Role});
        // Whether something from a chest will do for this part.
        internal static bool Fits(string role,string code) => From(role).Any(p=>Like(code,p));

        // The stacks that nothing of what is missing needs. What the builder is going to take comes first, and of the rest the largest stacks stay.
        // Code: what they have chosen for this part. A wall may have its corners of logs, and no earth in the chest replaces those.
        internal static (string Code,int Count)[] Surplus(IEnumerable<(string Code,int Count)> stacks,IEnumerable<(string Kind,int Count,string Code)> missing,System.Func<string,bool> taken)
        {
            var all=stacks.ToArray(); var stay=new HashSet<int>();
            var order=Enumerable.Range(0,all.Length).OrderByDescending(n=>taken(all[n].Code)).ThenByDescending(n=>all[n].Count).ToArray();
            var free=all.Select(s=>s.Count).ToArray();
            foreach (var (kind,count,code) in missing.OrderBy(m=>m.Code==null))
            {
                int left=count; string role=kind.Split('.')[0];
                bool same=code!=null && Topped(role); // #513. No ridge of thatch lies on a roof of boards.
                foreach (int n in order.Where(n=>all[n].Code==code).Concat(order.Where(n=>!same && all[n].Code!=code && Fits(role,all[n].Code))))
                {
                    int some=Math.Min(left,free[n]);
                    if (some<=0) continue;
                    stay.Add(n); free[n]-=some; left-=some;
                }
            }
            return all.Where((_,n)=>!stay.Contains(n)).ToArray();
        }

        // A block of a style, which stands in a building, as it lies in a chest. Null when it is not for this part.
        internal static string Lying(string role,string block)
        {
            var words=block.Split('-');
            return From(role).Select(p=>
            {
                if (p.EndsWith('-')) return block.StartsWith(p,StringComparison.Ordinal) ? block : null;
                var own=p.Split('-');
                return own.Length==words.Length && own.Zip(words).All(w=>w.First==w.Second || w.First=="*" || ways.Contains(w.First) && ways.Contains(w.Second))
                    ? string.Join('-',own.Zip(words,(o,w)=>o=="*" ? w : o)) : null;
            }).FirstOrDefault(p=>p!=null);
        }
        static readonly HashSet<string> ways=new() {"{side}","{back}","{axis}","{n}","ns","we","ud","ew","empty","up","down","north","east","south","west","n","e","s","w"};

        // #238. Everything else that rooms are made of. Faces says which word of its name turns with it, and where to: its
        // side, its back, or along its side. The last one holds how it lies in a chest.
        sealed record Part(string One,string Many,string Faces,params string[] From);
        static readonly Dictionary<string,Part> more=new()
        {
            ["stone"]=new("stone block","stone blocks","",paved), ["cobble"]=new("cobblestone block","cobblestone blocks","","cobblestone-"),
            ["glass"]=new("window","windows","","glass-"),
            ["post"]=new("post","posts","","debarkedlog-*-ud","log-placed-*-ud"), ["palisade"]=new("palisade log","palisade logs","","log-placed-*-ud","debarkedlog-*-ud"),
            ["logs"]=new("log","logs","ud>along","log-placed-*-ud","debarkedlog-*-ud"),
            ["floor"]=new("upper floor block","upper floor blocks","ud>ns","planks-*-ud"), ["deck"]=new("deck block","deck blocks","ud>ns","planks-*-ud","packeddirt"),
            ["flatroof"]=new("flat roof block","flat roof blocks","ud>ns","packeddirt","planks-*-ud","hay-normal-ud","soil-*-none"), ["coping"]=new("low wall block for the edge of a roof","low wall blocks for the edge of a roof","","mudbrickslab-*-down-free","plankslab-*-down-free"),
            ["boards"]=new("block of planks","blocks of planks","ud>ns","planks-*-ud"), ["chimney"]=new("chimney block","chimney blocks","","claybricks-","stonebricks-","cobblestone-"),
            ["lowroof"]=new("low roof block","low roof blocks","east>side","slantedroofingbottom-*-east-free"), ["tip"]=new("roof tip","roof tips","","slantedroofingtip-*-free"),
            ["stairs"]=new("stair block","stair blocks","north>side","plankstairs-*-up-north-free","cobblestonestairs-*-up-north-free","stonebrickstairs-*-up-north-free"),
            ["fence"]=new("fence","fences","ew>empty","roughhewnfence-*-ew-free","woodenfence-*-ew-free","wattle-*-ew-free","ironfence-*-ew"), ["parapet"]=new("stone fence","stone fences","ew>empty","drystonefence-*-ew-free"),
            ["gate"]=new("fence gate","fence gates","n>across","roughhewnfencegate-*-n-closed-free","woodenfencegate-*-n-closed-left-free","wattlegate-sticks-n-closed-left-free","bamboogate-brown-n-closed-free"),
            ["table"]=new("table","tables","","table-"), ["chair"]=new("chair","chairs","","chair-"), ["barrel"]=new("barrel","barrels","","barrel"), ["crate"]=new("crate","crates","","crate"),
            ["vessel"]=new("storage vessel","storage vessels","","storagevessel-*-fired"), ["books"]=new("bookshelf","bookshelves","","bookshelf"),
            ["shelf"]=new("shelf","shelves","east>back","shelf-normal-east"), ["rack"]=new("tool rack","tool racks","north>back","toolrack-north"),
            ["lamp"]=new("oil lamp","oil lamps","up>side","oillamp-*-up"), ["sconce"]=new("torch holder with a torch","torch holders with a torch","north>back","torchholder-*-filled-north"),
            ["chandelier"]=new("chandelier","chandeliers","","chandelier-"), ["lantern"]=new("lantern","lanterns","","lantern-*-up"), ["hay"]=new("bale of hay","bales of hay","","hay-normal-ud","hay-aged-ud"),
            ["henbox"]=new("hen box","hen boxes","","henbox"), ["trough"]=new("small trough","small troughs","ns>along","trough-genericwood-small-ns"), ["manger"]=new("large trough","large troughs","north>side","trough-genericwood-large-head-north"), ["planter"]=new("planter","planters","","clayplanter-*-fired"),
            ["display"]=new("display case","display cases","","displaycase-"), ["altar"]=new("altar","altars","north>side","altar-north"), ["sign"]=new("sign","signs","ground-north>wall-back","sign-ground-north"),
            ["press"]=new("fruit press","fruit presses","ns>along","fruitpress-ns"), ["churn"]=new("churn","churns","west>side","churn-west-closed"), ["skep"]=new("skep","skeps","east>side","skep-*-empty-east"),
            // #627. A draw gate. Both are blocks of this mod, and their codes say so.
            ["bars"]=new("gate bar","gate bars","we>over",DrawGate.Bar), ["winch"]=new("gate winch","gate winches","north>side",DrawGate.Winch),
            // #703. A fishpond, of blocks of this mod too.
            [PondPlan.Wall]=new("block of loose stone","blocks of loose stone","",PondPlan.Stone), [PondPlan.Gate]=new("fish gate","fish gates","north>side",PondPlan.Slots),
            ["quern"]=new("quern","querns","","quern-"), ["flue"]=new("bloomery chimney","bloomery chimneys","","bloomerychimney"),
            // #540. For walls: bars that let water through, a plank just above the water, and stairs upside down under what stands out.
            ["grate"]=new("grate","grates","ew>empty","roughhewnfence-*-ew-free","woodenfence-*-ew-free"), ["ledge"]=new("ledge of planks","ledges of planks","down>up","plankslab-*-down-free"),
            // #875. For the buildings of the pattern book.
            ["straw"]=new("bale of straw","bales of straw","","hay-normal-ud","hay-aged-ud"), ["trunk"]=new("tree trunk","tree trunks","","log-placed-*-ud","debarkedlog-*-ud"), ["hurdle"]=new("hurdle","hurdles","ew>empty","wattle-sticks-ew-free","wattle-*-ew-free"),
            ["halfboard"]=new("slab of planks","slabs of planks","","plankslab-*-down-free"), ["halfstone"]=new("slab of stone","slabs of stone","","cobblestoneslab-*-down-free"), ["ladder"]=new("ladder","ladders","north>back","ladder-wood-*-north"),
            ["corbel"]=new("corbel","corbels","up-north>down-side","stonebrickstairs-*-up-north-free","cobblestonestairs-*-up-north-free","plankstairs-*-up-north-free")
        };
        // The game keeps more than a name of these, such as the wood of a crate. What else somebody has made special, such as
        // something with a label or something inside, is not for a builder.
        static readonly string[] adorned={"crate","storagevessel-","bookshelf","lantern-"};
        internal static bool Adorned(string code) => adorned.Any(a=>Like(code,a));
        internal static bool Plainly(string code,IEnumerable<string> more) => Fits("chest",code) || (Adorned(code) ? more.All(m=>m is "type" or "lidState" or "material" or "lining" or "glass") : !more.Any());
        // What nobody misses when it is not there. A builder cannot put these down yet.
        internal static bool Spare(string role) => role is "rug" or "cloth" or "flower" or "bellows" or "coal" or "clay" or "sand" or "stand" or "hide" or "sail" or "axle" or "spindle" or "gear";

        // The walls, the roof and whatever else holds a house together, from the ground up. The rest comes when it stands.
        static readonly HashSet<string> frame=new() {"wall","window","roof","ridge","valley","hip","stone","cobble","glass","post","palisade","logs","floor","deck","boards","chimney",PondPlan.Wall,PondPlan.Gate,"lowroof","tip","stairs","fence","parapet","gate","flatroof","coping","grate","ledge","corbel","straw","trunk","hurdle","halfboard","halfstone"};
        internal static bool Frame(string role) => role==Footholds.Role || frame.Contains(role);
        internal static bool Roof(string role) => role is "roof" or "ridge" or "valley" or "hip" or "lowroof" or "tip";
        // Somebody can stand on it.
        internal static bool Firm(string role) => role is "wall" or PondPlan.Wall or "window" or "stone" or "cobble" or "glass" or "post" or "palisade" or "logs" or "floor" or "deck" or "boards" or "chimney" or "stairs" or "hay" or "flatroof" or "ledge" or "corbel" or "straw" or "trunk" or Footholds.Role;
        internal static bool Pane(string role) => role is "window" or "glass";

        internal static string Turned(string faces,string code,string side)
        {
            if (faces=="") return code;
            if (side=="") side="north";
            bool upright=side is "north" or "south";
            var word=faces.Split('>');
            string to=word[1].Replace("side",side).Replace("back",side switch {"north"=>"south","south"=>"north","east"=>"west",_=>"east"}).Replace("along",upright ? "ns" : "we").Replace("across",upright ? "n" : "w").Replace("over",upright ? "we" : "ns");
            int at=("-"+code+"-").LastIndexOf("-"+word[0]+"-",StringComparison.Ordinal);
            return at<0 ? code : code[..at]+to+code[(at+word[0].Length)..];
        }
        // The part of a name that stays the same when somebody turns it.
        static bool Same(Part part,string code) => part.From.Any(p=>
        {
            int end=p.IndexOf('*');
            if (end<0 && part.Faces!="") end=("-"+p+"-").LastIndexOf("-"+part.Faces.Split('>')[0]+"-",StringComparison.Ordinal);
            return end<0 ? Like(code,p) : code.StartsWith(p[..end],StringComparison.Ordinal);
        });

        static readonly string[] roles={"woodfloor","stonefloor","wall","window","roof","ridge","valley","hip","door","bed","chest"};
        internal static bool Any(string code) => roles.Any(r=>Fits(r,code));
        static readonly string[] things={"forge","anvil","mold","oven","bloomery","firepit"};
        internal static bool Known(string role) => roles.Contains(role) || things.Contains(role) || more.ContainsKey(role);

        // What has to be at hand for one part. As in the game, a firepit starts with dry grass and four pieces of
        // firewood, and the wood can be used again.
        internal static (string Role,int Count,bool Stays)[] Takes(string role) => role.Split('.')[0] switch
        {
            "firepit" => new[] {("grass",1,true),("firewood",4,false)}, "dig" or Growth.Role => Array.Empty<(string,int,bool)>(), _ => new[] {(role,1,true)}
        };

        // How it stands in the house, with its foot for a bed.
        internal static string Placed(string role,string code,string side) => role switch
        {
            "roof" or "valley" or "hip" => code.Replace("-east-free",$"-{side}-free"),
            "ridge" => side is "north" or "south" ? code : code.Replace("-ns-free","-we-free"),
            "wall" when side!="" && Log(code) => Turned("ud>along",code,side), // #689. In a wall of logs they lie on each other.
            "bed" => code.Replace("-head-north","-head-"+side),
            "chest" => "chest-"+side,
            "oven" => "clayoven-"+side,
            "bloomery" => "bloomerybase-"+side,
            "firepit" => "firepit-cold",
            "woodfloor" or "stonefloor" => Like(code,"planks-*-ud") ? code.Replace("-ud","-ns") : code,
            _ => more.TryGetValue(role,out var part) ? Turned(part.Faces,code,side) : code
        };

        static bool Log(string code) => Like(code,"log-placed-") || Like(code,"debarkedlog-");
        // What this mod itself makes for a building, whichever way it faces, and also with cracks, weeds or ice.
        internal static bool Ours(string code) => Like(code,DrawGate.Bars) || Like(code,DrawGate.Winches) || Like(code,PondPlan.Walls) || Like(code,PondPlan.Gates);
        // Whether this part is there already, also when somebody else put it there, of something else or with snow on it.
        internal static bool Stands(string role,string code) => role switch
        {
            "wall" => Fits("wall",code) || Log(code),
            "window" => Fits("window",code) || Fits("wall",code),
            "roof" => Like(code,"slantedroofing-"),
            "ridge" => Like(code,"slantedroofingridge-"),
            "valley" => Like(code,"slantedroofingcornerinner-"),
            "hip" => Like(code,"slantedroofingcornerouter-"),
            "woodfloor" or "stonefloor" => Like(code,"planks-") || Fits("stonefloor",code),
            "forge" or "anvil" or "mold" or "oven" or "bloomery" => Fits(role,code),
            "logs" => Like(code,"log-placed-") || Like(code,"debarkedlog-") || Fits("wall",code) || Like(code,"planks-"),
            "stone" or "cobble" or "post" or "palisade" or "chimney" or "floor" or "deck" or "boards" or "flatroof" => Fits("wall",code) || Fits("chimney",code) || Like(code,"planks-") || Same(more[role],code),
            "glass" => Fits("window",code) || Fits("wall",code),
            PondPlan.Wall => Like(code,PondPlan.Walls), PondPlan.Gate => Like(code,PondPlan.Gates), // Whatever kind of wall somebody has put there, also with cracks.
            "bars" => Like(code,DrawGate.Bars), "winch" => Like(code,DrawGate.Winches), // As they hang.
            _ => more.TryGetValue(role,out var part) ? Same(part,code) : Like(code,role+"-")
        };

        internal static string Name(string role,int count) => (role,count==1) switch
        {
            ("wall",true) => "wall block", ("wall",false) => "wall blocks", ("window",true) => "window", ("window",false) => "windows",
            ("roof",true) => "roof block", ("roof",false) => "roof blocks", ("ridge",true) => "ridge block", ("ridge",false) => "ridge blocks",
            ("valley",true) => "inner roof corner", ("valley",false) => "inner roof corners", ("hip",true) => "outer roof corner", ("hip",false) => "outer roof corners",
            ("door",true) => "solid door", ("door",false) => "solid doors", ("bed",true) => "bed", ("bed",false) => "beds",
            ("chest",true) => "chest", ("chest",false) => "chests", ("grass",_) => "dry grass", ("firewood",_) => "firewood",
            ("woodfloor",true) => "floor block of wood", ("woodfloor",false) => "floor blocks of wood", ("stonefloor",true) => "floor block of stone", ("stonefloor",false) => "floor blocks of stone",
            ("earth",true) => "block of earth to level the ground", ("earth",false) => "blocks of earth to level the ground",
            (Growth.Role,true) => "part of the old house", (Growth.Role,false) => "parts of the old house",
            (Footholds.Role,true) => "block to stand on", (Footholds.Role,false) => "blocks to stand on",
            ("mold",_) => "ingot mold", ("oven",_) => "clay oven", _ => more.TryGetValue(role,out var part) ? count==1 ? part.One : part.Many : role
        };
        // What the player can put in the chest for it.
        internal static string Example(string role) => role switch
        {
            "wall" => "such as cobblestone, planks or logs", Footholds.Role => "such as cobblestone, planks or packed dirt", "earth" => "such as soil or packed dirt", "window" or "glass" => "such as plain glass", "roof" => "such as thatch roofing",
            "ridge" or "valley" or "hip" => "of the same material as the roof", "woodfloor" => "such as planks", "stonefloor" => "such as cobblestone", _ => ""
        };
    }

    // What the builder takes out of the chest for the next part of the work. Used says what each part is made of from
    // then on, and Lacks how much is not in the chest for the whole building.
    internal sealed record Load(Dictionary<string,int> Goods,Dictionary<string,string> Used,Dictionary<string,int> Lacks)
    {
        const int Slots=6; // Of their pack. Whoever lays a floor has the earth to carry too.
        const string Closed="pane"; // In Used when they close windows with wall blocks, because there is not enough glass.
        internal Dictionary<string,string> Kinds {get;private init;} // What is in the chest for the parts that are still to come.
        internal Dictionary<string,int> Left {get;private init;} // What nothing of this building takes, also not later. (#528)
        internal string First {get;private init;} // What the next part is that they have nothing for. All that comes after it waits. (#853)
        internal int Spoil {get;private init;} // Earth that they still dig out there themselves, beside what fills a hollow. (#689)

        // The parts come in the order in which they are built. Where something is missing for the walls or the roof they stop,
        // because what comes after it may have to lean on it, or be in the way. Furniture can wait for a later round.
        internal static Load Of(IEnumerable<Piece> missing,IReadOnlyDictionary<string,string> used,IReadOnlyDictionary<string,int> chest,
            System.Func<string,int> stack,IReadOnlyDictionary<string,string[]> style=null,int? soil=null,System.Func<string,bool> grows=null,int most=int.MaxValue,bool kept=false,bool keepGlass=false)
        {
            missing=missing.ToArray();
            var need=missing.GroupBy(p=>p.Kind).ToDictionary(g=>g.Key,g=>g.Count());
            var goods=new Dictionary<string,int>();
            var made=new Dictionary<string,string>(used);
            var (lacks,meant)=(new Dictionary<string,int>(),new Dictionary<string,string>()); // Meant: what they would take if there was more of it. A camp only means what it can make more of.
            var panes=new Dictionary<string,string>(); // What windows are made of as long as there is some. It settles nothing, because glass may run out.
            var left=new Dictionary<string,int>(chest);
            bool full=false, digs=false, closes=false; string first=null;
            int spoil=soil ?? missing.Count(p=>p.Digs); // Earth that they will have when they have dug.
            bool bare=false; // Something is missing for the floor. Furniture waits for it, or nobody gets to the last corner any more.
            var kinds=new HashSet<string>(); // What they take along for the house itself, and not to stand on it.
            int stood=0; // How many blocks they take along to stand on.
            int parts=0; // Most: so many of them at one time, when others build here too. (#349)
            bool Carried(Dictionary<string,int> pack) => pack.Sum(g=>(g.Value+stack(g.Key)-1)/stack(g.Key))<=Slots-(digs ? 1 : 0);
            foreach (var piece in missing.OrderBy(p=>kept ? 0 : p.Stage)) // Kept: they keep to the order in which the parts come here. (#524)
            {
                bool dug=digs;
                // A wall closes the opening of a window as long as nobody makes glass, except in a greenhouse (#581).
                var takes=(!keepGlass && Material.Pane(piece.Role) && Choose(piece.Role)==null ? new[] {("wall",1,true)} : Material.Takes(piece.Kind))
                    .Select(t=>(Role:t.Item1,Count:t.Item2,Code:Choose(t.Item1))).ToArray();
                var missed=takes.Where(t=>t.Code==null || left.GetValueOrDefault(t.Code)<t.Count).ToArray();
                // Packed dirt may be meant for the walls, so what they dig out comes first.
                if (piece.Role=="earth" && spoil>0 && (missed.Length>0 || !Loose(takes[0].Code))) { spoil--; full=true; continue; }
                foreach (var (role,count,code) in missed) { lacks[role]=lacks.GetValueOrDefault(role)+count; if (code!=null && grows?.Invoke(code)!=false) meant[role]=code; }
                if (missed.Length>0) { if (!full && !piece.Last) first=missed[0].Role; full|=!piece.Last; bare|=piece.Floor; continue; }
                if (piece.Role=="winch" && lacks.ContainsKey("bars")) continue; // #662
                var more=new Dictionary<string,int>(goods);
                foreach (var (role,count,code) in takes)
                {
                    left[code]-=count;
                    if (role==Footholds.Role) stood+=count;
                    if (Material.Pane(role)) panes[role]=code; // #704. Keep glass protected in Kinds without settling it in Used.
                    else if (role!=Footholds.Role && role!="earth") made[role]=code; // They stand on anything.
                    more[code]=more.GetValueOrDefault(code)+count;
                }
                if (full || bare && piece.Last && !piece.Floor) continue;
                digs|=piece.Floor || piece.Clears;
                if (Carried(more)) { goods=more; full|=++parts>=most; closes|=!keepGlass && Material.Pane(piece.Role) && takes[0].Role=="wall"; kinds.UnionWith(takes.Where(t=>t.Role!=Footholds.Role && t.Role!="earth").Select(t=>t.Code)); } else (full,digs)=(true,dug);
            }
            // Nothing is settled about what they do not take along.
            var settled=made.Where(m=>m.Key!=Closed && (used.ContainsKey(m.Key) || kinds.Contains(m.Value))).ToDictionary(m=>m.Key,m=>m.Value);
            if (closes) settled[Closed]=made["wall"];
            return new(goods,settled,lacks) {First=first,Spoil=spoil,Left=left,Kinds=panes.Concat(meant).Concat(made).GroupBy(k=>k.Key).ToDictionary(k=>k.Key,k=>k.Last().Value)};

            // What is left of it when everything else stands.
            int Over(string code) => chest.GetValueOrDefault(code)-need.Where(n=>n.Key!=Footholds.Role).Sum(n=>Material.Takes(n.Key).Where(t=>Choose(t.Item1)==code).Sum(t=>t.Item2)*n.Value);
            // What nobody else has asked for yet.
            int Free(string code) => chest.GetValueOrDefault(code)-made.Where(m=>m.Value==code).Sum(m=>need.GetValueOrDefault(m.Key));
            // The kind that was used before, or what the style asks for when there is enough of it, or the one that there is
            // most of. A ridge is made of the same as the roof.
            string Choose(string kind,int count=0)
            {
                if (made.TryGetValue(kind,out string before)) return before;
                count=Math.Max(count,need.GetValueOrDefault(kind));
                // #308. Rather nothing that the house itself still needs all of. Such a block would be missing at the end.
                if (kind==Footholds.Role) return left.Where(c=>c.Value>0 && Material.Fits(kind,c.Key)).OrderByDescending(c=>Over(c.Key)>stood).ThenByDescending(c=>c.Value).ThenBy(c=>c.Key,StringComparer.Ordinal).Select(c=>c.Key).FirstOrDefault();
                string role=kind.Split('.')[0];
                string roof=role is "ridge" or "valley" or "hip" or "tip" or "lowroof" && made.TryGetValue("roof",out string r) ? r.Split('-')[1] : null;
                bool Goes(string what,string code) => left.GetValueOrDefault(code)>0 && Material.Fits(what,code) && (roof==null || code.Split('-')[1]==roof);
                var likes=style?.GetValueOrDefault(kind) ?? style?.GetValueOrDefault(role) ?? Array.Empty<string>();
                // #599. The earth for a bank comes out of its ditch. As long as they dig, or when there is enough soil for it, they take no logs instead.
                if (likes.Length>0 && likes[0]==Handwork.Packed && grows?.Invoke(Handwork.Packed)==true && Free(Handwork.Packed) is var packed && packed<count && (missing.Any(p=>p.Digs) || packed+Handwork.Loam(left)>=count)) return null;
                // #689. A wall that is meant to be of logs is of logs, also when the boards for the floor lie there already. Where there are no more trees there are no boards either.
                if (kind=="wall" && grows!=null && likes.Length>0 && likes[0]==Handwork.Logs) return left.Keys.Where(c=>Material.Like(c,Handwork.Logs) && Free(c)>0).OrderByDescending(Free).ThenBy(c=>c,StringComparer.Ordinal).FirstOrDefault();
                foreach (string like in likes)
                    if (left.Keys.Where(c=>Material.Like(c,like) && Goes(role,c) && Free(c)>=count).OrderByDescending(Free).ThenBy(c=>c,StringComparer.Ordinal).FirstOrDefault() is { } liked) return liked;
                // Then a corner or a base is made of the same as the rest of the wall.
                if (kind!=role) return Choose(role,count);
                // #302. Where they gather everything themselves, a log makes three walls of boards, or only one as it is. And they
                // begin with nothing that runs out before the end, such as the planks of a ruin.
                // What is of logs in any case, such as beams, they do not wait for boards for. A gable is of the same as the
                // rest of the wall, so what runs out has to be enough for both. (#354)
                bool Lasts(string what,string code) => grows==null || what=="earth" || (Material.Kinds(what).FirstOrDefault()==Handwork.Logs || !Material.Like(code,Handwork.Logs)) &&
                    (grows(code) || Free(code)>=Math.Max(count,need.Where(n=>n.Key==what || Follows(n.Key,what) && !made.ContainsKey(n.Key) && style?.ContainsKey(n.Key)!=true).Sum(n=>n.Value)));
                string Most(string what) => left.Where(c=>Goes(what,c.Key) && Lasts(what,c.Key))
                    .OrderByDescending(c=>what=="earth" && Loose(c.Key)).ThenByDescending(c=>c.Value).ThenBy(c=>c.Key,StringComparer.Ordinal).Select(c=>c.Key).FirstOrDefault();
                // Any floor is better than earth.
                return Most(role) ?? (role=="woodfloor" ? Most("stonefloor") : role=="stonefloor" ? Most("woodfloor") : null);
            }
        }

        // A corner or a gable of this part, which is of the same when it has nothing of its own.
        static bool Follows(string kind,string role) => kind.StartsWith(role+".",StringComparison.Ordinal);
        // #354. Whether there is not enough of what this part is made of, for itself or for what is made of the same.
        internal bool Short(string part,IReadOnlyDictionary<string,string> used) => Lacks.ContainsKey(part) || Lacks.Keys.Any(k=>Follows(k,part) && !used.ContainsKey(k));

        // #308. They stand on a block that the next part is made of, and there is no other one left. When there is something else to
        // stand on, they bring that, and swap it at the site. Standing: what the blocks that they stand on are made of.
        internal static Load OrSwap(IReadOnlyDictionary<string,int> chest,(Cell At,string Code)[] standing,Piece[] missing,System.Func<IReadOnlyDictionary<string,int>,int,Load> of,System.Func<Cell,bool> comes,System.Func<Cell[],Cell[]> unbury=null)
        {
            var now=of(chest,standing.Length);
            if (now.Goods.Count>0 || now.Lacks.Count==0) return now;
            foreach (string code in standing.Select(s=>s.Code).Distinct())
            {
                var then=of(new Dictionary<string,int>(chest) {[code]=chest.GetValueOrDefault(code)+1},standing.Length-1);
                if (then.Goods.GetValueOrDefault(code)!=1 || Stand(missing,then.Goods,then.Used,code)==null || !standing.Any(s=>s.Code==code && comes(s.At))) continue;
                then.Goods.Remove(code);
                return then;
            }
            if (unbury!=null)
                foreach (string code in standing.Select(s=>s.Code).Distinct())
                {
                    var then=of(new Dictionary<string,int>(chest) {[code]=chest.GetValueOrDefault(code)+1},standing.Length-1);
                    if (then.Goods.GetValueOrDefault(code)!=1 || Stand(missing,then.Goods,then.Used,code) is not { } spare) continue;
                    var targets=standing.Where(s=>s.Code==code).Select(s=>s.At).ToArray();
                    if (unbury(targets) is not { Length: >0 } path) continue;
                    var byCell=standing.ToDictionary(s=>s.At,s=>s.Code);
                    int types=path.Select(c=>byCell[c]).Append(spare).Distinct().Count();
                    if (types>Slots) continue;
                    return then with { Goods=new Dictionary<string,int> {[spare]=1} };
                }
            return now;
        }

        // Which of the blocks that they stand on they take away for the next part. Comes: whether they can take that one away, and still
        // get back. Others may stand on it, and they need those to come down. (#344) They have another one with them.
        internal static Cell? Swap(IEnumerable<(Cell At,string Code)> standing,Piece[] missing,IReadOnlyDictionary<string,int> pack,IReadOnlyDictionary<string,string> used,System.Func<Cell,bool> comes)
        {
            foreach (var (at,code) in standing.OrderByDescending(s=>s.At.Y))
                if (!pack.ContainsKey(code) && comes(at) && Stand(missing,new Dictionary<string,int>(pack) {[code]=1},used,code)!=null) return at;
            return null;
        }

        // #829. Ordered peel sequence to recover a needed foothold block buried beneath higher footholds.
        internal static Cell[] SwapPath(IEnumerable<(Cell At,string Code)> standing,Piece[] missing,IReadOnlyDictionary<string,int> pack,IReadOnlyDictionary<string,string> used,System.Func<Cell[],Cell[]> unbury)
        {
            var list=standing.ToArray();
            foreach (string code in list.Select(s=>s.Code).Distinct())
            {
                if (pack.ContainsKey(code)) continue;
                if (Stand(missing,new Dictionary<string,int>(pack) {[code]=1},used,code)==null) continue;
                var targets=list.Where(s=>s.Code==code).Select(s=>s.At).ToArray();
                if (unbury(targets) is { Length: >0 } path) return path;
            }
            return null;
        }

        // What of their pack they put down to stand on, so that the next part can still come after it. Without that and with
        // nothing else: anything. Where a roof is of earth the house needs all that they carry, and then earth is the first again,
        // because there is always more of it. But: what it must not be, and then only something that leaves enough.
        internal static string Stand(Piece[] missing,IReadOnlyDictionary<string,int> pack,IReadOnlyDictionary<string,string> used,string but=null)
        {
            bool Leaves(string code) => new Dictionary<string,int>(pack) {[code]=pack[code]-1} is var rest && Usable(missing,p=>For(p,rest,used)!=null).Any();
            var fit=pack.Where(g=>g.Value>0 && g.Key!=but && Material.Fits(Footholds.Role,g.Key)).Select(g=>g.Key).OrderBy(used.Values.Contains).ThenByDescending(c=>Material.Fits("earth",c)).ToArray();
            return fit.FirstOrDefault(Leaves) ?? (but==null ? fit.FirstOrDefault() : null);
        }

        // #518. What the game has, with the stone of the ground there and the wood of the trees around first. Coral and old grey boards come last.
        internal static string[] Local(IEnumerable<string> sold,string rock,string wood) => sold.OrderBy(code=>code.Split('-') is var parts &&
            (rock!=null && parts.Contains(rock) || wood!=null && parts.Contains(wood)) ? 0 : parts.Contains("coral") || parts.Contains("aged") ? 2 : 1).ToArray();

        // What a camp brings along for its first house. For each part something that it can be made of: what the style asks for
        // first, or else what the game has. In the order in which the house needs it, after some earth to stand on. First what it
        // takes until the walls and the roof stand: beds and shelves in the way of the last roof blocks would hold up the whole
        // house. Spoil: how much earth they dig out themselves. None: for what the game has nothing. Made: what each part is made
        // of. The builder keeps to that, or the blocks for the floor end up in a wall and nothing is left for the floor (#226).
        internal static (Dictionary<string,int> First,Dictionary<string,int> Then,Dictionary<string,string> Made) Brought(Plan plan,Piece[] order,int spoil,string[] sold,out string[] none,IReadOnlyDictionary<string,string> used=null)
        {
            var goods=new Dictionary<string,int> {["packeddirt"]=24}; var after=new Dictionary<string,int>(); var made=new Dictionary<string,string>(used ?? new Dictionary<string,string>());
            string One(string kind)
            {
                if (made.TryGetValue(kind,out string known)) return known;
                string role=kind.Split('.')[0];
                string roof=role is "ridge" or "valley" or "hip" or "tip" or "lowroof" ? One("roof")?.Split('-')[1] : null;
                bool Goes(string code) => Material.Fits(role,code) && (roof==null || code.Split('-')[1]==roof);
                foreach (string like in plan.Style?.GetValueOrDefault(kind) ?? plan.Style?.GetValueOrDefault(role) ?? System.Array.Empty<string>())
                    if (sold.FirstOrDefault(c=>Material.Like(c,like) && Goes(c)) is { } liked) return made[kind]=liked;
                return made[kind]=kind!=role ? One(role) : sold.FirstOrDefault(Goes);
            }
            int stands=System.Array.FindLastIndex(order,p=>Material.Frame(p.Role) || p.Floor);
            for (int i=0;i<order.Length;i++)
            {
                if (order[i].Role=="earth" && spoil-->0) continue;
                var pile=i<=stands ? goods : after;
                foreach (var t in Material.Takes(order[i].Kind))
                    if (One(t.Role) is { } code) pile[code]=pile.GetValueOrDefault(code)+t.Count;
            }
            none=made.Where(m=>m.Value==null).Select(m=>m.Key).ToArray();
            return (goods,after,made.Where(m=>m.Value!=null && !Material.Pane(m.Key) && m.Key!=Footholds.Role && m.Key!="earth").ToDictionary(m=>m.Key,m=>m.Value));
        }

        static bool Loose(string code) => code.StartsWith("soil-",StringComparison.Ordinal);

        // Which of the things in their pack is right for this part, or null. When the player helped, something is left over
        // that would fit elsewhere too. It does not become a part that they have not thought about yet.
        internal static string For(Piece piece,IReadOnlyDictionary<string,int> pack,IReadOnlyDictionary<string,string> used)
        {
            string Of(string kind) => pack.Where(g=>g.Value>0 && (used.TryGetValue(kind,out string code) ? g.Key==code :
                (Material.Pane(kind) || kind==Footholds.Role || kind=="earth") && Material.Fits(kind,g.Key))).OrderByDescending(g=>kind=="earth" && Loose(g.Key)).Select(g=>g.Key).FirstOrDefault();
            var takes=Material.Takes(piece.Kind);
            if (takes.Length==0) return null;
            if (takes.Any(t=>Of(t.Role) is not { } code || pack[code]<t.Count)) return Material.Pane(piece.Role) && used.ContainsKey(Closed) ? Of("wall") : null;
            return Of(takes[0].Role);
        }

        // Takes what this part is made of out of the pack. False when it is not all there, and then nothing changes. (#349)
        internal static bool Spend(Piece piece,Dictionary<string,int> pack,IReadOnlyDictionary<string,string> used)
        {
            if (For(piece,pack,used) is not { } first) return false;
            var takes=Material.Takes(piece.Kind);
            for (int n=0;n<takes.Length;n++)
            {
                string code=n==0 ? first : used.TryGetValue(takes[n].Role,out string known) ? known : pack.Keys.FirstOrDefault(c=>pack[c]>=takes[n].Count && Material.Fits(takes[n].Role,c));
                if (code!=null && (pack[code]-=takes[n].Count)<=0) pack.Remove(code);
            }
            return true;
        }

        // #662. A winch looks for its bars as soon as it stands, and then it knows how large the gate is. So the last bar comes before it.
        internal static bool Early(Piece piece,IEnumerable<Piece> missing) => piece.Role=="winch" && missing.Any(p=>p.Role=="bars");

        // The parts that can come now with what is in their pack, the next one first. They keep to the order for the same
        // reason as above. Furniture waits for the whole floor. Lost says that somebody else built where a floor should be.
        // Then nothing waits for that one.
        internal static IEnumerable<Piece> Usable(IEnumerable<Piece> missing,System.Func<Piece,bool> can,System.Func<Piece,bool> lost=null,bool kept=false)
        {
            bool bare=false;
            foreach (var piece in missing.OrderBy(p=>kept ? 0 : p.Stage))
                if (bare && piece.Last && !piece.Floor) yield break;
                else if (can(piece)) yield return piece;
                else if (piece.Floor) bare|=lost?.Invoke(piece)!=true;
                else if (!piece.Last) yield break;
        }

        // True when the next thing to do takes nothing along: a part that goes, with every block there that they stand on for it.
        internal static bool Bare(int[] order,Plan plan,Piece[] missing,IEnumerable<Cell> standing) =>
            !Footholds.Due(order,plan,missing).Except(standing).Any() && Usable(missing,p=>p.Clears,null,PondPlan.InRows(plan.Name)).Any();

        // In words, with the name of the block where it has to match.
        internal string Wanting(System.Func<string,string> name)
        {
            // Someone who reads this does not have to know the corners from the rest.
            var sums=Lacks.GroupBy(l=>(Role:l.Key.Split('.')[0],Code:Kinds.GetValueOrDefault(l.Key))).Select(g=>(Key:g.Key.Role,g.Key.Code,Value:g.Sum(l=>l.Value))).ToArray();
            var words=sums.Select(l=>$"{l.Value} {Material.Name(l.Key,l.Value)}"+(l.Code!=null ? $" ({name(l.Code)})" :
                Material.Example(l.Key) is {Length: >0} such ? " "+such : "")).ToArray();
            return List(words);
        }
        internal static string List(IEnumerable<string> all) => all.ToArray() is {Length: >1} words ? string.Join(", ",words[..^1])+" and "+words[^1] : all.FirstOrDefault() ?? "";
    }
}
