using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VillageSample
{
    // Compare with the last accepted order, even after it settles. A delayed retry must never use up another
    // batch. Permission remains a separate check.
    internal static class OrderRequest
    {
        internal static bool Matches(string current,string previous) =>
            current=="" ? previous==null : Guid.TryParseExact(current,"N",out _) && current==previous;
    }

    internal sealed record Fallen(long Id,string Code,int Count);

    // #155. What a villager remembers of a running trade order. It is saved with them and changes in the same
    // moment as the goods, so that they can go on after the game was closed or something went wrong.
    internal sealed partial record OrderNote(string Duty,string Ticket,string Stage,Dictionary<string,Site> Places,Dictionary<string,int> Counts)
    {
        public bool Done {get;init;} // Delivered. Only the simulation may not know yet.
        public bool More {get;init;} // A new bloomery or fresh water comes first.
        public int[] Slots {get;init;} // Where the goods lay in their chests, in the order of the trade.
        public string Wood {get;init;}
        public Site[] Tree {get;init;}
        public Fallen[] Drops {get;init;}
        public string House {get;init;}
        public Parcel[] Carries {get;init;} // #187. Only a side job, with this to carry. It comes from the store of Whose.
        public string Whose {get;init;}
        public string Makes {get;init;} // #302. What they make of it.
        public string Vessel {get;init;} // #800, #817. Canonical blue-clay vessel identity for potter orders.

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
                if (note is not {Stage:not null,Places:not null,Counts:not null} || !Trade.All.TryGetValue(note.Duty??"",out var trade) ||
                    !Guid.TryParseExact(note.Ticket,"N",out _)) return null;
                if (note.Aside) return (note.Carries?.Length!=0 || note.Mines || note.Stalks || note.Fishes || note.Makes!=null) && Society.Actions.SitesOf(note.Job).All(note.Places.ContainsKey) ? note : null;
                // Before #158 the goods lay in the first slots, in the order of the trade. The fifth slot held bricks or water.
                note=note.Slots!=null ? note : note with {Slots=note.Duty=="smith" ? new[] {0,1,2,3,4,5,0,1} : new[] {0,1,2,3,4}};
                return note.Slots.Length>=trade.Goods.Length ? note : null;
            }
            catch (JsonException) { return null; }
        }

        // Where the goods in one slot of the pack belong. Null for something they made. The slot is -1 when they
        // brought it along, and then any slot of that chest will do.
        internal (string Site,int Slot)? Home(int carried,string code)
        {
            if (Furnishes || Helps) return ("supply",-1);
            if (Gathers) return (Fishes && Netting.Is(code) || Stalks && code.StartsWith(Slaughters ? "game:knife-" : "game:spear-") || Mines && (code.StartsWith("game:pickaxe-") || code.StartsWith("game:hammer-") || code.StartsWith("game:torch-")) ? "tools" : "store",-1);
            if (Carries!=null) return Carries.Any(g=>g.Code==code) ? (Job.Operations[0].site,-1) : null;
            if (Duty=="potter" && More && code=="game:"+Firebricks.RawBrick) return ("supply",Slots[0]);
            var goods=Trade.All[Duty].Goods;
            int i=Array.FindIndex(goods,g=>Codes.Full(g.Code)==code || g.Or!=null && Codes.Full(g.Or)==code); // #303
            // The smith makes the same kind of hammer that they borrowed.
            return i<0 || (Duty=="smith" && code=="game:hammer-copper" && carried!=0) ? null : (goods[i].Place,Slots[i]);
        }

        // The next slot of the pack to empty, or -1. A smith keeps a complete set of tools for the next order.
        internal int NextToPutAway(IReadOnlyList<string> pack)
        {
            bool keeps=Duty=="smith" && pack.Count==6 && Count("creativeTools")!=1;
            for (int i=3;keeps && i<6;i++) keeps=pack[i]==Codes.Full(Trade.All["smith"].Goods[i].Code);
            for (int i=0;i<(keeps ? 3 : pack.Count);i++) if (pack[i]!=null) return i;
            return -1;
        }

        // #831. Whether a stack in the pack came from virtual Creative inputs and must be discarded
        // on abort rather than leaked into real chests.
        internal bool VirtualInput(int slot,string code)
        {
            if (Count("creative")!=1 || string.IsNullOrEmpty(code) || House!=null) return false;
            if (Makes==Garden.Work)
            {
                string shortCode=Codes.Short(code);
                return shortCode.StartsWith("seeds-",StringComparison.Ordinal) || shortCode==Garden.Tool;
            }
            if (Aside)
                // What they have made of it is theirs. The same with charcoal out of the pit.
                return Carries!=null && Codes.Short(code)!=Makes && code!="game:"+Coal.Good && Carries.Any(g=>g.Code==code);
            if (Duty=="potter" && More && code=="game:"+Firebricks.RawBrick)
                return true;
            if (Duty=="glass" && More && code=="game:"+Glazing.Brick)
                return Stage is "take_bricks" or "craft_base" or "craft_chimney" or "place_base" or "place_chimney";
            if (!Trade.All.TryGetValue(Duty ?? "",out var trade)) return false;
            if (Duty=="smith" && slot is >=3 and <=5 && Count("creativeTools")!=1) return false;
            if (Duty=="smith" && code=="game:hammer-copper" && slot!=0) return false;
            return trade.Goods.Any(g=>g.Count>0 && (Codes.Full(g.Code)==code || g.Or!=null && Codes.Full(g.Or)==code));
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
        internal bool Twice => failures>1; // A second try changed nothing.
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
