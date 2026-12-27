using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // #568. Workshops that have to be refused: in the rock, on slopes and at the water. The places are real ones, on faces that are not
    // straight, so what is wrong would also be wrong there in the game.
    internal sealed partial class Wrong
    {
        // The place that a good workshop finds on this land. The broken one is put there as well.
        Land Place(string name,Land land,string parts,string outs,string foot=null)
        {
            Count++;
            var r=new Recipe("test",parts.Split(", "),outs.Split(' ',StringSplitOptions.RemoveEmptyEntries),Foot:foot);
            if (Spot.Find(new Assembler(shared,modules),r,style,land,shared,blocks,new[] {0},out string why,24) is { } found) return found.B.Land;
            Bad.Add($"{name} finds no place: {why}"); return land;
        }
        internal void Shops()
        {
            var level=new Land("level",(_,_)=>-1,(_,_)=>3);
            const string cliff="a=cliff-smithy", gable="a=gabled-rock-smithy";
            foreach (string shape in Faces.Names)
            {
                var at=Place($"a smithy in a {shape} cliff",Faces.Cliff(shape),cliff,"a.1");
                Refused($"a smithy in a {shape} cliff whose front lost a stone","there is a way out",()=>On(at,cliff,"a.1"),b=>Take(b,b.Parts.Values.First(p=>p.Role=="stone" && p.At.Y==1 && p.At.Z==9 && p.At.X is >0 and <8).At));
                Refused($"a smithy in a {shape} cliff with a hole in its roof","no roof",()=>On(at,cliff,"a.1"),b=>{ int z=b.Parts.Values.Where(p=>p.Role=="roof").Max(p=>p.At.Z)-2; foreach (var p in b.Parts.Values.Where(p=>p.Role=="roof" && p.At.Z==z && p.At.X is >1 and <7).ToArray()) Take(b,p.At); });
            }
            // Where the rock bends away, a side wall that counts on it has a hole. On the straight face nobody would notice.
            var bend=Place("a smithy at the bend of a cliff",Faces.Cliff("bulging"),gable,"a.1"); var round=Place("a smithy in a round cliff",Faces.Cliff("bulging"),cliff,"a.1");
            Refused("a smithy whose side wall is missing where the rock bends away","there is a way out",()=>On(round,cliff,"a.1"),b=>Take(b,b.Parts.Values.First(p=>p.Role=="stone" && p.At.Y==1 && p.At.X is 0 or 8 && p.At.Z is >1 and <7).At));
            Refused("a smithy in the rock on a meadow","needs rock",()=>On(level,cliff,"a.1"));
            Refused("a smithy that looks into the rock","needs open air",()=>On(bend.Moved(0,0,-20),cliff,"a.1"));
            Refused("a forge in the rock without a chimney","the smoke of the firepit stays",()=>On(bend,gable,"a.1",with:Changed("gabled-rock-smithy",j=>{ for (int y=0;y<4;y++) for (int z=5;z<9;z++) Set(j,"levels",y,2,z,'%'); })));
            Refused("a furnace in the rock without a chimney","the smoke of the bloomery stays",()=>On(Place("a glassworks in the rock",Faces.Cliff("hollow"),"a=rock-glassworks","a.1"),"a=rock-glassworks","a.1",with:Changed("rock-glassworks",j=>{ for (int y=0;y<4;y++) Set(j,"levels",y,4,0,'█'); })));
            Refused("a furnace below a closed roof","the smoke of the bloomery stays",()=>Make("a=glassworks","a.3",with:Changed("glassworks",j=>Set(j,"levels",2,5,1,'.'))));
            Refused("a kiln in a closed room","the smoke of the kiln stays",()=>Make("a=potters-studio, k=kiln-shed 1 to a.1","a.2",with:Changed("potters-studio",j=>{ j["floor"]=new Newtonsoft.Json.Linq.JArray(Enumerable.Range(0,10).Select(z=>z==4 ? "     X " : "       ")); j["holds"]["pit"]=1; })));
            Refused("a climbing kiln on a meadow","needs earth or rock",()=>On(level,"a=climbing-kiln","a.1 a.2"));
            Refused("a smithy in the bank on a meadow","needs earth up to its roof",()=>On(level,"a=bank-smithy","a.1"));
            Refused("a deck for a smith far from the water","needs water within reach",()=>On(level,"a=brook-smithy, b=water-deck 1 to a.3","a.1","posts"));
            Refused("a cellar below a room on half floors","would not lie in the ground",()=>Make("a=bedroom-wing, b=split-stair~ 3 to a.1, c=smithy~ 2 to b.6, d=cellar-way 3 to c.4, e=cold-cellar~ 1 to d.4","b.2"));
            // A shop in the house is reached from the common room, and never through a bedroom.
            Refused("a forge behind a bedroom","walk through a bedroom",()=>new Assembler(shared,modules).Make(new("test",new[] {"h=hearth-room","b=couple-bedroom 2 to h.1","s=forge-wing 1 to b.4"},new[] {"h.5"},Private:true),style));
            Refused("a kiln right beside a wall of wood","would catch fire",()=>Make("a=kiln-gallery","a.1",with:Changed("kiln-gallery",j=>{ var f=(Newtonsoft.Json.Linq.JArray)j["floor"]; f[3]=((string)f[3]).Replace('X',' '); var row=((string)f[3]).ToCharArray(); row[9]='X'; f[3]=new string(row); })));
            // A windmill needs all of its shaft, and wind.
            foreach (string role in new[] {"axle","gear","spindle","quern"})
                Refused($"a windmill without its {role}","turns nothing",()=>Make("a=windmill","a.2","miller"),b=>Take(b,b.Parts.Values.First(p=>p.Role==role).At));
            Refused("a windmill with a wall in the way of its sails","the sails hit something",()=>Make("a=windmill","a.2","miller"),b=>Put(b,b.Parts.Values.First(p=>p.Role=="sail").At with {X=6},"wall"));
            Refused("a windmill that looks into the hill","the sails hit something",()=>On(new("bank",(x,z)=>z>7 && x<0 ? 5 : -1,(_,_)=>3),"a=windmill","a.2"));
            Refused("a barrel before the wall of a windmill","outside its ground plan",()=>Make("a=windmill","a.2",with:Changed("windmill",j=>Set(j,"levels",7,3,8,'B'))));
        }

        // #568. Buildings that people without anything could not make, although their recipe says so.
        internal void ByHand(Style poor)
        {
            void Lacking(string what,string why,Func<Building> make)
            {
                Count++;
                string[] said; try { said=Hands.Lacks(make(),shared); } catch (Misfit e) { said=new[] {e.Message}; }
                if (!said.Any(s=>s.Contains(why))) Bad.Add($"{what} is not refused because \"{why}\": {string.Join("; ",said)}");
            }
            Building Poor(string parts,string outs="",Land land=null,string foot="") => new Assembler(shared,modules).Make(new("test",parts.Split(", "),outs.Split(' ',StringSplitOptions.RemoveEmptyEntries),Foot:foot),poor,0,land);
            Lacking("a smithy with a chimney","nobody makes chimney",()=>Poor("a=smithy","a.3"));
            Lacking("a stone mill","stone",()=>Poor("a=windmill","a.2"));
            Lacking("a kitchen house dug into a bank","have to be dug out",()=>Poor("a=cook-hall","a.1",new("bank",(_,z)=>z<4 ? 1 : -1,(_,_)=>3)));
            Lacking("a kitchen house on a foot of stone","stone",()=>Poor("a=cook-hall","a.1",new("dip",(x,_)=>x<4 ? -3 : -1,(_,_)=>3)));
        }
    }
}
