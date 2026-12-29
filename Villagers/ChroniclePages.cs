using System;
using System.Linq;

namespace VillageSample
{
    internal sealed partial class ChronicleBook
    {
        void Heading(string left,string right)
        {
            Text(left,42,123,23,Ink,323,false,true);
            Text(right,414,123,23,Ink,323,false,true);
            Box(42,134,320,1,Gold); Box(413,134,320,1,Gold);
        }
        void Count(int n,int perPage=6)
        {
            pages=Math.Max(pages,(n+perPage-1)/perPage);
        }
        static string Population(int n) => n==1 ? "1 resident" : $"{n} residents";
        void History()
        {
            if (almanacDay is long date) { Almanac(date); return; }
            Heading("Village history","From the records");
            Landscape(49,152,Illustration(Today/MonthLength));
            Text(view.Village,203,287,26,Pine,315,true,true);
            string builds=view.Finished==1 ? "1 completed build" : $"{view.Finished} completed builds";
            Text($"{Population(view.Total)}   •   {builds}",203,317,15,Ink,320,true);
            Button(77,337,250,"Open the almanac  ›",()=>OpenDay(Today));
            Link(49,152,308,102,()=>OpenDay(Today));
            Text(view.Limited ? "Only part of the register is shown." : "Select an entry to trace a family.",203,384,13,Shadow,320,true);
            if (view.Lines.Length==0) Text("No dated entries yet.",418,176,16,Shadow);
            Entries(view.Lines,false);
        }
        void Entries(ChronicleLine[] lines,bool clock)
        {
            Count(lines.Length,5);
            int y=144;
            foreach (var line in lines.Skip(page*5).Take(5))
            {
                var p=line.Who==0 ? null : Who(line.Who);
                string detail=line.Kind switch
                {
                    "build" => "Recorded complete  ·  "+line.Detail,
                    "birth" => "Born in the village",
                    "couple" => "Became partners with "+line.Detail,
                    "death" => "Died  ·  "+Trade(line.Detail),
                    GuildCommissions.SightingKind => "Sighted  ·  "+line.Detail,
                    GuildCommissions.CommissionKind => "Posted  ·  "+line.Detail,
                    _ => "Joined the village  ·  "+Trade(line.Detail)
                };
                string heading=p?.Name ?? (line.Kind switch
                {
                    GuildCommissions.SightingKind => "Wildlife watch",
                    GuildCommissions.CommissionKind => "Guild board",
                    _ => "Village works"
                });
                Disc(421,y+13,4,line.Kind is "death" or GuildCommissions.CommissionKind ? Rust : Pine);
                Text(clock ? TimeOf(line.Hour) : Date(line.Hour),432,y+18,13,Rust,85);
                Text(heading,520,y+18,16,Ink,204,false,true);
                Text(detail,432,y+37,14,Shadow,298);
                if (p!=null || line.Kind=="build")
                    Link(411,y,326,45,()=>{ if (p==null) Change(4); else Find(p.Ref); });
                if (y<320) Box(432,y+44,295,1,Faint);
                y+=48;
            }
        }

        void Index(ChroniclePerson[] people)
        {
            Count(people.Length);
            int y=145;
            foreach (var p in people.Skip(page*6).Take(6))
            {
                bool marked=p.Ref==focus;
                if (marked) Box(40,y,325,35,Pine);
                Text(p.Name,51,y+23,16,marked ? Ivory : Ink,170,false,true);
                Text(p.Present ? Stage(p) : "Family record",230,y+22,14,marked ? Ivory : Shadow,125);
                Link(40,y,325,36,()=>{ if (tab==2) Find(p.Ref); else Change(tab,page,p.Ref,true); });
                y+=40;
            }
        }
        void Families()
        {
            Heading("Family register","Family tree");
            var people=FamilyIndex();
            if (people.Length==0) { Text("No residents recorded yet.",44,180,16); return; }
            if (focus==0) focus=people[page*6].Ref;
            Index(people);
            var person=Who(focus);
            var links=Kin(view.Links,focus);
            Text(person.Name,574,160,20,Pine,310,true,true);
            Text(person.Present ? Stage(person) : "Family record",574,181,14,Shadow,310,true);
            if (links.Length==0)
            {
                Text("No recorded family links.",574,255,17,Shadow,308,true);
                return;
            }
            // Every branch belongs to the selected person, including on later pages.
            Box(573,185,2,6,Gold);
            Box(432,190,143,2,Gold);
            Box(432,190,2,(Math.Min(4,links.Length-leaf*4)-1)*39+24,Gold);
            int y=198;
            foreach (var link in links.Skip(leaf*4).Take(4))
            {
                Box(432,y+15,18,2,Gold);
                Disc(433,y+16,4,Pine);
                Text(link.Relation,453,y+21,link.Relation.Length>9 ? 12 : 14,Shadow,90);
                var other=Who(link.To);
                Button(544,y,186,other.Name,()=>Find(other.Ref));
                y+=39;
            }
            if (links.Length>4)
                Button(530,357,201,"More relatives  ›",()=>{ leaf=(leaf+1)%((links.Length+3)/4); SingleComposer.ReCompose(); });
            else Text("Select a name to follow the tree.",574,375,14,Shadow,308,true);
        }

