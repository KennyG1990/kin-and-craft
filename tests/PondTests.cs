using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using VillageSample;

// #698. A coast drawn as text: what a gate finds there, without the game.
static class PondTests
{
    // Each letter is one column: ~ sea, a digit so many blocks of sea, f fresh water, # stone, o loose stone, % rubble, L land, G gate. The surface is at 109, and the row number is z.
    sealed class Coast
    {
        internal readonly string[] Rows; internal readonly int Depth; readonly Dictionary<(int,int,int),char> changed=new(); internal int Reads;
        internal char Beside='L'; // What lies left and right of what is drawn. In the north is the sea.
        internal Coast(int depth,params string[] rows) { Rows=rows; Depth=depth; }
        internal void Put(int x,int y,int z,char what) => changed[(x,y,z)]=what;
        internal (int X,int Y,int Z)[] Gate => (from z in Enumerable.Range(0,Rows.Length) from x in Enumerable.Range(0,Rows[z].Length) where Rows[z][x]=='G' select (x,109,z)).ToArray();
        internal Matter At(int x,int y,int z)
        {
            Reads++;
            char c=changed.TryGetValue((x,y,z),out char put) ? put : z>=0 && z<Rows.Length && x>=0 && x<Rows[z].Length ? Rows[z][x] : z>=Rows.Length ? 'L' : z>=0 ? Beside : '~';
            int deep=char.IsDigit(c) ? c-'0' : Depth;
            if (char.IsDigit(c)) c='~';
            if (c=='G' && y<109) c='o'; // The gate is in the uppermost row, and the wall goes on below it.
            return c switch
            {
                'w' => new('~'), '~' or 'f' when y>109 => new('.'), '~' => y>109-deep ? new('~') : new('#',.05f,3), 'f' => y>109-deep ? new('f') : new('#',.05f,3),
                'L' => new('#',.05f,3), '.' => new('.'), 'G' => y==109 ? new('G') : new('.'),
                '#' => y>110 ? new('.') : new('#',.05f,3), '%' => y>110 ? new('.') : new('#',.8f,2), _ => y>110 ? new('.') : new('#',1,1)
            };
        }
        internal Basin Look(bool along=true) => PondScan.Look(Gate,along,At);
    }

    static string[] Bay(int wide,int deep,char wall='o',int thick=1,int gate=1)
    {
        // Land on three sides, and a wall in the north with a gate in its middle.
        var rows=new List<string>();
        for (int i=0;i<thick;i++) rows.Add("LL"+string.Concat(Enumerable.Range(0,wide).Select(x=>x>=wide/2 && x<wide/2+gate ? (i==thick-1 ? 'G' : '~') : wall))+"LL");
        for (int i=0;i<deep;i++) rows.Add("LL"+new string('~',wide)+"LL");
        return rows.ToArray();
    }

