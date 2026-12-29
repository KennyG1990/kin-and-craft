using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #545. Something that people do in their free hours, and how much it gives them of what they miss: company, play, calm and faith.
    // Which one somebody chooses is up to the simulation. Here is only what there is to choose from.
    internal sealed record Pastime(string Code,int Company=0,int Play=0,int Calm=0,int Faith=0)
    {
        internal const int Full=1000; // Of each. All numbers here are out of this.
        internal const double Lasts=.6; // Hours. A bit less than two fit into an evening of an hour and a half.
        // What somebody loses of each in a quarter of an hour. Company is what they miss first.
        internal static readonly (string Need,int Weight,int Loses)[] Needs={ ("company",3,7), ("play",2,5), ("calm",2,5), ("faith",2,3) };

        internal static readonly Pastime[] All=
        {
            new("fire",Company:250,Calm:250),
            new("talk",Company:500),
            new("walk",Calm:450),
            new("stroll",Company:250,Calm:300),
            new("dance",Company:200,Play:550),
            new("stones",Play:450,Calm:100),
            new("child",Company:200,Play:400),
            new("animal",Company:100,Play:100,Calm:350),
            new("view",Calm:550),
            new("prayer",Calm:150,Faith:650),
        };
        internal (string Need,int Gives)[] Gives => new[] {("company",Company),("play",Play),("calm",Calm),("faith",Faith)}.Where(g=>g.Item2>0).ToArray();
        internal static Pastime Of(string code) => All.FirstOrDefault(p=>p.Code==code);
        // Two people do these together.
        internal static bool Pair(string code) => code is "talk" or "stroll";

        // How much somebody likes each of them, from -100 to 100: from their character, from what they believe in, and by taste. The same person always
        // likes the same.
        internal static Dictionary<string,int> Likes(string identity,IReadOnlyCollection<string> traits,string faith)
        {
            var likes=new Dictionary<string,int>();
            foreach (var p in All)
            {
                int now=TraitList.Draw(identity,"pastime-"+p.Code).Next(-45,46);
                foreach (string trait in traits)
                    now+=(trait,p.Code) switch
                    {
                        ("friendly","talk" or "stroll" or "fire" or "dance")=>40,
                        ("gruff","talk" or "stroll" or "dance" or "child")=>-60,
                        ("gruff","walk" or "view" or "animal" or "stones")=>35,
                        ("quick","walk" or "stones" or "dance")=>30,
                        ("slow","walk" or "dance")=>-30,
                        ("slow","fire" or "view")=>20,
                        ("easygoing","fire" or "view" or "talk")=>30,
                        ("hardworking","stones" or "animal" or "walk")=>20,
                        ("nightowl","dance" or "fire")=>30,
                        ("earlyriser","dance")=>-30,
                        _=>0
                    };
                now+=(faith,p.Code) switch
                {
                    (_,"prayer") when faith is null or "none"=>-200,
                    ("hearth","fire" or "child")=>30, ("grove","walk" or "animal")=>30, ("road","walk" or "stroll")=>30, ("lights","view" or "dance")=>30,
                    ("bell" or "makers" or "hearth" or "grove" or "road" or "lights","prayer")=>30,
                    _=>0
                };
                likes[p.Code]=Math.Clamp(now,-100,100);
            }
            return likes;
        }
        // Some never pray. For the rest they need reasons, and they like it more or less.
        internal static bool Never(string code,string faith) => code=="prayer" && faith is null or "none";

        // Where people of one belief go when they want to be alone with it.
        internal static string Shrine(string faith) => faith switch { "hearth"=>"fire", "grove"=>"tree", _=>"alone" };

        // Nobody wants the same again right away. In a village with only one or two things to do they take what there is.
        internal static string[] Fresh(IEnumerable<string> offers,IReadOnlyCollection<string> before)
        {
            var all=offers.ToArray();
            return all.Except(before.TakeLast(all.Length>4 ? 2 : all.Length>2 ? 1 : 0)).ToArray();
        }
    }
}
