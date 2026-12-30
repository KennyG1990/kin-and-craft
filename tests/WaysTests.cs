using VillageSample;

// #156. Villagers find every place in the village that a person can walk to.
static class WaysTests
{
    // A map from above. A digit is ground of that height, h a slab on the ground, H a slab one higher, f a fence,
    // c a chest, # a high wall, D a door that opens to the east and west, _ ground below a low ceiling, ~ water, s some snow,
    // S deep snow.
    sealed class Map
    {
        readonly string[] rows;
        internal readonly Ground Ground;
        internal int Looked;
        internal Map(params string[] rows) { this.rows=rows; Ground=new(In); }
        internal Fill Raw(Cell c) => In(c);
        internal bool Door(int x,int z) => Sign(x,z)=='D';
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
                's' => c.Y==0 ? new(false,.125f) : open,
                'S' => c.Y==0 ? new(false,.25f) : open,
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

    // As simple as it can be: again and again through everything until nothing gets nearer.
    static Dictionary<Cell,int> Slow(Cell start,Func<Cell,IEnumerable<Ways.Link>> links,Func<Ways.Link,int> cost)
    {
        var far=new Dictionary<Cell,int> {[start]=0};
        for (bool more=true;more;)
        {
            more=false;
            foreach (var (cell,here) in far.ToArray())
                foreach (var link in links(cell))
                    if (!far.TryGetValue(link.To,out int old) || old>here+cost(link)) { far[link.To]=here+cost(link); more=true; }
        }
        return far;
    }
    // Cells above each other that are equally far away can come in any order.
    sealed class ByPlace : IEqualityComparer<Cell>
    {
        public bool Equals(Cell a,Cell b) => a.X==b.X && a.Z==b.Z;
        public int GetHashCode(Cell c) => c.X;
    }

