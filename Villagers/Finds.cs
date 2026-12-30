using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #318. What lies around in the land or comes to its surface, by the names of the game. Goods is what somebody gets for it.
    // Each: seconds for one piece. Lays: how much of one kind a camp lays by. Least: fewer in one place are not worth the walk.
    internal sealed record Find(string Blocks,string Goods,string Doing,string Did,string Moves,float Each,int Trip,int Lays,int Least=1)
    {
        public bool Digs {get;init;} // It is the ground itself.
        public bool Eaten {get;init;} // #472. Food, as it is.
        public bool Ripens {get;init;} // Only when it is ripe, and it stays.
        public bool Grown {get;init;} // #486. Out of a bed, with the seeds for the next one.
        public int Gives {get;init;}=1; // So many pieces of it, or more.
        public bool Again {get;init;} // The root stays in the ground.
        public bool Dear {get;init;} // They go for a single piece of it, because it also tells them where to dig.

        // #443. What they lay by has to be worth the walk: room for a load of it, and more than a piece or two on the way.
        internal const int Load=8, Few=3;
        internal bool Worth(int lack,int lies) => Dear ? lack>0 && lies>0 : lack>=Load && lies>=Few;

        internal static readonly Find Straw=new("tallgrass-",Handwork.Grass,"Cutting dry grass","cut","balanced-knife-cutgrass",1.5f,128,0,4);
        static readonly Find Earth=new("soil-","soil-*-none","Digging earth","dug up","balanced-mattock-till",2,64,0,12) {Digs=true};
        internal static readonly Find[] All=
        {
            Straw,
            new("looseores-","nugget-*","Picking up ore","picked up","balanced-tinkering-floor",1.5f,32,64) {Dear=true},
            new("looseores-","ore-*","Picking up ore","picked up","balanced-tinkering-floor",1.5f,32,32) {Dear=true},
            new("rawclay-","clay-*","Digging clay","dug up","balanced-mattock-till",3,64,128) {Digs=true},
            Earth, // #689. For walls of cob and roofs of sod.
            Earth with { Blocks="forestfloor-" }, // #789. Match the actual soil drop and retain the same digging restrictions.
            new("looseboulders-","stone-*","Picking up stones","picked up","balanced-tinkering-floor",3,64,128) {Gives=4},
            new("looseflints-","flint","Picking up flint","picked up","balanced-tinkering-floor",1.5f,16,32),
            new("loosestones-","stone-*","Picking up stones","picked up","balanced-tinkering-floor",1.5f,64,128),
            new("loosestick-","stick","Gathering sticks","gathered","balanced-tinkering-floor",1.5f,32,64),
            // #425. For rope. It lies by the water, and grows again where somebody has cut it.
            new("tallplant-coopersreed-","cattailtops","Cutting reeds","cut","balanced-knife-cutgrass",2,64,0) {Again=true},
            new("tallplant-papyrus-","papyrustops","Cutting papyrus","cut","balanced-knife-cutgrass",2,64,0) {Again=true},
            new("fruitingbush-wild-","fruit-*","Picking berries","picked","balanced-tinkering-floor",3,32,0) {Eaten=true,Ripens=true},
            new("mushroom-","mushroom-*","Picking mushrooms","picked","balanced-tinkering-floor",1.5f,24,0) {Eaten=true},
            new("crop-","vegetable-*","Harvesting vegetables","harvested","balanced-tinkering-floor",2,96,0) {Eaten=true,Grown=true},
            // #620
            new("crop-","grain-*","Harvesting grain","harvested","balanced-knife-cutgrass",2,128,0) {Eaten=true,Grown=true},
            new("crop-","legume-*","Harvesting beans","harvested","balanced-tinkering-floor",2,96,0) {Eaten=true,Grown=true}
        };

        // #452. It does not lie in the land, so nobody comes across it.
        internal const string Bedding="bed-hay-head-north";
        internal static readonly Find Bed=new("bed-hay-head-",Bedding,"Taking up an old bed","took up","balanced-tinkering-floor",2,1,0);

        // #638. It lies in the pit where they burnt it.
        internal static readonly Find Coals=new("charcoalpile-",Coal.Good,"Taking out charcoal","took out","balanced-mattock-till",1.5f,32,0);

        // #622. What somebody left behind in an oven.
        internal static readonly Find Oven=new("clayoven-","bread-*","Emptying the oven","took out of the oven","balanced-tinkering-floor",2,1,0);

        // #673. A furnace that somebody left behind, with everything in it.
        internal static readonly Find Furnace=new("bloomerybase-","glass-*","Taking down the old furnace","took out of the old furnace","balanced-tinkering-floor",4,1,0);

        // By a block of the land that gives these goods, or by the goods alone.
        internal static Find Of(string block,string goods) => block.StartsWith("tallgrass-eaten",StringComparison.Ordinal) ? null :
            All.FirstOrDefault(f=>block.StartsWith(f.Blocks,StringComparison.Ordinal) && Material.Like(goods,f.Goods));
        internal static Find For(string goods) => goods==Bedding ? Bed : goods==Coal.Good ? Coals : All.FirstOrDefault(f=>Material.Like(goods,f.Goods));

        // How people call it. The game says "Nugget (Native copper)" and "Granite stone".
        internal static string Name(string goods,string game) =>
            goods==Handwork.Grass ? "dry grass" : goods=="nugget-nativecopper" ? "copper nuggets" : goods.StartsWith("nugget-",StringComparison.Ordinal) ? goods[7..]+" nuggets" :
            goods=="stick" ? "sticks" : goods.StartsWith("soil-",StringComparison.Ordinal) ? "earth" : game.ToLowerInvariant()+(goods.StartsWith("stone-",StringComparison.Ordinal) ? "s" : "");

        // Nobody digs a hole that they or somebody else cannot walk out of. Above: what stands on this level around the place, itself
        // first. All of it has to be free, so the ground around is nowhere higher than what they dig away. Beside: what lies around it.
        internal static bool Shallow(IEnumerable<bool> freeAbove,IEnumerable<bool> wetBeside) => freeAbove.All(f=>f) && !wetBeside.Any(w=>w);
    }
}
