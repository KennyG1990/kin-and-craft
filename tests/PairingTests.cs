using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VillageSample;

// #147. Reopening a world save brings back the simulation from that same moment.
static class PairingTests
{
    internal static string Id() => Guid.NewGuid().ToString("N");
    static string Name(string world) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(world)))[..24];
    internal static string Folder(string world) => Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"),"residents",Name(world));
    internal static Dictionary<string,string> Files(string folder) => Directory.GetFiles(folder).Where(f=>Path.GetFileName(f) is not ("writer.lock" or "own.txt"))
        .ToDictionary(f=>f,f=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));
    internal static bool Same(Dictionary<string,string> a,Dictionary<string,string> b) => a.Count==b.Count && a.All(x=>b.GetValueOrDefault(x.Key)==x.Value);
    // A world save holds the record and the packed checkpoint. A copy of the record alone is an older save.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[],byte[]> contents=new();
    internal static byte[] Keep(string world)
    {
        var mark=Society.ResidentClock.Mark(world,out var content);
        if (mark!=null) contents.AddOrUpdate(mark,content);
        return mark;
    }
    internal static byte[] Content(byte[] mark) => mark!=null && contents.TryGetValue(mark,out var content) ? content : null;
    internal static Task<string> Open(string world,byte[] mark,bool reopened) => Society.ResidentClock.Pair(world,mark,Content(mark),reopened);
    internal static byte[] Unpacked(byte[] mark)
    {
        using var data=new MemoryStream();
        using (var zip=new System.IO.Compression.GZipStream(new MemoryStream(Content(mark)),System.IO.Compression.CompressionMode.Decompress)) zip.CopyTo(data);
        return data.ToArray();
    }
    internal static string Digest(byte[] mark) => JsonDocument.Parse(mark).RootElement.GetProperty("Digest").GetString();
    internal static Society.Actions Again(Society.Actions a)
    {
        var t=a.Survey.Grant.Terms;
        return new Society.Actions(t.World,t.Person,a.Assigned.Id) { Survey=a.Survey };
    }
    internal static async Task<string> Refused(Func<Task> action)
    {
        try { await action(); return null; }
        catch (Exception e) when (e is InvalidDataException or KeyNotFoundException) { return e.Message; }
    }

    // A rebuilt mod is a second copy of the code in the same process. These run inside that copy.
    static async Task<string> ActElsewhere(string survey,string order)
    {
        var view=JsonSerializer.Deserialize<WorkSurvey>(survey);
        using var actions=new Society.Actions(view.Grant.Terms.World,view.Grant.Terms.Person,order) { Survey=view };
        try { return (await actions.NextSmith(order,"gather")).Offer.Verb; }
        catch (InvalidDataException e) { return e.Message; }
    }
    static Task EndElsewhere() => Society.ResidentClock.Release();

    internal static async Task Run(Action<bool,string> check)
    {
        string order=Id();
        using var smith=await SpecialistTests.Hire("smith",order);
        var t=smith.Survey.Grant.Terms;
        string folder=Folder(t.World), pointer=Path.Combine(folder,"latest.json");
        await smith.Settle(await smith.NextSmith(order,"gather"),true,4);

        // Save the world here. The gathering that follows is not in that save.
        var before=Keep(t.World);
        var gather=await smith.NextSmith(order,"gather");
        check(await smith.Settle(gather,true,4)=="completed" && smith.ConfirmedEnergy==82,"job done after the save");
        var after=Keep(t.World);
        check(!before.AsSpan().SequenceEqual(after),"each save has its own record");

        // Reopen the earlier save while the engine still holds the later state.
        await Open(t.World,before,true);
        check(File.ReadAllBytes(pointer).AsSpan().SequenceEqual(before),"simulation back at the save");
        check(File.ReadAllBytes(Path.Combine(folder,"replaced.json")).AsSpan().SequenceEqual(after),"later record kept aside");
        using (var back=Again(smith))
        {
            var redo=await back.NextSmith(order,"gather");
            check(redo.Offer.Verb=="gather","job is undone again");
            check(await back.Settle(redo,true,4)=="completed" && back.ConfirmedEnergy==82,"job done once");
            check(await Refused(()=>Society.ResidentClock.Settle(t.World,t.Person,back.Assigned,redo,true,4,false))!=null,"no second result");
            await back.Settle(await back.NextSmith(order,"smelt"),true,4);
            var smelt=await back.NextSmith(order,"smelt");
            check(await back.Settle(smelt,true,4)=="completed" && back.ConfirmedEnergy==81,"the next one charged once");
            check(await Refused(()=>Society.ResidentClock.Settle(t.World,t.Person,back.Assigned,smelt,true,4,false))!=null,"no second charge");
        }

        // Go back once more, then forward to the newer save.
        await Society.ResidentClock.Release();
        await Open(t.World,before,true);
        await Open(t.World,after,true);
        using (var forward=Again(smith)) check(await Refused(()=>forward.NextSmith(order,"gather"))!=null,"newer save remembers the finished job");
        using (var next=Again(smith)) check((await next.NextSmith(order,"smelt")).Offer.Verb=="walk","newer save carries on");

        // Opening the save that is already current changes nothing.
        var current=Keep(t.World);
        var files=Files(folder);
        await Open(t.World,current,true);
        check(Same(files,Files(folder)),"current save untouched");

        // A save from before this feature has no record. It opens as it always did.
        await Open(t.World,null,true);
        check(Same(files,Files(folder)),"save without a record untouched");

        // Rebuilding the mod in an open world never rewinds it.
        await Open(t.World,before,false);
        check(Same(files,Files(folder)),"live rebuild keeps the present");

        // Missing and damaged checkpoints, a foreign record and unreadable data. Refuse and touch nothing.
        string generation=Path.Combine(folder,Digest(before)+".sim");
        var good=Unpacked(before);
        var bare=before.ToArray();
        await Society.ResidentClock.Release();
        async Task Broken(string name,byte[] mark,string says)
        {
            var held=Files(folder);
            string why=await Open(t.World,mark,true);
            check(why?.Contains(says)==true && Same(held,Files(folder)),name+" refused, files unchanged");
            using var blocked=Again(smith);
            check(await Refused(()=>blocked.NextSmith(order,"smelt"))==why && Society.ResidentClock.Engine==null,name+" stops decisions");
            check(Keep(t.World)==null,name+" keeps the save's own record");
        }
        File.Delete(generation);
        await Broken("missing checkpoint",bare,"missing");
        File.WriteAllBytes(generation,good[..^1]);
        await Broken("damaged checkpoint",bare,"damaged");
        File.WriteAllBytes(generation,good);
        using (var foreign=await SpecialistTests.Hire("cook",Id()))
        {
            var record=Keep(foreign.Survey.Grant.Terms.World);
            await Society.ResidentClock.Release();
            await Broken("another world's record",record,"another world");
        }
        await Broken("unreadable record",new byte[]{1,2,3},"could not be opened");
        await Broken("unsafe name",JsonSerializer.SerializeToUtf8Bytes(new { World=Name(t.World),Digest="../../x" }),"unreadable");

        // Putting the checkpoint back repairs the save.
        await Open(t.World,bare,true);
        using (var repaired=Again(smith)) check((await repaired.NextSmith(order,"gather")).Offer.Verb=="gather","restored checkpoint opens");

        // A world saved before anyone was hired opens with nobody in the simulation.
        string empty=Id(), emptyFolder=Folder(empty);
        var nobody=Keep(empty);
        await Open(empty,nobody,true);
        check(Digest(nobody)==null && !Directory.Exists(emptyFolder),"a world with no villagers creates no files");
        string first=Id();
        using var hired=await SpecialistTests.Hire("smith",first,90,empty);
        await hired.NextSmith(first,"gather");
        var full=Keep(empty);
        await Open(empty,nobody,true);
        using (var ghost=Again(hired)) check(await Refused(()=>ghost.NextSmith(first,"gather"))!=null,"nobody remembers a hire that never happened");
        using (var fresh=await SpecialistTests.Hire("cook",Id(),90,empty)) check(fresh!=null,"hiring works again");
        await Open(empty,full,true);
        check(Digest(Keep(empty))==Digest(full),"the newer save still opens");

        // The engine cannot start in the world saved before the hire. The newer save must survive that.
        string program=Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"),"engine","SocietySim.Cli.exe"), away=program+".away";
        await Open(empty,nobody,true);
        await Society.ResidentClock.Release();
        File.Move(program,away);
        File.WriteAllText(program,"not a program");
        bool failed=false;
        try { await SpecialistTests.Hire("cook",Id(),90,empty); }
        catch (Exception e) when (e is not InvalidDataException) { failed=true; }
        File.Delete(program);
        File.Move(away,program);
        check(failed && await Open(empty,full,true)==null,"newer save opens after a failed start");
        using (var kept=Again(hired)) check(await Refused(()=>kept.NextSmith(first,"smelt"))!=null,"newer save still knows its villager's job");
        File.Delete(Path.Combine(emptyFolder,"host.json"));
        await Society.ResidentClock.Release();
        using (var more=await SpecialistTests.Hire("cook",Id(),90,empty)) check(more!=null,"a lost settings file is written again");

        // The engine is missing when the world opens and comes back later. Nobody acts on the later state.
        await Open(t.World,after,true);
        await Society.ResidentClock.Release();
        File.Move(program,away);
        check((await Open(t.World,before,true))?.Contains("not installed")==true,"missing engine is reported");
        File.Move(away,program);
        check(Keep(t.World)==null,"missing engine keeps the save's own record");
        using (var late=Again(smith)) check((await late.NextSmith(order,"gather")).Offer.Verb=="gather","restored once the engine is back");
        check(Society.ResidentClock.Problem(t.World)==null,"problem cleared");

        // Another program holds the save folder for a moment. The next decision restores it.
        await Open(t.World,after,true);
        await Society.ResidentClock.Release();
        var untouched=Files(folder);
        using (new FileStream(Path.Combine(folder,"writer.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None))
            check(await Open(t.World,before,true)!=null && Same(untouched,Files(folder)),"busy folder waits, files unchanged");
        using (var soon=Again(smith)) check((await soon.NextSmith(order,"gather")).Offer.Verb=="gather","restored once the folder is free");

        // A result is still landing when another moment is opened. It must not overwrite that moment.
        await Open(t.World,before,true);
        using (var busy=Again(smith))
        {
            var step=await busy.NextSmith(order,"gather");
            var landing=busy.Settle(step,true,4);
            await Open(t.World,before,true);
            check(await Refused(()=>landing) is null or "That world was closed.","a late result is kept or refused, never lost silently");
            check(File.ReadAllBytes(pointer).AsSpan().SequenceEqual(before),"a late result cannot overwrite the opened save");
        }

        // Several calls are still queued when the world is opened again. None of them may act in it.
        using (var busy=Again(smith))
        {
            var step=await busy.NextSmith(order,"gather");
            var queued=Enumerable.Range(0,6).Select(_=>busy.Settle(step,true,4)).ToArray();
            string late=await Open(t.World,before,true);
            int refused=0;
            foreach (var call in queued)
                try { await call; }
                catch (InvalidDataException e) when (e.Message=="That world was closed.") { refused++; }
                catch (Exception e) when (e is InvalidDataException or OperationCanceledException) { }
            check(late==null && refused>0 && File.ReadAllBytes(pointer).AsSpan().SequenceEqual(before),"queued calls from the closed world are refused");
        }
        using (var fresh=Again(smith)) check((await fresh.NextSmith(order,"gather")).Offer.Verb=="gather","the reopened world carries on");
        await Open(t.World,before,true);

        // One save is still being put back when another save of the same world is opened. The second one wins,
        // whether the first restore still succeeds or fails.
        foreach (bool succeeds in new[] {true,false})
        {
            await Open(t.World,after,true);
            await Society.ResidentClock.Release();
            var used=new FileStream(pointer,FileMode.Open,FileAccess.Read,FileShare.Read);
            var one=Open(t.World,before,true);
            await Task.Delay(40);
            var two=Open(t.World,after,true);
            if (!succeeds) await Task.WhenAll(one,two);
            used.Dispose();
            await Task.WhenAll(one,two);
            await Open(t.World,null,false);
            check(Society.ResidentClock.Problem(t.World)==null && File.ReadAllBytes(pointer).AsSpan().SequenceEqual(after),
                "the save opened last wins, first restore "+(succeeds ? "late" : "failed"));
        }
        await Open(t.World,before,true);

        // Another copy of the mod changes the reason while this one is putting the save back.
        {
            await Open(t.World,after,true);
            await Society.ResidentClock.Release();
            var used=new FileStream(pointer,FileMode.Open,FileAccess.Read,FileShare.Read);
            var restoring=Open(t.World,before,true);
            await Task.Delay(60);
            var requests=(System.Collections.Concurrent.ConcurrentDictionary<string,(byte[] Mark,string Reason)>)
                AppDomain.CurrentDomain.GetData("villagersample:unrestored");
            requests[t.World]=(requests[t.World].Mark,"The other copy could not open it.");
            used.Dispose();
            check(await restoring==null,"a finished restore is not repeated because another copy failed");
        }

        // A call from before a rebuild is still running when the rebuilt mod opens the world again.
        {
            await Society.ResidentClock.Release();
            var copy=new System.Runtime.Loader.AssemblyLoadContext("older build").LoadFromAssemblyPath(typeof(PairingTests).Assembly.Location)
                .GetType(nameof(PairingTests));
            object Call(string name,params object[] with) => copy.GetMethod(name,System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Static).Invoke(null,with);
            string survey=JsonSerializer.Serialize(smith.Survey);
            check(await (Task<string>)Call(nameof(ActElsewhere),survey,order)=="gather","another copy of the mod can act");
            await (Task)Call(nameof(EndElsewhere));
            await Open(t.World,before,true);
            await Society.ResidentClock.Release();
            var old=(Task<string>)Call(nameof(ActElsewhere),survey,order);
            string claim=Path.Combine(folder,"writer.lock");
            for (bool held=false; !held;)
                try { using (new FileStream(claim,FileMode.Open,FileAccess.Write,FileShare.None)) { } await Task.Delay(1); }
                catch (IOException) { held=true; }
            await Open(t.World,before,true);
            check(await old=="That world was closed.","a call from an older build is refused");
            await Open(t.World,null,false);
            check(Society.ResidentClock.Problem(t.World)==null && File.ReadAllBytes(pointer).AsSpan().SequenceEqual(before),
                "an older build leaves the opened save alone");
            await (Task)Call(nameof(EndElsewhere));
        }

        // The current record is briefly in use, or gone. A good record is never replaced with an empty one.
        var hold=new FileStream(pointer,FileMode.Open,FileAccess.Read,FileShare.None);
        _=Task.Run(async () => { await Task.Delay(60); hold.Dispose(); });
        check(Keep(t.World).AsSpan().SequenceEqual(before),"record read once it is free");
        await Society.ResidentClock.Release();
        File.Move(pointer,pointer+".away");
        string lost=null;
        try { Keep(t.World); }
        catch (InvalidDataException e) { lost=e.Message; }
        check(lost!=null,"a lost record is not saved as an empty world");
        check(await Open(t.World,before,true)==null && File.ReadAllBytes(pointer).AsSpan().SequenceEqual(before),"the save's record repairs a lost one");
        await Society.ResidentClock.Release();
    }
}
