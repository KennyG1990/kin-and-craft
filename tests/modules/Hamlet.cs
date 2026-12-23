using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace VillageSample.Library
{
    // A hamlet for the live trial of the map: buildings of the library side by side, with every block that they are made
    // of, and the rooms that they were made for. The trial puts them up in the game and asks the village what it sees.
    internal static class Hamlet
    {
        static readonly (string Name,int Style,int Turn)[] chosen=
        {
            ("Cottage for three",0,0), ("House with two wings",1,1), ("Family house on two storeys",1,0), ("Tall loft house",0,2), ("Smith's house",1,3), ("Smithy",0,1), ("Baker's house with rooms above",0,0),
            ("Potter's house",1,2), ("Glassworks",1,0), ("Mill",0,3), ("Storehouse",1,1), ("Hen house and yard",0,0), ("Greenhouse",1,2), ("Garden behind a cottage",0,1), ("Barn with aisles",1,0), ("Workers' bunkhouse",0,1)
        };
        const int Span=88, Between=4; // As much as a village can see, and a way between the houses.

        internal static void Write(string file,Recipe[] recipes,Assembler maker,Style[] styles,Shared shared,Blocks blocks,RoomKinds kinds)
        {
            var made=chosen.Select(c=>(c.Name,B:maker.Make(recipes.First(r=>r.Name==c.Name),styles[Math.Min(c.Style,styles.Length-1)],c.Turn))).ToArray();
            var rows=new List<object>(); int x=0, z=0, deep=0;
            foreach (var (name,b) in made.OrderByDescending(m=>m.B.Taken.Keys.Max(c=>c.Z)-m.B.Taken.Keys.Min(c=>c.Z)))
            {
                var (x0,z0,x1,z1)=(b.Taken.Keys.Min(c=>c.X),b.Taken.Keys.Min(c=>c.Z),b.Taken.Keys.Max(c=>c.X),b.Taken.Keys.Max(c=>c.Z));
                if (x+x1-x0>=Span) { x=0; z+=deep+Between; deep=0; }
                if (b.Dug.Any(c=>c.Y<-1) || z+z1-z0>=Span) throw new Misfit($"{name} has no place in the hamlet: {z+z1-z0} deep, {b.Dug.Count} dug");
                int east=x-x0-Span/2, south=z-z0-Span/2;
                object[] One(Cell c,Put p,string code) => new object[] {c.X+east,c.Y,c.Z+south,p.Role,p.Side,code};
                var found=Rooms.Find(b,Rooms.Look(b,shared,blocks,kinds),kinds);
                rows.Add(new
                {
                    name,style=b.Style.Name,dug=b.Dug.Select(c=>new[] {c.X+east,c.Y,c.Z+south}).ToArray(),
                    parts=b.Parts.Values.Select(p=>One(p.At,p,Export.Joined(b,p,Export.Code(b.Style,shared.Roles[p.Role],p,blocks)))).ToArray(),
                    rooms=found.SelectMany(f=>f.Rooms.Select((r,n)=>new {kinds=kinds.Of(f,n),floor=r.Floor.Count,cover=r.Cover.ToString().ToLowerInvariant(),building=found.IndexOf(f),at=new[] {r.Middle.X+east,r.Middle.Y,r.Middle.Z+south}})).ToArray()
                });
                x+=x1-x0+1+Between; deep=Math.Max(deep,z1-z0+1);
            }
            File.WriteAllText(file,JsonSerializer.Serialize(new {buildings=rows}));
            Console.WriteLine($"{made.Length} buildings, {made.Sum(m=>m.B.Parts.Count)} parts, {z+deep} deep, in {file}");
        }
    }
}
