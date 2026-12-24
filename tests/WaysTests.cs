using VillageSample;

// #156. Villagers find every place in the village that a person can walk to.
static class WaysTests
{
    // A map from above. A digit is ground of that height, h a slab on the ground, H a slab one higher, f a fence,
    // c a chest, # a high wall, D a door that opens to the east and west, _ ground below a low ceiling, ~ water.
    sealed class Map
    {
        readonly string[] rows;
        internal readonly Ground Ground;
        internal int Looked;
        internal Map(params string[] rows) { this.rows=rows; Ground=new(In); }
        char Sign(int x,int z) => z>=0 && z<rows.Length && x>=0 && x<rows[z].Length ? rows[z][x] : '#';
        Fill In(Cell c)
        {
            Looked++;
            char sign=Sign(c.X,c.Z);
            var open=new Fill(true,float.NaN);
            var full=new Fill(false,1);
            if (char.IsDigit(sign)) return c.Y<sign-'0' ? full : open;
            if (c.Y<0) return full;
            return sign switch
            {
                'h' => c.Y==0 ? new(false,.5f) : open,
                'H' => c.Y==0 ? full : c.Y==1 ? new(false,.5f) : open,
                'f' or 'c' or 'D' or '~' => c.Y==0 ? new(false,float.NaN) : open,
                '_' => c.Y==2 ? full : open,
                _ => c.Y<9 ? full : open
            };
        }
        internal Ways From(Cell start,int limit=12000) => new(start,Links,limit);
        IEnumerable<Ways.Link> Links(Cell c)
        {
            foreach (var side in Ways.Sides(c))
                if (Ground.Step(c,Ground.Feet(c),side.X-c.X,side.Z-c.Z) is { } next) yield return new(next);
                else if (Sign(side.X,side.Z)=='D' && side.Z==c.Z) yield return new(new(2*side.X-c.X,c.Y,c.Z),2,side);
        }
        internal int? Far(Cell a,Cell b) => From(a).To(b) is { } way ? way[^1].Cost : null;
    }