    internal static void Run(Action<bool,string> check)
    {
        // #632. A point counts as reached by whoever goes past it, not by whoever still comes, stands, or is too far to the side.
        // #933. The way back to the middle of a village led past a bowtorn that hits at 29 blocks. Then one that leads away from it, and one that stays far enough from it.
        check(Course.Nears((-20,45),(-3,-3),(-8,32),30) && Course.Nears((0,40),(0,-40),(0,0),30),"The way home leads past something that shoots, and nobody notices");
        check(!Course.Nears((-20,45),(-32,58),(-8,32),30) && !Course.Nears((0,18),(0,18),(0,0),30) && !Course.Nears((60,40),(60,-40),(0,0),30) && !Course.Nears((0,60),(0,31),(0,0),30),"Nobody dares to go where it does not reach them");
        check(Course.Passed((0,0),(1,0),(.6,.1),.25),"Somebody went past a point, and it does not count");
        check(!Course.Passed((0,0),(.5,0),(.6,.1),.25),"A point counts although they have not come to it yet");
        check(!Course.Passed((0,0),(1,0),(.6,.4),.25),"A point counts that they only saw from afar");
        check(!Course.Passed((.6,.1),(.6,.1),(.6,.1),.25),"Somebody who stands still went past a point");
        check(Course.Passed((.1,0),(1,0),(0,0),.25),"The point that they start from still holds them back");
        for (double turn=0;turn<6.2;turn+=.4) check(Course.Passed((.15*Math.Cos(turn),.15*Math.Sin(turn)),(.15*Math.Cos(turn+.5),.15*Math.Sin(turn+.5)),(0,0),.25),"Somebody can still run around a point");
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
        // #265. Snow is no obstacle, and somebody can work from it. A slab is too high for that.
        var winter=new Map("0sSS0","0f#c0","0S1sS");
        Same(winter.Far(new(0,0,0),new(4,0,0)),4,"they walk over snow as over the ground");
        Same(winter.Far(new(0,0,2),new(2,1,2)),2,"and step from it onto a block");
        Same((winter.Ground.Clear(new(1,0,0)),winter.Ground.Clear(new(2,0,0)),winter.Ground.Clear(new(0,0,0))),(true,true,true),"they work on snow, however deep it is");
        Same((winter.Ground.Clear(new(1,0,1)),winter.Ground.Clear(new(3,0,1)),new Map("h").Ground.Clear(new(0,0,0))),(false,false,false),"but not on a fence, a chest or a slab");
        // Standing takes two cells, and three on a slab.
        foreach (var (roof,ground,slab) in new[] {(1,false,false),(2,true,false),(3,true,true)})
        {
            float On(float top) => new Ground(c=>c.Y<0 || c.Y>=roof ? new(false,1) : c.Y==0 && top>0 ? new(false,top) : new(true,float.NaN)).Feet(new(0,0,0));
            Same(!float.IsNaN(On(0)),ground,$"{roof} free cells above the ground {(ground ? "are" : "are not")} enough");
            Same(!float.IsNaN(On(.5f)),slab,$"and on a slab they {(slab ? "are" : "are not")}");
        }
        // #314. Whoever is in the air looks from where they land.
        foreach (var (up,lands) in new[] {(1,true),(2,true),(3,true),(4,false)})
            Same(new Ground(c=>c.Y<0 ? new(false,1) : new(true,float.NaN)).Landing(new(0,up,0)),lands ? new Cell(0,0,0) : (Cell?)null,
                $"{up} blocks above the ground they {(lands ? "land on it" : "do not count on it")}");
        Same(new Ground(c=>c.Y<0 ? new(false,1) : c.Y==0 ? new(false,.5f) : new(true,float.NaN)).Landing(new(0,1,0)),new Cell(0,0,0),"or on a slab");
        Same(new Ground(c=>c.Y<0 ? new(false,1) : c.Y==0 ? new(false,float.NaN) : new(true,float.NaN)).Landing(new(0,1,0)),null,"but not on a chest");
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
            Same(porch.Landing(new(1,1,0)),null,"nobody is in the air in a doorway");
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

        // #262. The quick search against a slow and plain one, on wild ground far below and above zero, with doors and paths
        var dice=new Random(262); int seen=0, ways=0, unlike=0, shuffled=0, longer=0, wrong=0, bare=0;
        for (int n=0;n<60;n++)
        {
            int size=dice.Next(6,40), ox=dice.Next(-600,600), oz=dice.Next(-600,600), oy=dice.Next(-20,20);
            var signs=string.Concat(Enumerable.Range(0,size*size).Select(_=>"00000001111112hH#D_fsS"[dice.Next(22)]));
            var rows=Enumerable.Range(0,size).Select(z=>signs.Substring(z*size,size)).ToArray();
            var plain=new Map(rows);
            Fill Moved(Cell c) => plain.Raw(new(c.X-ox,c.Y-oy,c.Z-oz));
            var quick=new Ground(Moved);
            Cell Move(Cell c) => new(c.X+ox,c.Y+oy,c.Z+oz);
            int Bare(Cell c) => (c.X*31+c.Z*17)%5==0 ? 0 : 3;
            IEnumerable<Ways.Link> Links(Cell c)
            {
                foreach (var side in Ways.Sides(c))
                    if (quick.Step(c,quick.Feet(c),side.X-c.X,side.Z-c.Z) is { } next) yield return new(next,1,null,Bare(next));
                    else if (plain.Door(side.X-ox,side.Z-oz) && side.Z==c.Z) yield return new(new(2*side.X-c.X,c.Y,c.Z),2,side,1);
            }
            var start=Enumerable.Range(0,size*size).Select(i=>Move(new(i%size,0,i/size))).FirstOrDefault(c=>quick.Feet(c)==c.Y,Move(new(0,0,0)));
            var slow=Slow(start,Links,l=>l.Cost); var hard=Slow(start,Links,l=>10*l.Cost+l.Rough);
            var fast=new Ways(start,Links,100000).Everywhere();
            seen+=slow.Count;
            if (fast.Count!=slow.Count || slow.Any(s=>!fast.TryGetValue(s.Key,out int far) || far!=s.Value)) unlike++;
            if (!new Ways(start,Links,100000).Nearest().SequenceEqual(slow.OrderBy(s=>s.Value).ThenBy(s=>s.Key.X).ThenBy(s=>s.Key.Z).Select(s=>s.Key),new ByPlace())) shuffled++;
            foreach (var goal in slow.Keys.Where(_=>dice.Next(12)==0))
            {
                ways++;
                var found=new Ways(start,Links,100000).To(goal); int whole=0;
                for (int i=1;i<found.Count;i++) whole+=Links(found[i-1].At).Where(l=>l.To==found[i].At).Min(l=>10*l.Cost+l.Rough);
                if (whole!=hard[goal]) longer++;
            }
            // Everywhere, also where it has been before and has forgotten nothing.
            var fresh=new Ground(Moved);
            foreach (var c in Enumerable.Range(0,4000).Select(_=>Move(new(dice.Next(-90,90),dice.Next(-12,12),dice.Next(-90,90)))))
            {
                float a=fresh.Feet(c), b=new Ground(Moved).Feet(c);
                if (!a.Equals(b)) wrong++;
                if (fresh.Clear(c)!=((Moved(c).Open || Moved(c).Top is .125f or .25f) && Moved(c with {Y=c.Y+1}).Open && Moved(c with {Y=c.Y-1}).Top==1)) bare++;
            }
        }
        check(seen>4000 && unlike==0,$"the quick search finds the same {seen} cells as a slow one, just as far away. {unlike} times it did not");
        Same(shuffled,0,"and goes through them from the nearest to the furthest");
        check(ways>300 && longer==0,$"{ways} ways through doors and beside paths are the best ones. {longer} are not");
        Same((wrong,bare),(0,0),"what was seen of the ground is remembered at the right place");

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

        // #363. In straight lines
        void Straight()
        {
        string Points(Map map,Cell from,Cell to,Func<Cell,bool> path=null) =>
            string.Join(" ",Ways.Lines(map.From(from).To(to),map.Ground,path).Select(p=>FormattableString.Invariant($"{p.X-.5:0.#},{p.Z-.5:0.#}")));
        var open=new Map(Enumerable.Repeat(new string('0',60),60).ToArray());
        int bent=0;
        for (int x=0;x<=20;x++) for (int z=0;z<=20;z++)
        {
            var far=new Cell(30+x-10,0,30+z-10); var from=new Cell(30,0,30);
            if (far==from) continue;
            var line=Ways.Lines(open.From(from).To(far),open.Ground);
            double length=line.Zip(line.Skip(1)).Sum(p=>Math.Sqrt(Math.Pow(p.First.X-p.Second.X,2)+Math.Pow(p.First.Z-p.Second.Z,2)));
            if (length>Math.Sqrt(Math.Pow(far.X-30,2)+Math.Pow(far.Z-30,2))+.001 || line.Count>3) bent++;
        }
        Same(bent,0,"across open ground they walk in one line, whatever the direction");
        Same(Points(open,new(0,0,0),new(30,0,40)),"0,0 7.2,9.6 12.6,16.8 19.8,26.4 25.2,33.6 30,40","and a long one has points in between, no two of them as far apart as the two before");
        Same(Points(bend,new(0,0,0),new(0,0,2)),"0,0 3,0 3,2 0,2","no shoulder touches the corner of a wall");
        var wall=new Map("00000000","00000000","00000000","####0000","00000000","00000000");
        Same(Points(wall,new(0,0,0),new(0,0,5)),"0,0 4,2 4,4 0,5","around a wall they go from corner to corner");
        Same(Points(new Map("0f00","0000","0000"),new(0,0,0),new(3,0,2)),"0,0 0,1 3,2","nor a fence");
        Same(Points(new Map("33333","33333","33300","33300"),new(0,3,3),new(4,3,1)),"0,3 2,1 4,1","nobody walks with one foot over an edge");
        Same(Points(new Map("000123","000123","000123","000123"),new(0,0,0),new(5,3,3)),"0,0 5,3","they go up a slope at an angle");
        Same(Points(new Map("321000","321000","321000","321000"),new(0,3,0),new(5,0,3)),"0,0 5,3","and down");
        Same(Points(new Map("0000","000_","001_","0000"),new(0,0,0),new(3,0,3)) is var low && low.Split(' ').Length>2,true,"and not under something where the head does not fit");
        Same(Ways.Lines(house.From(new(0,0,0)).To(new Cell(0,0,0)),house.Ground).Count,1,"who is there stays there");
        // A villager is .58 wide and 1.8 high, and whoever has one side on a step stands on it with all of them. True when something is
        // in the way. This looks much closer than the rule does.
        bool Hits(Map map,(double X,double Z,Cell Of) p,(double X,double Z,Cell Of) q)
        {
            double far=Math.Sqrt(Math.Pow(p.X-q.X,2)+Math.Pow(p.Z-q.Z,2)); float level=map.Ground.Feet(p.Of);
            Cell? On(int x,int z) => Enumerable.Range((int)level-2,5).Select(y=>new Cell(x,y,z)).Where(c=>Math.Abs(map.Ground.Feet(c)-level)<=1).Cast<Cell?>().FirstOrDefault();
            for (double t=0;t<=far;t+=.02)
            {
                double x=p.X+(q.X-p.X)*t/far, z=p.Z+(q.Z-p.Z)*t/far;
                if (On((int)Math.Floor(x),(int)Math.Floor(z)) is not { } mine) return true;
                var under=new[] {(-.29,-.29),(.29,-.29),(-.29,.29),(.29,.29)}.Select(o=>((int)Math.Floor(x+o.Item1),(int)Math.Floor(z+o.Item2))).Distinct().ToArray();
                if (under.Any(c=>On(c.Item1,c.Item2)==null)) return true;
                float top=under.Max(c=>map.Ground.Feet(On(c.Item1,c.Item2).Value));
                if (under.Any(c=>Enumerable.Range((int)Math.Ceiling(top),2).Any(y=>y<top+1.8f && !map.Raw(new(c.Item1,y,c.Item2)).Over))) return true;
                level=map.Ground.Feet(mine);
            }
            return false;
        }
        Map With(params (int X,int Z,char Sign)[] set)
        {
            var rows=Enumerable.Range(0,18).Select(z=>Enumerable.Repeat(set.Any(s=>s.X<0 && z<=s.Z) ? '1' : '0',18).ToArray()).ToArray();
            foreach (var (x,z,sign) in set.Where(s=>s.X>=0)) rows[z][x]=sign;
            return new(rows.Select(r=>new string(r)).ToArray());
        }
        Cell On(Map map,int x,int z) => new(x,float.IsNaN(map.Ground.Feet(new(x,0,z))) ? 1 : 0,z);
        // Both stopped somebody in the game's own walking, in one of fifteen ways across the place (#363).
        foreach (var (map,what) in new[] {(With((8,8,'1'),(8,7,'_')),"a low ceiling behind a block"),(With((8,8,'1'),(8,9,'_')),"a low ceiling before a block"),
            (With((-1,8,'1'),(8,8,'2')),"a block on the edge of a terrace")})
        {
            int hit=0, slid=0, tried=0;
            for (int x=0;x<18;x++) for (int to=0;to<18;to++)
            {
                var line=Ways.Lines(map.From(On(map,x,15)).To(On(map,to,1)),map.Ground); tried++;
                if (line.Zip(line.Skip(1)).Any(p=>Hits(map,p.First,p.Second))) hit++;
                // Where they climb the terrace at an angle they slide along it for most of a block.
                foreach (var (p,q) in line.Zip(line.Skip(1)))
                    if (map.Raw(new(8,1,8)).Top==1 && p.Z>9.29 && q.Z<9 && p.X+(q.X-p.X)*(p.Z-9.29)/(p.Z-q.Z) is var at && Math.Sign(q.X-p.X) is var side &&
                        side!=0 && at+side*.29<(side>0 ? 8 : double.MaxValue) && at+side*.29>(side<0 ? 9 : double.MinValue) && (side>0 ? 8-at : at-9)<.7) slid++;
            }
            Same($"{hit} {slid}","0 0",$"nobody gets stuck at {what}, on {tried} ways");
        }
        // #387. Something runs right behind them. By the cells of the way it would often count as being on the way ahead.
        int planned=0, turned=0, missedIt=0, looks=0;
        for (int x=0;x<=40;x+=2) for (int z=0;z<=40;z+=2)
        {
            var (from,far)=(new Cell(30,0,30),new Cell(10+x,0,10+z));
            if (Math.Abs(far.X-30)+Math.Abs(far.Z-30)<12) continue;
            var way=open.From(from).To(far); var cells=way.Select(s=>s.At).ToArray(); var real=Ways.Walked(way,open.Ground);
            double all=Math.Sqrt(Math.Pow(far.X-30,2)+Math.Pow(far.Z-30,2)), dx=(far.X-30)/all, dz=(far.Z-30)/all;
            for (double at=0;at<all-7;at+=.5) foreach (double gap in new[] {1.5,3,4.5,6})
            {
                (double,double,double) me=(30.5+dx*at,0,30.5+dz*at), behind=(30.5+dx*(at-gap),0,30.5+dz*(at-gap)), ahead=(30.5+dx*(at+gap+1),0,30.5+dz*(at+gap+1));
                looks++;
                if (Ways.Cuts(cells,me,behind,4)) planned++;
                if (Ways.Cuts(real,me,behind,4)) turned++;
                if (!Ways.Cuts(real,me,ahead,4)) missedIt++;
            }
        }
        check(planned>0,$"by the planned cells they would turn away from something behind them, {planned} times of {looks}");
        Same($"{turned} {missedIt}","0 0",$"they do not turn away from something behind them, and always from something in front, {looks} times");
        var each=Ways.Walked(open.From(new(0,0,0)).To(new Cell(14,0,38)),open.Ground);
        check(each[0]==new Cell(0,0,0) && each[^1]==new Cell(14,0,38) && each.Zip(each.Skip(1)).All(p=>Math.Abs(p.First.X-p.Second.X)<=1 && Math.Abs(p.First.Z-p.Second.Z)<=1),"and the way has a place for every block");
        Same((int)Math.Round(Ways.Left(Ways.Walked(open.From(new(0,0,0)).To(new Cell(9,0,0)),open.Ground),(.5,0,.5))),9,"so far is it");
        // #398. A wolf cuts off whoever runs home past it. From behind it does not get to them.
        int metAhead=0, metBehind=0, asked=0;
        foreach (double gap in new[] {1.5,3,5,7,10,15}) foreach (double home in new[] {9,14,19,30,50}) for (int turn=0;turn<=180;turn+=15)
        {
            var (x,z)=(Math.Cos(turn*Math.PI/180)*gap,Math.Sin(turn*Math.PI/180)*gap);
            if (turn<=30 && gap<home) { asked++; if (Ways.Meets((0,0),(home,0),(x,z))) metAhead++; }
            if (turn>=120) { if (Ways.Meets((0,0),(home,0),(x,z))) metBehind++; }
        }
        Same($"{metAhead} {metBehind}",$"{asked} 0","something ahead of them can cut them off, and something behind them cannot");
        check(Ways.Meets((17.2,63.5),(42.5,11),(25.8,61.4)),"at the edge of the village they do not turn round and run home past the wolf");
        check(!Ways.Meets((0,0),(0,0),(3,0)),"who is there is there");
        Func<Cell,bool> trail=c=>c.Z==0 && c.X<=10 || c.X==10;
        Ways Trail(Cell from) => new(from,c=>Ways.Sides(c).Where(s=>s.X>=0 && s.X<31 && s.Z>=0 && s.Z<12).Select(s=>new Ways.Link(s,1,null,trail(s) ? 0 : 3)),12000);
        var kept=Ways.Lines(Trail(new(0,0,0)).To(new Cell(10,0,10)),lawn.Ground,trail);
        bool Beside(double x,double z) => new Cell((int)Math.Floor(x),0,(int)Math.Floor(z)) is var c && (trail(c) || Ways.Sides(c).Any(trail));
        check(kept.Count>2 && kept.Zip(kept.Skip(1)).All(p=>Enumerable.Range(0,101).All(n=>Beside(p.First.X+(p.Second.X-p.First.X)*n/100,p.First.Z+(p.Second.Z-p.First.Z)*n/100))),"whoever follows a path does not cut its corner: "+string.Join(" ",kept.Select(p=>$"{p.Of.X},{p.Of.Z}")));
        // Rough land, and nothing that they walk through
        var dice=new Random(363); int lines=0, bad=0, turns=0, corners=0; double walked=0, steps=0; var watch=new System.Diagnostics.Stopwatch();
        for (int n=0;n<400;n++)
        {
            var land=new Map(Enumerable.Range(0,40).Select(_=>new string(Enumerable.Range(0,40).Select(_=>"0000000000000000111#cf_h2_"[dice.Next(26)]).ToArray())).ToArray());
            Cell? Stands(int x,int z) => Enumerable.Range(0,3).Select(y=>new Cell(x,y,z)).Where(c=>!float.IsNaN(land.Ground.Feet(c))).Cast<Cell?>().FirstOrDefault();
            if (Stands(dice.Next(40),dice.Next(40)) is not { } a || Stands(dice.Next(40),dice.Next(40)) is not { } b || land.From(a).To(b) is not { } way) continue;
            watch.Start();
            var line=Ways.Lines(way,land.Ground);
            watch.Stop();
            lines++; turns+=line.Count; corners+=Ways.Corners(way,land.Ground.Feet).Count; steps+=way[^1].Cost;
            foreach (var (p,q) in line.Zip(line.Skip(1)))
            {
                double far=Math.Sqrt(Math.Pow(p.X-q.X,2)+Math.Pow(p.Z-q.Z,2)); walked+=far;
                if (Hits(land,p,q)) bad++;
            }
        }
        check(lines>200 && bad==0,$"{lines} ways over rough land touch nothing ({bad})");
        check(turns<corners && walked<steps,$"with {turns} points instead of {corners}, {walked:0} blocks instead of {steps:0}, and {watch.Elapsed.TotalMilliseconds/lines:0.00} ms each");
        }
        Straight();
        Console.WriteLine("PASS villagers find ways over steps and across the whole village");
    }
}
