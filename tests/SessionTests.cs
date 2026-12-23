using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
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
        var back=await sim.NextSmith(order,"smelt");
        check(back.Offer.Verb=="walk","work continues after another's refusal");

        // Put an older generation back, as reopening an earlier save does.
        var older=File.ReadAllBytes(pointer);
        check(await sim.Settle(back,true,4)=="completed","arrival before restore");
        engine=Society.ResidentClock.Engine.Value;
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

        // Two saves share nothing.
        check(terms.World!=world2 && !File.ReadAllBytes(Path.Combine(folder,"latest.json")).AsSpan()
            .SequenceEqual(File.ReadAllBytes(pointer)),"separate saves");
        engine=Society.ResidentClock.Engine.Value;
        using (var third=await SpecialistTests.Hire("cook",Id()))
            check(Society.ResidentClock.Engine!=engine && !Alive(engine),"another save gets its own engine");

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
        check(await other.Settle(trip2,true,4)=="completed","reopens after closing");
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