    internal static void Run(Action<bool,string> check)
    {
        void Same<T>(T found,T wanted,string message) => check(Equals(found,wanted),Equals(found,wanted) ? message : $"{message}. Expected {wanted}, found {found}");

        // Flat ground, walls and long ways
        var flat=new Map("00000","0###0","00000");
        Same(flat.Far(new(0,0,0),new(4,0,0)),4,"a straight way counts its steps");
        Same(flat.Far(new(2,0,0),new(2,0,2)),6,"a wall is walked around");
        Same(flat.Far(new(0,0,0),new(0,0,0)),0,"no way is needed to where they are");
        var shut=new Map("000#0","000#0","000#0");
        Same(shut.Far(new(0,0,0),new(4,0,0)),null,"nobody walks through a wall");
        var field=new Map(Enumerable.Repeat(new string('0',97),97).ToArray());
        Same(field.Far(new(0,0,0),new(96,0,96)),192,"the far corner of the village is found");
        check(field.Looked<4000,$"a way over an open field looks at few cells, and not at {field.Looked}");
        Same(field.From(new(48,0,48)).Everywhere().Count,97*97,"every cell of the village is found");
        Same(field.From(new(48,0,48),500).To(new Cell(48,5,48)),null,"a search without an end stops");
        Same(field.From(new(0,0,0),50).To(new Cell(96,0,96)),null,"and a goal beyond the limit is not found");

        // Up and down
        Same(new Map("01234").Far(new(0,0,0),new(4,4,0)),4,"single steps are climbed");
        Same(new Map("43210").Far(new(0,4,0),new(4,0,0)),4,"and walked down again");
        Same(new Map("0022").Far(new(0,0,0),new(3,2,0)),null,"two blocks are too high to climb");
        Same(new Map("2200").Far(new(0,2,0),new(3,0,0)),null,"and too deep to drop, because nobody gets back up");
        Same(new Map("0h1H2").Far(new(0,0,0),new(4,2,0)),4,"slabs are steps");
        Same(new Map("2H1h0").Far(new(0,2,0),new(4,0,0)),4,"also on the way down");
        Same(new Map("0H").Far(new(0,0,0),new(1,1,0)),null,"a block and a half is too high");
        Same(new Map("hH").Far(new(0,0,0),new(1,1,0)),1,"from a slab they reach the next slab");
        Same(new Map("0_0").Far(new(0,0,0),new(2,0,0)),2,"they walk below a low ceiling");
        Same(new Map("0_1").Far(new(0,0,0),new(2,1,0)),null,"but cannot step up below it");
        Same(new Map("1_0").Far(new(0,1,0),new(2,0,0)),null,"nor step down into it");
        // Standing takes two cells, and three on a slab.
        foreach (var (roof,ground,slab) in new[] {(1,false,false),(2,true,false),(3,true,true)})
        {
            float On(float top) => new Ground(c=>c.Y<0 || c.Y>=roof ? new(false,1) : c.Y==0 && top>0 ? new(false,top) : new(true,float.NaN)).Feet(new(0,0,0));
            Same(!float.IsNaN(On(0)),ground,$"{roof} free cells above the ground {(ground ? "are" : "are not")} enough");
            Same(!float.IsNaN(On(.5f)),slab,$"and on a slab they {(slab ? "are" : "are not")}");
        }
        // From a slab to a slab one higher they need more room above the head than from the ground.
        foreach (var (roof,free) in new[] {(3,false),(4,true)})
        {
            var stairs=new Ground(c=>c.Y<c.X || c.Y>=roof && c.X==0 ? new(false,1) : c.Y==c.X ? new(false,.5f) : new(true,float.NaN));
            Same(stairs.Step(new(0,0,0),.5f,1,0),free ? new Cell(1,1,0) : (Cell?)null,free ? "with a block more they step up from slab to slab" : "a low ceiling stops a step up from slab to slab");
            Same(stairs.Step(new(1,1,0),1.5f,-1,0),free ? new Cell(0,0,0) : (Cell?)null,free ? "and down again" : "and a step down below it");
        }
        // A door stands at x=1, y=1 in a wall. In front of it is a step, a slab or a path that is a little lower.
        // The floor below the door itself can be a slab or a path too, with a wall right above the door.
        foreach (var floor in new[] {1f,.9375f,.5f})
        foreach (var (front,feet,name) in new[] {(1f,1,"a full block"),(.5f,0,"a slab one lower"),(.9375f,0,"a path"),(float.NaN,0,"a step down")})
        {
            var porch=new Ground(c=>c.Y<0 ? new(false,1) : c.X==1 ? (c.Y is 1 or 2 ? new(false,float.NaN) : new(false,c.Y==0 ? floor : 1)) :
                c.X==0 && c.Y==0 && !float.IsNaN(front) ? new(false,front) : c.X==2 && c.Y==0 ? new(false,1) : new(true,float.NaN));
            Same(porch.Sill(new(1,1,0)),floor,"a door has the level of the floor below it");
            Same(porch.Step(new(1,1,0),floor,-1,0),new Cell(0,feet,0),$"from a door they get onto {name}");
            Same(porch.Step(new(1,1,0),floor,1,0),new Cell(2,1,0),"and into the house");
        }
        foreach (var (sign,name) in new[] {('f',"a fence"),('c',"a chest"),('~',"water")})
            Same(new Map("0"+sign+"0").Far(new(0,0,0),new(2,0,0)),null,name+" is not walked over");

        // Every way back is as long
        var hill=new Map("0123210","0#h#h#0","00h1h00","#00000#");
        var near=hill.From(new(0,0,0)).Everywhere();
        check(near.Count>20,"the hill can be walked");
        check(near.All(c=>hill.Far(new(0,0,0),c.Key)==c.Value),"both searches agree about every cell");
        check(near.All(c=>hill.Far(c.Key,new(0,0,0))==c.Value),"every way back is as long");

        // Doors
        var house=new Map("0000#000","0000D000","0000#000");
        var way=house.From(new(0,0,0)).To(new Cell(7,0,2));
        Same(way?[^1].Cost,9,"a door is on the way");
        int door=way.ToList().FindIndex(s=>s.Door!=null);
        Same((way[door-1].At,way[door].Door,way[door].At),(new Cell(3,0,1),(Cell?)new Cell(4,0,1),new Cell(5,0,1)),"they stop before the door and go on behind it");
        var corners=Ways.Corners(way,house.Ground.Feet);
        Same(corners[^1],new Cell(3,0,1),"a walk ends before the door");

        // A path is worth a way that is up to a third longer
        var lawn=new Map(Enumerable.Repeat(new string('0',31),12).ToArray());
        Ways Along(int row,int from,int to) => new(new(from,0,0),c=>Ways.Sides(c).Where(s=>s.X>=0 && s.X<31 && s.Z>=0 && s.Z<12).Select(s=>new Ways.Link(s,1,null,s.Z==row ? 0 : 3)),12000);
        var used=Along(2,0,30).To(new Cell(30,0,0));
        check(used.Count(s=>s.At.Z==2)>25,"they walk along a path that lies beside their way");
        Same(used[^1].Cost,34,"and the way is as long as it is");
        Same(Along(9,0,30).To(new Cell(30,0,0))[^1].Cost,30,"a path that is far away is not worth it");
        Same(Along(2,0,4).To(new Cell(4,0,0))[^1].Cost,4,"nor for a few steps");

        // Several goals
        Same(field.From(new(10,0,10)).To(new(30,0,10),new(10,0,13),new(0,0,0))?[^1].At,new Cell(10,0,13),"the nearest goal wins");
        Same(field.From(new(10,0,10)).To(),null,"no goal, no way");
        var twice=shut.From(new(0,0,0));
        Same(twice.To(new Cell(4,0,0)),null,"a place behind a wall is not found");
        int before=shut.Looked;
        Same(twice.To(new Cell(4,0,2)),null,"nor is the next one");
        Same(shut.Looked,before,"and the second time takes no search");
        Same(twice.To(new Cell(2,0,2))?[^1].Cost,4,"while others are still found");

        // Corners
        var bend=new Map("0000","###0","0000");
        Same(string.Join(" ",Ways.Corners(bend.From(new(0,0,0)).To(new Cell(0,0,2)),bend.Ground.Feet).Select(c=>$"{c.X},{c.Z}")),
            "0,0 3,0 3,2 0,2","a walk goes from corner to corner");
        var slope=new Map("000111");
        Same(string.Join(" ",Ways.Corners(slope.From(new(0,0,0)).To(new Cell(5,1,0)),slope.Ground.Feet).Select(c=>c.X)),"0 2 3 5","and stops at each side of a step");
        Same(Ways.Corners(slope.From(new(0,0,0)).To(new Cell(0,0,0)),slope.Ground.Feet).Single(),new Cell(0,0,0),"someone who is there goes to the middle of the cell");
        var line=new Map(new string('0',40));
        Same(string.Join(" ",Ways.Corners(line.From(new(0,0,0)).To(new Cell(39,0,0)),line.Ground.Feet).Select(c=>c.X)),"0 12 24 36 39","a long straight has points in between");
        Console.WriteLine("PASS villagers find ways over steps and across the whole village");
    }
}
