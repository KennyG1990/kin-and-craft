using System;
using System.Collections.Generic;
using System.Text.Json;

namespace VillageSample
{
    internal sealed record Fallen(long Id,string Code,int Count);

    // #155. What a villager remembers of a running trade order. It is saved with them and changes in the same
    // moment as the goods, so that they can go on after the game was closed or something went wrong.
    internal sealed record OrderNote(string Duty,string Ticket,string Stage,Dictionary<string,Site> Places,Dictionary<string,int> Counts)
    {
        public bool Done {get;init;} // Delivered. Only the simulation may not know yet.
        public bool More {get;init;} // A new bloomery or fresh water comes first.
        public string Wood {get;init;}
        public Site[] Tree {get;init;}
        public Fallen[] Drops {get;init;}

        internal int Count(string name) => Counts.GetValueOrDefault(name);
        internal string Step => StepOf(Stage,Count("part"),Count("strokes"));
        internal static string StepOf(string stage,int part,int strokes) => $"{stage}/{part}/{strokes}";

        internal string Save() => JsonSerializer.Serialize(this);
        internal static OrderNote Load(string saved)
        {
            if (string.IsNullOrEmpty(saved)) return null;
            try
            {
                var note=JsonSerializer.Deserialize<OrderNote>(saved);
                return note is {Stage:not null,Places:not null,Counts:not null} && Supplies.ContainsKey(note.Duty??"") &&
                    Guid.TryParseExact(note.Ticket,"N",out _) ? note : null;
            }
            catch (JsonException) { return null; }
        }

        // The chest each trade takes its goods from, and what lies in which slot.
        static readonly Dictionary<string,(string Site,string[] Goods)> Supplies=new()
        {
            ["smith"]=("yard",new[]{"firewood","charcoal","nugget-nativecopper","firestarter","tongs","crucible-blue-fired"}),
            ["arborist"]=("tools",new[]{"axe-felling-copper"}),
            ["potter"]=("supply",new[]{"clay-blue","drygrass","stick","firewood","firestarter"}),
            ["glass"]=("supply",new[]{"ore-quartz","charcoal","firestarter","pickaxe-copper","burnedbrick-fire"}),
            ["cook"]=("supply",new[]{"claypot-blue-fired","bowl-blue-fired","grain-spelt","firewood","firestarter"}),
            ["baker"]=("supply",new[]{"flour-spelt","woodbucket","firewood","firestarter"})
        };

        // Where the goods in one slot of the pack came from. Null for something they made.
        internal (string Site,int Slot)? Home(int carried,string code)
        {
            if (Duty=="smith" && carried==0 && code=="game:hammer-copper") return ("bench",0);
            var (site,goods)=Supplies[Duty];
            int slot=Array.FindIndex(goods,g=>"game:"+g==code);
            return slot<0 ? null : (site,slot);
        }

        // The next slot of the pack to empty, or -1. A smith keeps a complete set of tools for the next order.
        internal int NextToPutAway(IReadOnlyList<string> pack)
        {
            bool keeps=Duty=="smith" && pack.Count==6;
            for (int i=3;keeps && i<6;i++) keeps=pack[i]=="game:"+Supplies["smith"].Goods[i];
            for (int i=0;i<(keeps ? 3 : pack.Count);i++) if (pack[i]!=null) return i;
            return -1;
        }
    }

    // How long a villager waits before trying again, and when they stop trying. Getting further starts it over.
    internal sealed class Patience
    {
        static readonly float[] Waits={5,10,20,40,60};
        string step;
        int failures;
        float wait;

        internal bool Exhausted => failures>Waits.Length;
        internal void Failed(string at)
        {
            if (at!=step) failures=0;
            step=at;
            wait=++failures<=Waits.Length ? Waits[failures-1] : Waits[0];
        }
        // It could not be ended either. Try once more, then try to end it again.
        internal void Stuck()
        {
            failures=Waits.Length;
            wait=Waits[^1];
        }
        internal void Hold() => wait=Waits[^1];
        internal bool Ready(float seconds) => (wait-=seconds)<=0;
    }
}
