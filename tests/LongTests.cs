using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VillageSample;

// #273. What a village looks like to the simulation after months. Somebody fells a tree at another place for every order,
// comes back to the first ones when they have grown again, and sleeps when they are tired.
static class LongTests
{
    const int Forest=3000; // Different places before the first tree is there again.

    internal static string Folder(string world) => Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"),"residents",
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(world)))[..24]);

    internal static (long Bytes,int Places,int Changes) Record(string world)
    {
        string root=Folder(world);
        using var map=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"latest.json")));
        var m=map.RootElement;
        return (new FileInfo(Path.Combine(root,m.GetProperty("Digest").GetString()+".sim")).Length,m.GetProperty("Sites").GetArrayLength(),m.GetProperty("Revision").GetInt32());
    }

    internal static async Task<Proposal> Settler()
    {
        using var first=await SpecialistTests.Hire("arborist",Guid.NewGuid().ToString("N"));
        return first.Survey.Grant.Terms;
    }

    static WorkSurvey At(Proposal t,Grant grant,int n)
    {
        int tree=n%Forest;
        return new(grant,new[] {new WorkSite("tools",new Site(4,4,1,0),1,true,false),new WorkSite("tree",new Site(100+tree%60,4,100+tree/60,0),9,true,false),
            new WorkSite("store",new Site(7,4,1,0),1,true,true),new WorkSite("bed",t.Bed,2,true,false)},17,-1,0);
    }

    internal static Task Fell(Proposal t,Grant grant,int n) => Finish(t,grant,Guid.NewGuid().ToString("N"),"equip",n);

    static async Task Finish(Proposal t,Grant grant,string order,string stage,int n)
    {
        var job=Society.Actions.JobOf("arborist",order);
        var view=At(t,grant,n);
        using var work=new Society.Actions(t.World,t.Person,"arborist-"+order) {Survey=view};
        while (true)
        {
            var s=await work.NextOf(job,stage);
            if (await work.Settle(s,true,4)!="completed") throw new Exception("Refused "+s.Offer.Verb);
            if (s.Offer.Verb=="deposit") break;
            if (s.Offer.Verb!="walk") stage=Society.Actions.OutputOf(job,stage);
        }
        if (work.ConfirmedEnergy<40) rested=await Society.ResidentClock.Slept(t.World,t.Person,view with {Sites=view.Sites.Where(s=>s.Name=="bed").ToArray(),Night=++nights,WakeAt=39,Hour=34});
    }
    static long nights=1000;
    static int rested;

    // A village of an older version, stopped in the middle of an order. tests/records/plain was written with this by the
    // version before #273, which kept everything for good.
    internal sealed record Left(Proposal Terms,string Order,string Stage);
    static string Records => Path.Combine("tests","records","plain");
    internal static async Task Leave(string folder)
    {
        var t=await Settler();
        for (int n=0;n<8;n++) await Fell(t,new Grant(t,"",false),n);
        string order=Guid.NewGuid().ToString("N");
        var job=Society.Actions.JobOf("arborist",order);
        using var work=new Society.Actions(t.World,t.Person,"arborist-"+order) {Survey=At(t,new Grant(t,"",false),8)};
        string stage=job.First;
        while (stage==job.First)
        {
            var s=await work.NextOf(job,stage);
            await work.Settle(s,true,4);
            if (s.Offer.Verb!="walk") stage=Society.Actions.OutputOf(job,stage);
        }
        await Society.ResidentClock.Release();
        Directory.CreateDirectory(folder);
        string root=Folder(t.World);
        using var map=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"latest.json")));
        foreach (var file in new[] {"host.json","latest.json",map.RootElement.GetProperty("Digest").GetString()+".sim"}) File.Copy(Path.Combine(root,file),Path.Combine(folder,file),true);
        File.WriteAllText(Path.Combine(folder,"left.json"),JsonSerializer.Serialize(new Left(t,order,stage)));
    }

    internal static async Task Takeover(Action<bool,string> check)
    {
        var left=JsonSerializer.Deserialize<Left>(File.ReadAllText(Path.Combine(Records,"left.json")));
        var t=left.Terms;
        string root=Folder(t.World);
        if (Directory.Exists(root)) Directory.Delete(root,true);
        Directory.CreateDirectory(root);
        var before=Directory.GetFiles(Records).Where(f=>Path.GetFileName(f)!="left.json").ToDictionary(Path.GetFileName,File.ReadAllBytes);
        foreach (var (name,data) in before) File.WriteAllBytes(Path.Combine(root,name),data);
        var grant=new Grant(t,"",false);
        var job=Society.Actions.JobOf("arborist",left.Order);
        check(await Society.ResidentClock.Reconcile(t.World,t.Person,job,left.Stage,false,new Site(4,4,2,0))==Reconciled.Open,"the order of the older version is still open");
        check(before.All(f=>File.ReadAllBytes(Path.Combine(root,"before-folding",f.Key)).AsSpan().SequenceEqual(f.Value)),"its last record is kept as it was");
        // The computer went off while host.json was written, or somebody put the old one back beside a newer record.
        string manifest=Path.Combine(root,"host.json"), whole=File.ReadAllText(manifest);
        foreach (var (text,what) in new[] {("","an empty host.json"),(whole[..40],"half of host.json"),(Encoding.UTF8.GetString(before["host.json"]),"the old host.json")})
        {
            await Society.ResidentClock.Release();
            File.WriteAllText(manifest,text);
            check(await Society.ResidentClock.Reconcile(t.World,t.Person,job,left.Stage,false,new Site(4,4,2,0))==Reconciled.Open && File.ReadAllText(manifest)==whole,what+" does not lock the village");
        }
        await Finish(t,grant,left.Order,left.Stage,8);
        check(true,"the order that it began is finished");
        await Society.ResidentClock.Release();
        File.WriteAllBytes(manifest,before["host.json"]);
        await Society.ResidentClock.Reconcile(t.World,t.Person,job,left.Stage,false,new Site(4,4,2,0));
        check(before.All(f=>File.ReadAllBytes(Path.Combine(root,"before-folding",f.Key)).AsSpan().SequenceEqual(f.Value)),"the kept record is never replaced by a newer one");
        for (int n=9;n<30;n++) await Fell(t,grant,n);
        var now=Record(t.World);
        check(now.Places<=13,$"nobody knows more than a few places: {now.Places}");
        for (int n=0;n<30;n++) await Fell(t,grant,n%9);
        var later=Record(t.World);
        check(later.Places==now.Places && later.Bytes<before.Values.Max(b=>b.Length)/2,$"the record stays small: {now} and after 30 more orders {later}");
        await BusyTests.Disturbed(check,90,t.World);
        check(rested==100,$"from now on a night gives enough for a day of work: {rested}");
        await Society.ResidentClock.Release();
        check(File.ReadAllText(Path.Combine(root,"host.json")).Contains("retainHabitatChanges"),"old changes may be folded from now on");
    }

    // Two people of one village. One dies in the middle of a step, and the other works on for a long time.
    internal static async Task Forgotten(Action<bool,string> check,bool working)
    {
        static JsonDocument Inside(string world)
        {
            string root=Folder(world);
            using var map=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"latest.json")));
            using var file=File.OpenRead(Path.Combine(root,map.RootElement.GetProperty("Digest").GetString()+".sim"));
            var head=new byte["SocietySim.Host/E\n".Length+32];
            file.ReadExactly(head);
            if (Encoding.ASCII.GetString(head,0,17)!="SocietySim.Host/E") throw new Exception("Another format.");
            using var open=new System.IO.Compression.BrotliStream(file,System.IO.Compression.CompressionMode.Decompress);
            return JsonDocument.Parse(open);
        }
        static int Changes(string world) { using var doc=Inside(world); return doc.RootElement.GetProperty("behavior").GetProperty("autonomy").GetProperty("changes").GetArrayLength(); }
        var worker=await Settler();
        string order=Guid.NewGuid().ToString("N");
        using var gone=await SpecialistTests.Hire("smith",order,90,worker.World,new Site(1,4,9,0));
        var step=await gone.NextSmith(order,"gather");
        if (working)
        {
            if (step.Offer.Verb!="walk" || await gone.Settle(step,true,4)!="completed") throw new Exception("No way to the work.");
            step=await gone.NextSmith(order,"gather");
        }
        check(step.Offer.Verb==(working ? "gather" : "walk"),"somebody dies in the middle of a step: "+step.Offer.Verb);
        var grant=new Grant(worker,"",false);
        long patience=Society.ResidentClock.Patience;
        try
        {
            for (int n=0;n<30;n++) await Fell(worker,grant,n);
            int held=Changes(worker.World);
            Society.ResidentClock.Patience=300;
            for (int n=30;n<50;n++) await Fell(worker,grant,n);
            int kept=Changes(worker.World);
            // #497. Up to v6.0.0 it held all of them. Now it holds none.
            check(kept<350,$"a step without an answer holds {held} changes, and {kept} once it was closed");
        }
        finally { Society.ResidentClock.Patience=patience; }
        // They were only far away, and are back.
        var t=gone.Survey.Grant.Terms;
        var job=Society.Actions.JobOf("smith",order);
        check(await Society.ResidentClock.Reconcile(t.World,t.Person,job,"gather",false,new Site(5,4,1,0))==Reconciled.Open,"whoever comes back still has their order");
        using var again=new Society.Actions(t.World,t.Person,order) {Survey=gone.Survey};
        var next=await again.NextSmith(order,"gather");
        check(await again.Settle(next,true,4)=="completed","and goes on with it: "+next.Offer.Verb);
        await Society.ResidentClock.Release();
    }

    // Prints how the record grows. Ends with an error where the simulation takes no more work.
    internal static async Task Grow(int orders)
    {
        var t=await Settler();
        var grant=new Grant(t,"",false);
        var clock=Stopwatch.StartNew();
        for (int n=0;n<orders;n++)
        {
            try { await Fell(t,grant,n); }
            catch (Exception e) { Console.WriteLine($"LONG ends at order {n}: {e.GetBaseException().Message} {Record(t.World)}"); throw; }
            if (n%100!=99) continue;
            Console.WriteLine($"LONG {n+1} orders {Record(t.World)} {clock.Elapsed.TotalMilliseconds/100:F0} ms each");
            clock.Restart();
        }
        await Society.ResidentClock.Release();
    }
}
