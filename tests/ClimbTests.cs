using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

// #294. Layers from the bottom up. # is a block, ~ water, and everything else is air. The start is an S.
static class ClimbTests
{
    static IReadOnlyList<Cell> Way(params string[][] layers)
    {
        char At(int x,int y,int z) => y<0 ? '#' : y>=layers.Length || z<0 || z>=layers[y].Length || x<0 || x>=layers[y][z].Length ? ' ' : layers[y][z][x];
        char Of(Cell c) => At(c.X,c.Y,c.Z);
        bool Full(Cell c) => Of(c)=='#';
        bool Fits(Cell c) => !Full(c) && !Full(new(c.X,c.Y+1,c.Z));
        bool Holds(Cell c) => Of(c)=='~' || Ways.Sides(c).Any(s=>Full(s) || Full(new(s.X,s.Y+1,s.Z)));
        bool Stands(Cell c) => Of(c)!='~' && Full(new(c.X,c.Y-1,c.Z));
        var start=(from y in Enumerable.Range(0,layers.Length) from z in Enumerable.Range(0,layers[y].Length) from x in Enumerable.Range(0,layers[y][z].Length)
            where At(x,y,z)=='S' select new Cell(x,y,z)).Single();
        return Climb.Find(start,Fits,Holds,Stands,c=>c.X<=0 || c.Z<=0); // Free is whoever stands on the edge of the picture.
    }

    internal static void Run(Action<bool,string> check)
    {
        string[] full={"#####","#####","#####","#####","#####"}, hole={"#####","#####","## ##","#####","#####"};
        string[] bottom={"#####","#####","##S##","#####","#####"}, none={"     ","     ","     ","     ","     "};
        var pit=Way(bottom,hole,hole);
        check(pit!=null && pit[^1].Y==3 && pit.Count(c=>c.X==2 && c.Z==2)==4,"they climb out of a pit three deep, straight up and over the edge");
        check(Way(bottom,hole,full)==null,"nobody climbs through a roof");
        check(Way(new[] {"#####","#   #","# S #","#   #","#####"},new[] {"#####","#   #","#   #","#   #","#####"},none) is { } wide && wide[^1].Y==2,"in a wide pit they walk to the wall first");
        var pillar=Way(new[] {"     ","     ","  #  ","     ","     "},new[] {"     ","     ","  #  ","     ","     "},new[] {"     ","     ","  S  ","     ","     "});
        check(pillar!=null && pillar[^1].Y==0 && pillar.Zip(pillar.Skip(1)).All(p=>Math.Abs(p.First.Y-p.Second.Y)<=1),"they climb down from a pillar step by step");
        var pond=Way(new[] {"#####","#~~~#","#~~~#","#~~~#","#####"},new[] {"#####","#~~~#","#~S~#","#~~~#","#####"},none);
        check(pond!=null && pond[^1].Y==2,"they get out of a pond");
        check(Way(new[] {"     ","     ","     ","     ","     "},new[] {"     ","     ","     ","     ","     "},new[] {"     ","     ","     ","     ","     "},new[] {"     ","     ","  S  ","     ","     "})==null,
            "and nobody walks through the air");
    }
}
