using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VillageSample;

// The open session may never change an outcome. Each case ends it at an awkward moment and
// checks the villager's record against the same steps taken without the interruption.
static class SessionTests
{
    static string Id()=>Guid.NewGuid().ToString("N");
    static string Folder(string world)=>Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"),"residents",
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(world)))[..24]);
    static bool Alive(int id)
    {
        try { using var p=Process.GetProcessById(id); return !p.HasExited; }
        catch (ArgumentException) { return false; }
    }
    static void Kill()
    {
        using var p=Process.GetProcessById(Society.ResidentClock.Engine.Value);
        p.Kill();
        p.WaitForExit();
    }

    // Swap the engine under a villager who is halfway through a job, as an update or a rollback does.
    internal static async Task Upgrade(Action<bool,string> check,string replacement)
    {
        string home=Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"), order=Id();
        using var sim=await SpecialistTests.Hire("smith",order);
        await sim.Settle(await sim.NextSmith(order,"gather"),true,4);
        var gather=await sim.NextSmith(order,"gather");
        int engine=Society.ResidentClock.Engine.Value;
        await Society.ResidentClock.Release();
        check(!Alive(engine),"engine stopped before the swap");
        // Windows can hold a program file for a moment after it exits.
        for (int i=0;;i++)
            try { Directory.Move(Path.Combine(home,"engine"),Path.Combine(home,"engine-before")); break; }
            catch (IOException) when (i<50) { await Task.Delay(100); }
        Directory.CreateDirectory(Path.Combine(home,"engine"));
        foreach (var file in Directory.EnumerateFiles(replacement,"*",SearchOption.AllDirectories))
        {
            var to=Path.Combine(home,"engine",Path.GetRelativePath(replacement,file));
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(file,to);
        }
        check(await sim.Settle(gather,true,4)=="completed" && sim.ConfirmedEnergy==80,"job in progress continues on the other engine");
        var walk=await sim.NextSmith(order,"smelt");
        check(walk.Offer.Verb=="walk" && await sim.Settle(walk,true,4)=="completed","next journey");
        var smelt=await sim.NextSmith(order,"smelt");
        check(smelt.Offer.Verb=="smelt" && await sim.Settle(smelt,true,4)=="completed" && sim.ConfirmedEnergy==78,"next step of the same job");
        await Society.ResidentClock.Release();
    }

    internal static async Task Run(Action<bool,string> check)
    {
        string order=Id();
        using var sim=await SpecialistTests.Hire("smith",order);
        var terms=sim.Survey.Grant.Terms;
        string pointer=Path.Combine(Folder(terms.World),"latest.json");
        int launches=Society.ResidentClock.Launches, engine=Society.ResidentClock.Engine.Value;
        var walk=await sim.NextSmith(order,"gather");
        check(walk.Offer.Verb=="walk" && await sim.Settle(walk,true,4)=="completed","ordinary journey");
        check(Society.ResidentClock.Launches==launches && Society.ResidentClock.Engine==engine,"one engine across calls");

        // Engine lost after the decision, before its result.
        var gather=await sim.NextSmith(order,"gather");
        Kill();
        check(await sim.Settle(gather,true,4)=="completed" && sim.ConfirmedEnergy==80,"result survives a lost engine, charged once");
        check(Society.ResidentClock.Launches==launches+1 && Society.ResidentClock.Engine!=engine,"one replacement engine");
        try { await sim.Settle(gather,true,4); throw new Exception("Doubled result"); }
        catch (InvalidOperationException) { check(true,"repeat result refused"); }

        // A refused request must leave nothing behind for the next caller.
        var before=File.ReadAllBytes(pointer);
        using (var stranger=new Society.Actions(terms.World,terms.Person,order)
            { Survey=sim.Survey with { Grant=sim.Survey.Grant with { Released=true } } })
        {
            try { await stranger.NextSmith(order,"smelt"); throw new Exception("Withdrawn agreement accepted"); }
            catch (InvalidDataException) { check(File.ReadAllBytes(pointer).AsSpan().SequenceEqual(before),"refusal changes nothing"); }
        }
        // The same, once the engine and map have already changed. Nothing here may reach the next order.
        string blocked=Id(), clear=Id();
        using (var two=await SpecialistTests.Hire("smith",Id()))
        {
            var g=two.Survey.Grant.Terms;
            var ahead=two.Survey;
            using (var shut=new Society.Actions(g.World,g.Person,blocked)
                { Survey=ahead with { Sites=ahead.Sites.Select(s=>s with { Steps=-1 }).ToArray() } })
                try { await shut.NextSmith(blocked,"gather"); throw new Exception("Blocked village accepted"); }
                catch (InvalidDataException) { check(true,"no route refused"); }
            using var free=new Society.Actions(g.World,g.Person,clear) { Survey=ahead };
            check((await free.NextSmith(clear,"gather")).Offer.Verb=="walk","refused order leaves no trace for the next one");
        }
        var back=await sim.NextSmith(order,"smelt");
        check(back.Offer.Verb=="walk","work continues after another's refusal");

        // Put an older generation back, as reopening an earlier save does.
        var older=File.ReadAllBytes(pointer);
        string olderFile=Path.Combine(Folder(terms.World),JsonDocument.Parse(older).RootElement.GetProperty("Digest").GetString()+".sim");
        var olderState=File.ReadAllBytes(olderFile);
        check(await sim.Settle(back,true,4)=="completed","arrival before restore");
        engine=Society.ResidentClock.Engine.Value;
        File.WriteAllBytes(olderFile,olderState);
        File.WriteAllBytes(pointer,older);
        using (var stale=new Society.Actions(terms.World,terms.Person,order) { Survey=sim.Survey })
            try { await stale.NextSmith(order,"smelt"); throw new Exception("Restored save ignored"); }
            catch (InvalidDataException) { check(true,"restored save still waits for its journey"); }
        check(!Alive(engine),"replaced session ended");

        // Damage to the current generation is reported, never papered over by the open session.
        string order2=Id();
        using var other=await SpecialistTests.Hire("smith",order2);
        string world2=other.Survey.Grant.Terms.World, folder=Folder(world2);
        var saved=Directory.EnumerateFiles(folder,"*.sim").ToDictionary(f=>f,File.ReadAllBytes);
        foreach (var file in saved.Keys) File.AppendAllText(file,"x");
        using (var probe=new Society.Actions(world2,other.Survey.Grant.Terms.Person,order2) { Survey=other.Survey })
            try { await probe.NextSmith(order2,"gather"); throw new Exception("Damage ignored"); }
            catch (InvalidDataException) { check(true,"damaged checkpoint refused"); }
        foreach (var (file,data) in saved) File.WriteAllBytes(file,data);
        var trip2=await other.NextSmith(order2,"gather");
        check(trip2.Offer.Verb=="walk","repaired checkpoint continues");

        // The save folder is free between calls, so it can be replaced whole while the engine is open.
        string kept=folder+"-kept";
        check(Society.ResidentClock.Engine!=null,"engine open during the folder swap");
        Directory.CreateDirectory(kept);
        foreach (var file in Directory.EnumerateFiles(folder)) File.Copy(file,Path.Combine(kept,Path.GetFileName(file)));
        Directory.Delete(folder,true);
        Directory.Move(kept,folder);
        check(await other.Settle(trip2,true,4)=="completed","restored folder continues");

        // The very first publish fails. The save must stay usable.
        string newWorld=Id(), newFolder=Folder(newWorld), wall=Path.Combine(newFolder,"latest.json");
        Directory.CreateDirectory(wall);
        try { await SpecialistTests.Hire("cook",Id(),90,newWorld); throw new Exception("Blocked first publish accepted"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Directory.Delete(wall);
        check(Directory.EnumerateFiles(newFolder).All(f=>Path.GetFileName(f)=="writer.lock"),"failed first publish leaves the save untouched");
        using (var retry=await SpecialistTests.Hire("cook",Id(),90,newWorld)) check(retry!=null,"first call works afterwards");

        // The game died during the very first call. The next one starts clean and keeps what was left.
        string diedWorld=Id(), diedFolder=Folder(diedWorld), part=Path.Combine(diedFolder,new string('a',64)+".sim");
        Directory.CreateDirectory(diedFolder);
        File.WriteAllText(Path.Combine(diedFolder,"host.json"),"{\"vers");
        File.WriteAllText(part,"part");
        using (var again=await SpecialistTests.Hire("cook",Id(),90,diedWorld)) check(again!=null,"works after dying in the first call");
        check(!File.Exists(part) && File.ReadAllText(part+".unconfirmed")=="part","unconfirmed work set aside");

        // Several generations and no pointer means the pointer was lost. Refuse, and touch nothing.
        string lostWorld=Id(), lostFolder=Folder(lostWorld);
        Directory.CreateDirectory(lostFolder);
        foreach (char c in "ab") File.WriteAllText(Path.Combine(lostFolder,new string(c,64)+".sim"),"kept");
        try { await SpecialistTests.Hire("cook",Id(),90,lostWorld); throw new Exception("Lost pointer accepted"); }
        catch (InvalidDataException) { }
        check(Directory.GetFiles(lostFolder,"*.sim").Length==2 && !File.Exists(Path.Combine(lostFolder,"host.json")),"lost pointer refused, files kept");

        // A checkpoint cut short under its final name is replaced when the same result is confirmed again.
        string cutOrder=Id();
        using (var cutter=await SpecialistTests.Hire("smith",cutOrder))
        {
            var t=cutter.Survey.Grant.Terms;
            string at=Path.Combine(Folder(t.World),"latest.json");
            string Digest() => JsonDocument.Parse(File.ReadAllBytes(at)).RootElement.GetProperty("Digest").GetString();
            var step=await cutter.NextSmith(cutOrder,"gather");
            await Society.ResidentClock.Release();
            var asked=File.ReadAllBytes(at);
            string earlier=Path.Combine(Folder(t.World),Digest()+".sim");
            var askedState=File.ReadAllBytes(earlier);
            check(await cutter.Settle(step,true,4)=="completed","result before the cut");
            await Society.ResidentClock.Release();
            string result=Digest(), half=Path.Combine(Folder(t.World),result+".sim");
            long whole=new FileInfo(half).Length;
            File.WriteAllBytes(at,asked);
            File.WriteAllBytes(earlier,askedState);
            using (var f=new FileStream(half,FileMode.Open)) f.SetLength(whole/2);
            check((await Society.ResidentClock.Settle(t.World,t.Person,cutter.Assigned,step,true,4,false)).State=="completed" &&
                Digest()==result && new FileInfo(half).Length==whole,"cut checkpoint repaired");
        }

        // Two saves share nothing.
        check(terms.World!=world2 && !File.ReadAllBytes(Path.Combine(folder,"latest.json")).AsSpan()
            .SequenceEqual(File.ReadAllBytes(pointer)),"separate saves");
        engine=Society.ResidentClock.Engine.Value;
        using (var third=await SpecialistTests.Hire("cook",Id()))
            check(Society.ResidentClock.Engine!=engine && !Alive(engine),"another save gets its own engine");

        // #160. The engine can end while it writes.
        foreach (string line in new[] {null,"","{\"id\":1,\"ok\":tr","{\"id\":1,\"result\":{\"act"})
            try { Society.Answer(line,"stopped"); throw new Exception("Half an answer was accepted"); }
            catch (InvalidDataException e) { check(e.Message=="stopped","half an answer is no answer"); }
        check(Society.Answer("{\"id\":1}","stopped").GetProperty("id").GetInt32()==1,"a whole answer is read");

        // Lose the engine during a call, at different moments. The result lands exactly once.
        for (int delay=0;delay<60;delay+=12)
        {
            string job=Id();
            using var hand=await SpecialistTests.Hire("smith",job);
            var trip=await hand.NextSmith(job,"gather");
            await hand.Settle(trip,true,4);
            var work=await hand.NextSmith(job,"gather");
            var t=hand.Survey.Grant.Terms;
            var doing=hand.Settle(work,true,4);
            await Task.Delay(delay);
            bool landed=true;
            if (Society.ResidentClock.Engine is int id)
                try { using var p=Process.GetProcessById(id); p.Kill(); }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            try { await doing; }
            catch (Exception e) when (e is InvalidDataException or IOException) { landed=false; }
            var plan=hand.Assigned;
            if (landed)
            {
                check(hand.ConfirmedEnergy==80,$"lost engine at {delay} ms, result already kept");
                try { await Society.ResidentClock.Settle(t.World,t.Person,plan,work,true,4,false); throw new Exception("Doubled result"); }
                catch (Exception e) when (e is InvalidDataException or KeyNotFoundException) { check(true,"no second charge"); }
            }
            else
            {
                var again=await Society.ResidentClock.Settle(t.World,t.Person,plan,work,true,4,false);
                check(again.State=="completed" && again.Energy==80,$"lost engine at {delay} ms, result kept on retry");
            }
        }

        using var last=await SpecialistTests.Hire("cook",Id());
        engine=Society.ResidentClock.Engine.Value;
        await Society.ResidentClock.Release();
        check(!Alive(engine) && Society.ResidentClock.Engine==null,"no engine after the world closes");
        check(!Directory.EnumerateFiles(Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"),"residents"),
            "*.sim.json",SearchOption.AllDirectories).Any(),"no half-published files");
        var cut=await other.NextSmith(order2,"gather");
        check(cut.Offer.Verb=="gather","reopens after closing");

        // Working files from a crash are cleared by the next session. Another running game's files stay.
        await Society.ResidentClock.Release();
        var sessions=Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"),"sessions");
        string crashed=Path.Combine(sessions,"crashed.sim"), running=Path.Combine(sessions,"running.sim"), starting=Path.Combine(sessions,"starting.sim");
        foreach (var file in new[]{crashed,crashed+".lock",running,running+".lock",starting}) File.WriteAllText(file,"");
        foreach (var file in Directory.EnumerateFiles(sessions).ToArray())
            if (file!=starting) File.SetCreationTimeUtc(file,DateTime.UtcNow.AddHours(-1));
        using (new FileStream(running+".lock",FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        {
            check(await other.Settle(cut,true,4)=="completed","opens beside a crashed session's files");
            var mine=Society.ResidentClock.Working;
            check(Directory.EnumerateFiles(sessions).Where(f=>!f.StartsWith(mine,StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileName)
                .Order().SequenceEqual(new[]{"running.sim","running.sim.lock","starting.sim"}),"clears only abandoned working files");
        }
        foreach (var file in new[]{running,running+".lock",starting}) File.Delete(file);

        // An engine nobody uses closes by itself.
        engine=Society.ResidentClock.Engine.Value;
        Society.ResidentClock.CloseAfter(TimeSpan.FromMilliseconds(200));
        for (int i=0;i<100 && Alive(engine);i++) await Task.Delay(100);
        check(!Alive(engine) && Society.ResidentClock.Engine==null,"idle engine closed");
        // The engine ends just before its files are removed.
        for (int i=0;i<20 && Directory.EnumerateFiles(sessions).Any();i++) await Task.Delay(100);
        check(!Directory.EnumerateFiles(sessions).Any(),"no working files left");
    }
}

namespace VillageSample
{
    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            internal Job Assigned => specialist;
        }
    }
}
