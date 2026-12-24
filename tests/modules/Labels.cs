using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // #218. Labels stay with the right room while somebody builds. Houses are drawn as text: # wall, D door, letters for things.
    internal static class Labels
    {
        sealed class Site
        {
            readonly Dictionary<Cell,(Stuff What,string Name)> blocks=new(); readonly Dictionary<(int,int),int> tops=new();
            static readonly Dictionary<char,string> things=new() {['b']="bed",['c']="chest",['a']="anvil",['f']="forge",['t']="table",['q']="quern"};

            // One storey with a flat roof. A dot outside of the walls is open ground.
            internal Site Draw(int west,int north,params string[] rows)
            {
                for (int z=0;z<rows.Length;z++) for (int x=0;x<rows[z].Length;x++)
                {
                    char at=rows[z][x]; if (at=='.') continue;
                    var c=new Cell(west+x,0,north+z);
                    for (int y=0;y<4;y++) blocks.Remove(View.Up(c,y));
                    if (at=='#') for (int y=0;y<3;y++) blocks[View.Up(c,y)]=(Stuff.Wall,null);
                    if (at=='D') { blocks[c]=blocks[View.Up(c)]=(Stuff.Door,null); blocks[View.Up(c,2)]=(Stuff.Wall,null); }
                    if (things.TryGetValue(at,out string name)) blocks[c]=(Stuff.Thing,name);
                    if (at!='x') blocks[View.Up(c,3)]=(Stuff.Wall,null); // Marks ground that is cleared.
                }
                return this;
            }
            internal List<BuildingShape> Look()
            {
                tops.Clear();
                foreach (var c in blocks.Where(b=>b.Value.What is Stuff.Wall).Select(b=>b.Key)) tops[(c.X,c.Z)]=Math.Max(c.Y,tops.TryGetValue((c.X,c.Z),out int top) ? top : -1);
                bool Sky(Cell c) => c.Y>(tops.TryGetValue((c.X,c.Z),out int top) ? top : -1);
                var view=new View(c=>c.Y<0 ? Stuff.Wall : blocks.TryGetValue(c,out var b) ? b.What : Stuff.Air,Sky,Sky,c=>c.Y<0,c=>blocks.TryGetValue(c,out var b) ? b.Name : null);
                return new RoomFinder(view).Find(blocks.Where(b=>b.Value.What==Stuff.Door && b.Key.Y==0).Select(b=>b.Key),blocks.Where(b=>b.Value.Name!=null).Select(b=>b.Key));
            }
        }

        static readonly string[] house=
        {
            "#########",
            "#   #   #",
            "# b #a f#",
            "D   D   D",
            "#   #  c#",
            "#########"
        };
        static readonly Cell bedroom=new(2,0,3), workroom=new(6,0,3);

        internal static void Check(Action<bool,string,IEnumerable<string>> say,string json)
        {
            var kinds=new RoomKinds(json); var bad=new List<string>(); double hour=100;
            bool Look(MapBook book,Site site,double after=0,Func<Cell,bool> unseen=null) { hour+=after; return book.Update(site.Look(),(b,n)=>kinds.Of(b,n),hour,unseen); }
            void Expect(bool good,string what,MapBook book) { if (!good) bad.Add($"{what}: "+string.Join(" / ",book.Buildings.Select(b=>$"{b.Id} {b.Name}{(b.Gone!=null ? " gone" : "")} ("+string.Join(", ",b.Rooms.Select(r=>$"{r.Id} {r.Name} {r.Kind} {r.Floor.Count}{(r.Gone!=null ? " gone" : "")}"))+")"))); }
            string Say(MapBook book,int id,string what,string value) => book.Label(id,what,value,kinds.Names.Contains);
            // A house with a name, a smithy with a name, and a bedroom that nobody may use.
            (MapBook Book,Site Site,int House,int Bed,int Work) Named()
            {
                var book=MapBook.Read(null); var site=new Site().Draw(0,0,house);
                Look(book,site);
                var (b,work)=book.At(workroom).Value; int bed=book.At(bedroom).Value.Room.Id;
                Say(book,b.Id,"name","Old mill"); Say(book,work.Id,"name","Bera's forge"); Say(book,work.Id,"use","smithy"); Say(book,bed,"keep","yes");
                return (book,site,b.Id,bed,work.Id);
            }
            bool Same((MapBook Book,Site Site,int House,int Bed,int Work) n,Cell? at=null) => n.Book.At(at ?? workroom) is { } w && w.Building.Id==n.House && w.Building.Name=="Old mill" && w.Room.Id==n.Work && w.Room.Name=="Bera's forge" && w.Room.Use=="smithy";
            bool Kept((MapBook Book,Site Site,int House,int Bed,int Work) n) => n.Book.At(bedroom) is { } r && r.Room.Id==n.Bed && r.Room.Keep;

            // The front door is the one that guests take, until the player says otherwise.
            var f=MapBook.Read(null); var inn=new Site().Draw(0,0,house); Look(f,inn);
            string Front(params int[] middle) => Fronts.Of(f.Buildings[0],kinds.Group,(middle[0],middle[1])) is {Count: >0} ways ? $"{ways[0].At.X},{ways[0].At.Z} from {ways[0].Out.X},{ways[0].Out.Z}" : "none";
            void Door(string wanted,string what,params int[] middle) => Expect(Front(middle)==wanted,$"{what}: the front door is {Front(middle)} instead of {wanted}",f);
            Door("8,3 from 9,3","A bedroom in the west and a smithy in the east",-20,3);
            string place="0 0 3";
            Expect(Say(f,f.Buildings[0].Id,"front",place)==null,"The player takes the door of the bedroom",f);
            Door("0,3 from -1,3","The player chose the west door",20,3);
            f=MapBook.Read(f.Save()); Look(f,inn);
            Door("0,3 from -1,3","It is still the west door after the village was closed",20,3);
            Expect(Say(f,f.Buildings[0].Id,"front","4 0 3")=="gone","A door between two rooms is no front door",f);
            Expect(Say(f,f.Buildings[0].Id,"front","no door")=="gone","Words are no front door",f);
            inn.Draw(0,3,"#"); Look(f,inn);
            Door("8,3 from 9,3","The west door is walled up",20,3);
            inn.Draw(0,3,"D"); Expect(Look(f,inn),"The village notices a new door",f);
            Door("0,3 from -1,3","The west door is there again",20,3);
            Expect(Say(f,f.Buildings[0].Id,"front",null)==null,"The player leaves it to the village",f);
            inn.Draw(5,5,"D"); // The smithy gets a second door in the south.
            Expect(Look(f,inn),"The village notices a second door of the same room",f);
            Door("5,5 from 5,6","Two doors of the smithy, and the village is in the south",4,30);
            Door("8,3 from 9,3","Two doors of the smithy, and the village is in the east",30,2);

            // The gate of a garden and the door to a balcony are no front doors, although somebody could come in there.
            string First(params (Cover Cover,int Y,int X)[] doors)
            {
                var shape=new BuildingShape();
                foreach (var (cover,y,x) in doors)
                {
                    shape.Rooms.Add(new() {Cover=cover,Floor={new(x,y,1)}});
                    shape.Links.Add(new(shape.Rooms.Count-1,-1,"door",new(x,y,2),new(x,y,3)));
                }
                var book=MapBook.Read(null); book.Update(new[] {shape},(_,_)=>new[] {"sharedbedroom"},1);
                return Fronts.Of(book.Buildings[0],kinds.Group,(0,3))[0].At.ToString();
            }
            Expect(First((Cover.Yard,0,1),(Cover.Closed,0,9))==new Cell(9,0,2).ToString(),"The gate of a garden is nearer than the door of the house",f);
            Expect(First((Cover.Closed,4,1),(Cover.Closed,0,9))==new Cell(9,0,2).ToString(),"The door to a balcony is nearer than the one on the ground",f);
            Expect(First((Cover.Closed,1,1),(Cover.Closed,0,9))==new Cell(1,1,2).ToString(),"A door behind one step is as good as one on the ground",f);

            var t=Named();
            Expect(t.Book.Buildings.Count==1 && t.Book.Buildings[0].Rooms.Count==2 && Same(t) && Kept(t),"A house with two rooms",t.Book);
            Expect(!Look(t.Book,t.Site,1),"Nothing is new when nothing changed",t.Book);
            var again=t with {Book=MapBook.Read(t.Book.Save())};
            Expect(again.Book.At(workroom)==null,"What was saved has to be looked at first",again.Book);
            Look(again.Book,again.Site);
            Expect(Same(again) && Kept(again) && again.Book.Next==t.Book.Next,"Saved and opened again",again.Book);

            t.Site.Draw(8,0,"#####","#   #","#   #","D   #","#   #","#####");
            Expect(Look(t.Book,t.Site) && t.Book.Buildings.Count==1 && t.Book.Buildings[0].Rooms.Count==3 && Same(t) && Kept(t) && t.Book.At(new(10,0,3))?.Room.Labelled==false,"A room is added",t.Book);
            t.Site.Draw(0,5,"#########","#       #","#       #","#########"); t.Site.Draw(0,5,"####D####");
            t.Site.Draw(5,4,"   ","   "); // The workroom grows to the south.
            Look(t.Book,t.Site);
            Expect(Same(t) && Kept(t),"The workroom grows",t.Book);

            t=Named();
            t.Site.Draw(5,0,"####","   #","# D#"[..4],"   D","  c#","####");
            Look(t.Book,t.Site);
            Expect(t.Book.At(workroom)?.Room.Id==t.Work,"A wall stands in the workroom, but it does not close",t.Book);

            t=Named(); t.Site.Draw(1,3,"###"); t.Site.Draw(1,3,"#D#"); // A wall right through the bedroom.
            Look(t.Book,t.Site);
            Expect(Same(t) && t.Book.Buildings.Sum(b=>b.Rooms.Count(r=>r.Shape!=null))==3 && t.Book.At(new(2,0,1))?.Room is { } half && half.Id==t.Bed && half.Keep && t.Book.At(new(2,0,4))?.Room is { Labelled: false },"The bedroom becomes two rooms, and the larger one keeps its label",t.Book);

            t=Named(); for (int z=1;z<5;z++) t.Site.Draw(4,z," "); // The wall in the middle goes.
            Look(t.Book,t.Site);
            Expect(t.Book.Buildings.Count==1 && t.Book.Buildings[0].Name=="Old mill" && t.Book.Standing.Count()==1 && t.Book.Standing.First().Room.Labelled,"Two rooms become one",t.Book);

            t=Named(); t.Site.Draw(4,3,"#"); // No way between the rooms any more.
            Look(t.Book,t.Site);
            Expect(t.Book.Buildings.Count==2 && t.Book.Buildings.Count(b=>b.Name=="Old mill" && b.Id==t.House)==1 && Kept(t) && t.Book.At(workroom)?.Room.Id==t.Work && t.Book.At(workroom)?.Room.Name=="Bera's forge","The rooms become two buildings, and one keeps the name",t.Book);
            t.Site.Draw(4,3,"D"); Look(t.Book,t.Site,2);
            Expect(t.Book.Buildings.Count==1 && Same(t) && Kept(t),"And one building again",t.Book);

            string[] clear=house.Select(r=>new string('x',r.Length)).ToArray();
            t=Named(); t.Site.Draw(0,0,clear);
            Expect(Look(t.Book,t.Site,1) && t.Book.At(workroom)==null && t.Book.Buildings.Count==1,"A house is torn down, and its labels wait",t.Book);
            var saved=MapBook.Read(t.Book.Save());
            Look(saved,t.Site,20); t.Site.Draw(0,0,house); Look(saved,t.Site,1);
            Expect(Same(t with {Book=saved}) && Kept(t with {Book=saved}),"Built again on the same day, also after opening the world again",saved);
            t.Site.Draw(0,0,clear); Look(saved,t.Site,1);
            Expect(Look(saved,t.Site,MapBook.Patience+1) && saved.Buildings.Count==0,"After a day the labels are forgotten",saved);
            t.Site.Draw(0,0,house); Look(saved,t.Site,1);
            Expect(saved.Buildings.Count==1 && !saved.Buildings[0].Labelled && saved.Buildings[0].Id!=t.House,"A new house has no old labels",saved);

            t=Named(); for (int z=1;z<5;z++) t.Site.Draw(5,z,"###"); // The workroom is filled up.
            Look(t.Book,t.Site);
            Expect(t.Book.At(workroom)==null && t.Book.Buildings[0].Rooms.Any(r=>r.Id==t.Work && r.Gone!=null) && Kept(t),"A room is gone, and its label waits",t.Book);
            Look(t.Book,t.Site,MapBook.Patience+1);
            Expect(t.Book.Buildings.Count==1 && t.Book.Buildings[0].Name=="Old mill" && t.Book.Buildings[0].Rooms.Count==1 && Kept(t),"After a day only the label of that room is forgotten",t.Book);

            t=Named(); t.Site.Draw(20,0,house); Look(t.Book,t.Site);
            int other=t.Book.At(new(26,0,3)).Value.Building.Id;
            Expect(t.Book.Buildings.Count==2 && Same(t) && other!=t.House,"A second house",t.Book);
            t.Site.Draw(0,0,clear);
            Look(t.Book,t.Site,1,c=>c.X<15);
            Expect(Same(t) && Kept(t) && t.Book.Buildings.Count==2,"A house that is too far away to be seen stays as it was",t.Book);
            Look(t.Book,t.Site,1);
            Expect(t.Book.At(workroom)==null && t.Book.At(new(26,0,3))?.Building.Id==other,"And is gone when somebody comes back",t.Book);

            t=Named(); // The half with the workroom is too far away, and reads as air.
            var part=new Site().Draw(0,0,house); for (int z=0;z<6;z++) part.Draw(5,z,"xxxx");
            Look(t.Book,part,1,c=>c.X>4); Look(t.Book,part,MapBook.Patience+1,c=>c.X>4);
            Expect(Same(t) && Kept(t) && t.Book.Buildings.Count==1,"A house that is only half in sight stays as it was",t.Book);
            Look(t.Book,t.Site,1);
            Expect(Same(t) && Kept(t) && t.Book.Buildings.Count==1,"Also when all of it is in sight again",t.Book);

            t=Named(); t.Site.Draw(0,3,"#"); t.Site.Draw(4,3,"#"); // No door leads into the bedroom any more.
            Look(t.Book,t.Site,1);
            Expect(t.Book.At(bedroom)==null && t.Book.Kept(bedroom) && !t.Book.Kept(workroom),"Nobody may use a room while its door is gone",t.Book);
            var opened=MapBook.Read(t.Book.Save());
            Expect(opened.Kept(bedroom) && !opened.Kept(workroom) && !opened.Kept(new(12,0,3)),"And before anybody looked at it",opened);
            t=Named();
            Expect(t.Book.Kept(new(2,2,2)) && !t.Book.Kept(new(2,3,2)) && !t.Book.Kept(new(2,4,2)),"What stands on the roof is not in the room",t.Book);

            t=Named();
            Expect(Say(t.Book,t.House,"name",new string('a',MapBook.LongestName+1))=="name" && Say(t.Book,t.House,"name","<b>")=="name" && Say(t.Book,t.Work,"use","palace")=="use" && Say(t.Book,99,"name","x")=="gone" && Say(t.Book,t.House,"use","smithy")=="gone" && Same(t),"Labels that are not possible change nothing",t.Book);
            Expect(Say(t.Book,t.Work,"name","  The   big  one ")==null && t.Book.At(workroom)?.Room.Name=="The big one" && Say(t.Book,t.Work,"name"," ")==null && t.Book.At(workroom)?.Room.Name==null && Say(t.Book,t.Work,"use","")==null && Say(t.Book,t.Bed,"keep",null)==null && !t.Book.Buildings[0].Rooms.Any(r=>r.Labelled),"A label is taken away",t.Book);
            Expect(t.Book.At(new(7,1,4))?.Room.Id==t.Work && t.Book.At(new(7,2,2))?.Room.Id==t.Work && t.Book.At(new(12,0,3))==null && t.Book.At(new(4,0,1))==null,"The room of things that stand or hang in it",t.Book);
            foreach (string broken in new[] {"","null","{}","[1]","{\"Buildings\":null}","{\"Buildings\":[null,{\"Rooms\":null},{\"Id\":3,\"Rooms\":[null,{\"Rows\":null},{\"Id\":4,\"Rows\":[1,2]}]}]}","{\"Next\":\"x\"}"})
                try { var read=MapBook.Read(System.Text.Encoding.UTF8.GetBytes(broken)); Look(read,new Site().Draw(0,0,house)); Expect(read.Standing.Count()==2,$"A damaged save {broken}",read); }
                catch (Exception e) { bad.Add($"A damaged save {broken}: {e.GetType().Name} {e.Message}"); }
            say(bad.Count==0,"labels stay with their rooms while somebody builds, tears down and builds again",bad);
        }
    }
}
