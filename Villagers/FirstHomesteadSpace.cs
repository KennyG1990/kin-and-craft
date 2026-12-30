using System;
using System.Linq;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // #801. Cutting grass and digging soil yield one kind of material.
        // Loose finds can include other goods, so keep the empty-slot rule there.
        static int BasketTrip(Stock[] slots,string code,int count,int stack)
        {
            if (slots is not {Length:8} || count<=0 || stack<=0) return 0;
            int empty=slots.Count(s=>s.Code==null);
            if (code!=Handwork.Grass && !Handwork.Earth(code)) return empty>0 ? count : 0;
            var key=Codes.Full(code);
            long room=(long)empty*stack;
            foreach (var slot in slots)
                if (slot.Code==key && slot.Holds==null && slot.Count>0 && slot.Count<stack)
                    room+=Math.Clamp(slot.Room,0,stack-slot.Count);
            return (int)Math.Min(count,room);
        }

        // Count only space guaranteed by this order. When the recipe takes
        // a whole ingredient stack, its slot is free for the product. Never
        // count the tools on the bench or another worker's future withdrawal.
        static bool BasketCraft(Stock[] slots,Handwork.Step step,int stack)
        {
            if (slots is not {Length:8} || stack<=0 || step.Times is <1 or >64) return false;
            var recipe=step.Work;
            long room=slots.Sum(s=>s.Code==null ? (long)stack :
                s.Code==Codes.Full(recipe.Makes) && s.Holds==null ? Math.Max(0,s.Room) : 0);
            foreach (var group in recipe.From.GroupBy(f=>Codes.Full(f.Code)))
            {
                int need=step.Times*group.Sum(f=>f.Count);
                var items=slots.Where(s=>s.Code==group.Key && s.Holds==null).ToArray();
                int have=items.Sum(s=>s.Count);
                if (have<need) return false;
                if (have==need && group.Key!=Codes.Full(recipe.Makes)) room+=(long)items.Length*stack;
            }
            return room>=(long)recipe.Count*step.Times;
        }
    }
}
