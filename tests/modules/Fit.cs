using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace VillageSample.Library
{
    // #202. Whether an empty room is big enough for each trade that it names. Things are thrown at its walls until the check
    // accepts the workplace, so this only proves that there is a way. A villager who furnishes a room should do better.
    internal static class Fit
    {
        static readonly Dictionary<string,string[]> things=new()
        {
            ["builder"]=new[] {"chest"}, ["arborist"]=new[] {"chest","chest"}, ["weaver"]=new[] {"chest","chest","table","chair"}, ["carpenter"]=new[] {"chest","chest","table","table"},
            ["miller"]=new[] {"chest","chest","quern"}, ["cook"]=new[] {"chest","chest","firepit","table"}, ["baker"]=new[] {"chest","chest","oven","table"},
            ["smith"]=new[] {"chest","chest","anvil","forge","firepit","mold"}, ["glass"]=new[] {"chest","chest","bloomery"}, ["potter"]=new[] {"chest","chest","pit"}
        };
        internal static bool Knows(string trade) => things.ContainsKey(trade);

        // The module with everything in it, or null when no try was accepted.
        internal static string Furnish(string file,Module bare,string trade,Recipe recipe,Style[] styles,Shared shared,Blocks blocks,IReadOnlyDictionary<string,Module> modules,Random random,out int tries)
        {
            string text=File.ReadAllText(file);
            var floor=bare.Empty.Where(c=>c.Y==0 && !bare.Rim.Contains((c.X,c.Z))).ToArray();
            var doors=bare.Ports.Where(p=>p.Upright).SelectMany(p=>p.Cells.Select(c=>Dir.Step(c,Dir.Back(p.Side)))).ToHashSet();
            for (tries=1;tries<=400;tries++)
            {
                var json=JObject.Parse(text);
                json.Remove("empty"); json.Remove("trades");
                var signs=(JObject)json["signs"] ?? new JObject(); json["signs"]=signs;
                var map=json["levels"][0].Select(r=>((string)r).ToCharArray()).ToArray();
                var above=json["levels"].Count()>1 ? json["levels"][1].Select(r=>((string)r).ToCharArray()).ToArray() : null;
                var below=json["floor"]?.Select(r=>((string)r).ToCharArray()).ToArray() ?? map.Select(r=>r.Select(c=>c==' ' ? ' ' : '.').ToArray()).ToArray();
                var used=new HashSet<Cell>(doors); var holds=new JObject(); int letter=0; bool ok=true;
                foreach (string what in things[trade])
                {
                    var role=what=="pit" ? null : shared.Roles[what];
                    var places=(from c in floor where !used.Contains(c) from d in Dir.All
                                let front=Dir.Step(c,d) where floor.Contains(front) && !used.Contains(front)
                                where what!="pit" || below[c.Z][c.X]=='.' // Not into a stairway.
                                where what is "pit" or "anvil" or "quern" || !floor.Contains(Dir.Step(c,Dir.Back(d))) select (c,d,front)).ToArray();
                    if (places.Length==0) { ok=false; break; }
                    var (at,side,free)=places[random.Next(places.Length)];
                    used.Add(at); used.Add(free);
                    holds[what]=((int?)holds[what] ?? 0)+1;
                    if (what=="pit") { below[at.Z][at.X]='X'; continue; }
                    char sign="ABCDEFGHJKLMN"[letter++];
                    bool faces=role.Use=="front" || role.Blocks.Any(b=>b.Contains("{side}"));
                    signs[sign.ToString()]=faces ? $"{what} {side}" : what;
                    map[at.Z][at.X]=sign;
                    if (what=="bloomery" && above!=null) { signs["Z"]="flue"; above[at.Z][at.X]='Z'; }
                }
                if (!ok) continue;
                json["holds"]=holds;
                json["levels"][0]=new JArray(map.Select(r=>new string(r)));
                if (above!=null) json["levels"][1]=new JArray(above.Select(r=>new string(r)));
                if (things[trade].Contains("pit")) json["floor"]=new JArray(below.Select(r=>new string(r)));
                var all=modules.ToDictionary(m=>m.Key,m=>m.Value);
                all[bare.Name]=Module.Read(bare.Name,bare.Category,json.ToString(),shared);
                if (styles.All(s=>Check.Of(new Assembler(shared,all).Make(recipe with {Trade=trade},s),shared,blocks).Wrong.Length==0)) return json.ToString();
            }
            return null;
        }
    }
}