    internal static void Run(Action<bool,string> check)
    {
        var bay=new Coast(3,Bay(15,15)); var pond=bay.Look();
        check(pond.Sound && pond.Volume==15*15*3 && pond.Floor==225 && pond.Deepest==3 && Math.Abs(pond.Mean-3)<.01f && pond.DZ==1 && pond.Gates.Count==1,$"a bay of 15 by 15 behind a wall is a pond of 675 blocks ({pond.Problem} {pond.Volume})");
        check(pond.Wall.Length==44 && Math.Abs(pond.Seep-44)<.1f,$"a single wall of loose stone lets the sea through at each of its 44 blocks ({pond.Wall.Length}, {pond.Seep:0.0})");

        var thick=new Coast(3,"LLooooGooooLL","LL%%%%~%%%%LL".Replace('~','o'),"LLooooGooooLL","LL~~~~~~~~~LL","LL~~~~~~~~~LL","LL~~~~~~~~~LL");
        // The wall of the design: loose stone, rubble, loose stone. The gate has to reach through it, so here its passage is one row behind the sea.
        thick=new Coast(3,"LLoooo~ooooLL","LL%%%%~%%%%LL","LLooooGooooLL","LL~~~~~~~~~LL","LL~~~~~~~~~LL","LL~~~~~~~~~LL");
        var firm=thick.Look();
        check(firm.Sound && firm.Wall.Where(w=>w.First!=w.Last).All(w=>w.Leak is >.2f and <.5f && w.Hold>=4),$"three layers let less through than one and take more of a storm ({firm.Problem} {firm.Wall.FirstOrDefault()})");
        var tight=new Coast(3,Bay(15,15,'#')).Look();
        check(tight.Sound && tight.Seep<pond.Seep/10,$"mortared stone hardly lets anything through ({tight.Seep:0.00})");

        // Every single gap in the wall is named, wherever it is and however deep below the surface.
        int named=0, all=0; string wrong=null;
        foreach (int x in Enumerable.Range(2,15).Where(x=>x!=9)) foreach (int y in new[] {109,108,107})
        {
            var leaky=new Coast(3,Bay(15,15)); leaky.Put(x,y,0,'~'); all++;
            var found=leaky.Look();
            if (found.Problem=="open" && found.Where.Length==1 && found.Where[0]==(x,y,0)) named++; else wrong??=$"{x},{y}: {found.Problem} {string.Join(" ",found.Where)}";
        }
        check(named==all,$"each of {all} single gaps is named with its place {wrong}");

        foreach (var (from,wide) in new[] {(3,2),(11,3),(2,5),(10,7)})
        {
            var leaky=new Coast(3,Bay(15,15)); for (int x=from;x<from+wide;x++) for (int y=107;y<=109;y++) leaky.Put(x,y,0,'~');
            var found=leaky.Look(); int right=found.Where.Count(w=>w.Z==0 && w.X>=from && w.X<from+wide);
            check(wide*3<=PondScan.Widest ? found.Problem=="open" && found.Where.Length==wide*3 && right==wide*3 : found.Problem is "open" or "wide",$"an opening of {wide} by 3 is named with all of its blocks ({found.Problem} {right}/{found.Where.Length})");
            // Whoever closes exactly these blocks has a pond.
            foreach (var (x,y,z) in found.Where) leaky.Put(x,y,z,'o');
            check(leaky.Look().Sound,"and with stone in them the pond is closed");
        }

        // A winding shore with rocks in the water and two narrow mouths, one of them with a gate.
        var wild=new Coast(4,
            "LLL~~~~~~~~~~~~~~~~~LLLL",
            "LLLLooooGoooLLLLLLLLLLLL",
            "LLL~~~~~~~~~~2222LLLL~~~",
            "LL~~~~#~~~~~~~222LLL~~~~",
            "LL~~~~##~~~~~~~22LLL~~~~",
            "LLL~~~~~~~~~L~~222LL~~~~",
            "LLLL~~~1~~~~LL~~222~~~~~",
            "LLLL111111~~~LL~~LLLL~~~",
            "LLLLLL11LLLLLLLLLLLLLLLL") {Beside='~'};
        var opening=wild.Look();
        check(opening.Problem=="open" && opening.Where.Length is >0 and <=4 && opening.Where.All(w=>w.X is >=16 and <=20 && w.Z==6),$"on a winding shore the second mouth is named ({opening.Problem} {string.Join(" ",opening.Where)})");
        foreach (var (x,y,z) in opening.Where) wild.Put(x,y,z,'%');
        var closed=wild.Look();
        check(closed.Sound && closed.Deepest==4 && closed.Mean<4,$"and closed it is a pond with deep and shallow parts ({closed.Problem} {closed.Volume}, {closed.Mean:0.0})");

        // #844. A long channel through the shore. Closed at its far end it would make a pond that is too large to be one.
        foreach (int far in new[] {8,26})
        {
            var ditch=new Coast(3,Bay(12,12).Select((r,z)=>r+new string(z==7 ? '1' : 'L',far)+"~~~~").ToArray()) {Beside='~'};
            for (int x=14;x<16;x++) ditch.Put(x,109,7,'~');
            var there=ditch.Look();
            check(there.Problem=="open" && there.Where.Length==1 && there.Where[0].Z==7 && (far<10 ? there.Where[0].X==15+far : there.Where[0].X<=16),$"a channel of {far+2} blocks is closed {(far<10 ? "at the sea" : "close to the pond")} ({there.Problem} {string.Join(" ",there.Where)})");
            foreach (var (x,y,z) in there.Where) ditch.Put(x,y,z,'o');
            check(ditch.Look().Sound,"and then it is a pond");
        }

        // What is wrong in every other case.
        string Of(Coast c,bool along=true) => c.Look(along).Problem;
        check(Of(new Coast(3,"~~~~~","~~G~~","~~~~~","~~~~~") {Beside='~'})=="wide" ,"a gate alone in the open sea closes nothing off");
        check(Of(new Coast(1,Bay(15,15)))=="shallow","one block of water is too shallow");
        check(Of(new Coast(3,Bay(3,3)))=="small","a pond of 27 blocks is too small");
        var fresh=Bay(15,15).Select((r,z)=>z==0 ? r : r.Replace('~','f')).ToArray();
        check(Of(new Coast(3,fresh))=="fresh","fresh water is no pond for fish of the sea");
        check(Of(new Coast(3,new[] {"LLLLLLLLLLL","L~~~~~~~~~L","L~~~~~~~~~L"}.Concat(Bay(7,9).Select(r=>r)).ToArray()))=="nosea","between two closed waters nothing can come in");
        check(Of(new Coast(3,new[] {"LLLLL","LLGLL"}.Concat(Bay(1,9).Skip(1)).ToArray()))=="dry","a gate with land on one side is dry");
        var deep=new Coast(3,Bay(15,15)); for (int y=95;y<=109;y++) deep.Put(6,y,6,'9');
        check(Of(deep)=="deep","a hole below what a pond may be is named");
        var sunk=new Coast(3,Bay(15,15)); sunk.Put(9,110,0,'w');
        check(Of(sunk)=="under","a gate with water above it is too low");
        var second=new Coast(3,Bay(15,15)); second.Put(4,109,0,'G');
        check(second.Look().Gates.Count==2,"a second gate in the same wall belongs to the same pond");
        check(new Coast(3,Bay(31,31)).Look().Sound && !new Coast(3,Bay(36,36)).Look().Sound,"the largest pond is 32 blocks across");

        // How long it takes, for the largest pond and for one with an opening.
        foreach (var (what,coast) in new[] {("the largest pond",new Coast(8,Bay(32,32))),("the largest one with an opening",new Coast(8,Bay(32,32)))})
        {
            if (what.Contains("opening")) coast.Put(5,107,0,'~');
            coast.Look(); var watch=Stopwatch.StartNew(); for (int i=0;i<5;i++) coast.Look(); double ms=watch.Elapsed.TotalMilliseconds/5; coast.Reads=0; coast.Look();
            Console.WriteLine($"TIME {what}: {ms:0.0} ms, {coast.Reads} blocks read");
            check(ms<400,$"{what} is looked at in a bearable time");
        }
    }
}
