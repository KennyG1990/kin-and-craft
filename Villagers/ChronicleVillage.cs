using System;
using System.Linq;
using System.Collections.Generic;

namespace VillageSample
{
    internal sealed partial class ChronicleBook
    {
        // A two-hop view of explicit links, never an extension of the simulation's family data.
        internal static ChronicleLink[] Kin(ChronicleLink[] links,int who)
        {
            var direct=links.Where(l=>l.From==who).ToArray();
            var result=direct.OrderBy(l=>l.Relation switch
                { "Mother" or "Father"=>0,"Guardian" or "Taken in by"=>1,"Partner"=>2,_=>3 }).ToList();
            foreach (var first in direct)
            {
                if (first.Relation is not ("Mother" or "Father" or "Child")) continue;
                foreach (var next in links.Where(l=>l.From==first.To && l.To!=who && result.All(r=>r.To!=l.To)))
                {
                    if (first.Relation=="Child" && next.Relation=="Child")
                        result.Add(new(who,next.To,"Grandchild"));
                    else if (first.Relation!="Child" && next.Relation is "Mother" or "Father")
                        result.Add(new(who,next.To,"Grandparent"));
                }
            }
            return result.ToArray();
        }

        string Growth()
        {
            if (view.Since<0) return "First reading";
            int delta=view.Total-view.Previous;
            return $"{view.Previous} to {view.Total} residents   ·   {delta:+0;-0;0} net";
        }

        void HouseholdsPage(ChroniclePerson[] residents)
        {
            int houses=residents.Where(p=>p.Home>0).Select(p=>p.Home).Distinct().Count();
            int unknown=residents.Count(p=>p.Home==0);
            Text(houses==1 ? "1 occupied house" : $"{houses} occupied houses",415,164,18,Pine,310,false,true);
            Text($"{unknown} without a registered house",415,186,14,Shadow);
            int i=0;
            foreach (var row in new[]{("Babies",Family.Baby),("Young children",Family.Small),
                ("Older children",Family.Older),("Grown locally",Family.Grown),("Age unrecorded",-1)})
            {
                int y=211+23*i++;
                Text(row.Item1,415,y,14,Ink,207);
                Text(residents.Count(p=>p.Stage==row.Item2).ToString(),710,y,15,Pine,40,true,true);
                Box(415,y+5,315,1,Faint);
            }
            Text(Growth(),415,338,15,Rust,315);
            Button(413,353,158,"‹  Occupations",()=>{ breakdown=false; SingleComposer.ReCompose(); });
            Button(580,353,152,"Since last reading",()=>Change(5));
        }

        void ReturnPage()
        {
            Heading("Since your last reading","New entries");
            Landscape(49,152,Illustration(Today/MonthLength));
            Text(Growth(),204,287,18,Pine,318,true,true);
            if (view.Since<0)
            {
                Text("This reading starts your record.",204,321,15,Shadow,315,true);
                Text("Come back to see what changed.",574,230,16,Ink,314,true);
            }
            else
            {
                Text($"{view.Entered} arrived   ·   {view.Left} no longer here",204,313,15,Ink,315,true);
                Text($"{Date(view.Since)} to {Date(view.Now)}",204,337,14,Shadow,313,true);
                var news=view.Lines.Where(l=>l.Fresh).ToArray();
                if (news.Length==0) Text("No new dated entries.",574,230,16,Ink,313,true);
                else Entries(news,false);
            }
            Text("Based on the available village records.",204,377,13,Shadow,317,true);
        }

        void WorksPage()
        {
            Heading("Village works","Construction");
            VillageArms.Paint(pen,view.Seal,159,145,2.8);
            Text(view.Village,204,282,20,Pine,319,true,true);
            int n=view.Sites.Count(s=>s.Left>0);
            Text($"{view.Finished} complete   ·   {n} visibly unfinished",204,309,15,Ink,321,true);
            bool available=view.Sites.Any(s=>s.Entrance || s.Cells.Length>0);
            if (markers.Active || available)
                Button(71,325,266,markers.Active ? "Hide banners and plans" : "Show banners and plans",()=>{
                    if (markers.Active) markers.Hide(); else markers.Show(view);
                    TryClose();
                });
            else Text("No visible plans or entrances nearby.",204,343,14,Shadow,320,true);
            Text("Preview lasts two minutes. Reopen to refresh.",204,378,13,Shadow,326,true);
            if (view.Sites.Length==0) Text("No registered projects.",574,230,16,Ink,313,true);
            Count(view.Sites.Length,3);
            int y=146;
            foreach (var site in view.Sites.Skip(page*3).Take(3))
            {
                Text(site.Title,414,y+15,16,Ink,218,false,true);
                string status=site.Left<0 ? "Unseen" : site.Left>0 ? $"{site.Total-site.Left}/{site.Total}" :
                    site.Finished ? "Complete" : "Finishing";
                Text(status,686,y+15,14,Pine,96,true);
                Box(415,y+24,316,4,Faint);
                if (site.Left>=0 && site.Total>0) Box(415,y+24,316d*(site.Total-site.Left)/site.Total,4,Pine);
                string note=site.Left==0 || string.IsNullOrWhiteSpace(site.Supplies) ? (site.Entrance ? "Entrance marked with village colours" : "No missing pieces") :
                    site.Supplies.StartsWith("Short at") || site.Supplies.StartsWith("Creative") || site.Supplies=="Site preparation" || site.Left<0 ?
                        site.Supplies : "Still to place: "+site.Supplies;
                int split=note.Length<=42 ? note.Length : Math.Max(1,note.LastIndexOf(' ',42));
                Text(note[..split],415,y+48,14,Shadow,315);
                Text(note[split..].Trim(),415,y+66,14,Shadow,315);
                y+=80;
            }
        }
    }
}
