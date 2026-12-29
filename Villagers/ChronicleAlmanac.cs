using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VillageSample
{
    // A lens over the single reply that opened the book. There is no second clock or archive.
    internal sealed partial class ChronicleBook
    {
        long? almanacDay;
        int returnPage;
        int MonthLength => Math.Max(1,capi.World.Calendar.DaysPerMonth);
        long DayOf(double hour) => (long)Math.Floor(hour/view.Day);
        long Today => DayOf(view.Now);
        string MonthName(long month) => Lang.Get("month-"+(EnumMonth)(month%12+1));

        void OpenDay(long day,int sheet=0)
        {
            if (view==null || day<0 || day>Today) return;
            almanacDay=day;
            Change(0,sheet,keepDate:true);
        }
        void FlipMonth(int step)
        {
            long start=(almanacDay.Value/MonthLength+step)*MonthLength;
            if (start<0 || start>Today) return;
            // Prefer the last marked day, otherwise open at the start of the month.
            var latest=view.Lines.FirstOrDefault(line=>DayOf(line.Hour)/MonthLength==start/MonthLength);
            OpenDay(latest==null ? start : DayOf(latest.Hour));
        }
        void Find(int id)
        {
            if (tab==0 && almanacDay.HasValue) returnPage=page;
            Change(1,Math.Max(0,Array.FindIndex(FamilyIndex(),p=>p.Ref==id))/6,id,true);
        }
        string TimeOf(double hour)
        {
            int minutes=(int)Math.Floor((hour-DayOf(hour)*view.Day)*60);
            return $"{minutes/60:00}:{minutes%60:00}";
        }

        EnumSeason Illustration(long month)
        {
            var calendar=capi.World.Calendar;
            if (capi.World.Player?.Entity is not { } here) return EnumSeason.Fall;
            var pos=here.Pos.AsBlockPos;
            if (calendar.SeasonOverride.HasValue || month==Today/MonthLength) return calendar.GetSeason(pos);
            // For earlier months use the season at mid-month in the reader's hemisphere.
            int m=(int)(month%12);
            if (calendar.GetHemisphere(pos)==EnumHemisphere.South) m=(m+6)%12;
            return m switch { 3 or 4 or 5=>EnumSeason.Spring, 6 or 7 or 8=>EnumSeason.Summer,
                9 or 10 or 11=>EnumSeason.Fall, _=>EnumSeason.Winter };
        }

        void AlmanacFooter(long selected)
        {
            // No anniversary is manufactured. Link only to an actual earlier entry.
            long year=12L*MonthLength;
            var earlier=view.Lines.FirstOrDefault(e=>DayOf(e.Hour)>=0 && DayOf(e.Hour)<selected &&
                (selected-DayOf(e.Hour))%year==0);
            if (earlier!=null)
            {
                long prior=DayOf(earlier.Hour);
                if (pages>1)
                {
                    Text($"{page+1} / {pages}",610,119,13,Shadow,57,true);
                    Button(498,399,151,$"Year {prior/year}  ›",()=>OpenDay(prior));
                }
                else Button(446,399,256,$"On this day in Year {prior/year}  ›",()=>OpenDay(prior));
                return;
            }
            if (pages>1)
            {
                Text($"{page+1}  /  {pages}",574,419,14,Pine,140,true);
                return;
            }
            int n=view.Lines.Count(e=>DayOf(e.Hour)/MonthLength==selected/MonthLength);
            Text(n==1 ? "1 entry this month" : $"{n} entries this month",574,419,14,Shadow,310,true,true);
        }

        void Almanac(long selected)
        {
            int length=MonthLength;
            long month=selected/length, start=month*length;
            string name=MonthName(month);
            var entries=view.Lines.Where(line=>DayOf(line.Hour)==selected).ToArray();
            var marked=view.Lines.Select(l=>DayOf(l.Hour)).Where(d=>d>=0).Distinct().OrderBy(d=>d).ToArray();
            long before=marked.LastOrDefault(d=>d<selected,-1L);
            long after=marked.FirstOrDefault(d=>d>selected,-1L);

            void Control(int x,int y,int w,string label,bool enabled,Action action)
            {
                if (enabled) Button(x,y,w,label,action);
                else Text(label,x+w/2,y+20,14,Shadow,w-8,true);
            }
            Control(40,97,35,"‹",month>0,()=>FlipMonth(-1));
            Text($"{name}   ·   Year {month/12}",204,119,month>=120 ? 16 : 19,Ink,243,true,true);
            Control(332,97,35,"›",start+length<=Today,()=>FlipMonth(1));
            Text($"{selected%length+1} {name}",413,120,22,Ink,164,false,true);
            Button(646,97,89,"Today",()=>OpenDay(Today),selected==Today);
            Box(42,134,320,1,Gold); Box(413,134,320,1,Gold);
            Landscape(49,146,Illustration(month));

            // Nine days is common. Also handle extended or shortened world calendars.
            int offset=(int)(selected%length)/36*36;
            int count=Math.Min(36,length-offset);
            int rows=(count+8)/9;
            int top=260+(4-rows)*10;
            for (int k=0;k<count;k++)
            {
                long day=start+offset+k;
                int columns=Math.Min(9,count-k/9*9);
                int x=204-columns*18+k%9*36, y=top+k/9*25;
                bool active=day==selected, future=day>Today;
                if (!future)
                {
                    Box(x,y,33,23,active ? Pine : 0xd4bc8e);
                    Box(x,y+22,33,1,active ? Ink : Gold);
                    Link(x,y,33,23,()=>OpenDay(day));
                }
                Text((offset+k+1).ToString(),x+16,y+16,13,active ? Ivory : future ? 0x978463 : Ink,29,true);
                if (Array.BinarySearch(marked,day)>=0) Disc(x+28,y+5,3,active ? 0xf6c674 : Rust);
            }
            if (length>36)
            {
                Control(42,359,122,"‹  Earlier days",offset>0,()=>OpenDay(start+offset-1));
                Control(238,359,124,"Later days  ›",offset+count<length && start+offset+count<=Today,
                    ()=>OpenDay(start+offset+count));
            }
            else
            {
                Disc(55,374,3,Rust);
                Text(view.Limited ? "Recorded day   ·   Partial register" : "Recorded day   ·   Select a date to read",66,379,13,Shadow,294);
            }
            if (entries.Length==0)
            {
                Sprig(574,213);
                Text("No entries for this day",574,276,19,Ink,312,true,true);
                string tip=marked.Length==0 ? "No dated entries in this register." :
                    before>=0 ? "Choose Earlier to visit a recorded day." : "Choose Later to visit a recorded day.";
                Text(view.Limited ? "Only part of the register is available." : tip,574,306,14,Shadow,318,true);
            }
            else Entries(entries,true);
            Control(40,399,100,"‹  Earlier",before>=0,()=>OpenDay(before));
            Button(144,399,120,"All history",()=>Change(0));
            Control(268,399,100,"Later  ›",after>=0,()=>OpenDay(after));
        }
    }
}