        void Census()
        {
            Heading("Village census",breakdown ? "Households & ages" : "Occupations");
            var present=view.People.Where(p=>p.Present).OrderBy(p=>p.Name).ToArray();
            Count(present.Length);
            Index(present);
            if (present.Length==0) Text("No active agreements.",48,181,16);
            if (breakdown) { HouseholdsPage(present); return; }
            int children=present.Count(p=>p.Stage>=0 && p.Stage<Family.Grown);
            Text(Population(present.Length),418,165,20,Pine,178,false,true);
            Text(children==1 ? "1 child" : $"{children} children",605,164,15,Shadow,125);
            var roles=present.GroupBy(p=>Trade(p.Role)).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key).ToArray();
            int y=188;
            foreach (var role in roles.Skip(leaf*5).Take(5))
            {
                Text(role.Key,418,y+15,15,Ink,142);
                Box(570,y+4,120,10,0xe3cfa7);
                Box(570,y+4,120.0*role.Count()/present.Length,10,Pine);
                Text(role.Count().ToString(),714,y+15,16,Ink,34,true,true);
                y+=33;
            }
            Button(412,356,181,"Households & ages  ›",()=>{ breakdown=true; SingleComposer.ReCompose(); });
            if (roles.Length>5)
                Button(601,356,133,"More trades  ›",()=>{ leaf=(leaf+1)%((roles.Length+4)/5); SingleComposer.ReCompose(); });
        }

        // Two pressed ears of rye, laid against the paper.
        void Sprig(int x,int y)
        {
            foreach (int side in new[]{-1,1})
            {
                for (int i=0;i<19;i++)
                {
                    int a=x+side*(i-3), b=y+24-i*2;
                    Box(a-1,b,3,3,Shadow);
                    if (i<8) continue;
                    int dir=(i%2==0 ? 1 : -1)*side;
                    for (int j=1;j<=3;j++)
                    {
                        Box(a+dir*j*2-1,b-j*2,3,4,Shadow);
                        Box(a+dir*j*2-1,b-j*2,2,3,i%2==0 ? 0xbf9656 : Gold);
                    }
                }
                Box(x+side*8-3,y+16,6,3,Rust);
            }
            Box(x-6,y+14,12,4,Rust);
        }

        void Memorials()
        {
            Heading("In remembrance","Memorial");
            var deaths=view.Lines.Where(line=>line.Kind=="death").ToArray();
            if (deaths.Length==0)
            {
                Sprig(203,218);
                Text("No names have been entered.",203,287,16,Ink,310,true);
                Text("The village keeps a place here",574,222,16,Pine,317,true,true);
                Text("for those who died in its care.",574,245,16,Pine,317,true,true);
                Text("The register begins with this book.",574,292,14,Shadow,315,true);
                return;
            }
            if (focus==0) focus=deaths[page*6].Who;
            Index(deaths.Select(d=>Who(d.Who)).ToArray());
            var line=deaths.First(e=>e.Who==focus);
            var person=Who(focus);
            Sprig(574,183);
            Text(person.Name,574,232,23,Ink,313,true,true);
            Text(Trade(line.Detail)+"   ·   Died on "+Date(line.Hour),574,255,15,Shadow,310,true);
            var works=view.Lines.Where(e=>e.Who==focus && e.Kind=="build").Select(e=>e.Detail).ToArray();
            Text(works.Length==0 ? "No completed work on record" : "Recorded builder",574,286,14,Rust,310,true,true);
            if (works.Length>0) Text(string.Join(", ",works),574,308,14,Ink,310,true);
            Button(474,335,200,"View family  ›",()=>Find(person.Ref));
        }
    }
}
