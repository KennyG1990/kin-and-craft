using System.Text.Json.Nodes;
using VillageSample;
using static PairingTests;

// #141. A world save carries its own checkpoint, so files that a newer one replaced can go.
static class CheckpointTests
{
    static string[] Kept(string folder) => Directory.GetFiles(folder,"*.sim").Select(Path.GetFileNameWithoutExtension).Order().ToArray();
    static bool Only(string folder,params string[] digests) => Kept(folder).SequenceEqual(digests.Distinct().Order());

    // One more finished step of the smith's order.
    static async Task Work(Society.Actions smith,string order)
    {
        using var hand=Again(smith);
        var step=await hand.NextSmith(order,"gather");
        if (await hand.Settle(step,true,4)!="completed") throw new Exception("Not completed");
    }

    internal static async Task Run(Action<bool,string> check)
    {
        string order=Id();
        using var smith=await SpecialistTests.Hire("smith",order);
        string world=smith.Survey.Grant.Terms.World, folder=Folder(world), pointer=Path.Combine(folder,"latest.json");
        string At(string digest) => Path.Combine(folder,digest+".sim");
        var walk=await smith.NextSmith(order,"gather");
        var early=Keep(world);
        await smith.Settle(walk,true,4);
        var before=Keep(world);
        check(Only(folder,Digest(before)),"only the current checkpoint stays");
        await Work(smith,order);
        var after=Keep(world);
        check(Only(folder,Digest(after)) && Content(after).Length<new FileInfo(At(Digest(after))).Length+256 && Content(after).Length<8192,
            $"still one, and the save's copy is small: {Content(after).Length} bytes for a file of {new FileInfo(At(Digest(after))).Length}");

        // The earlier save brings its own. The later moment is kept aside, whatever happens next.
        check(await Open(world,before,true)==null && File.ReadAllBytes(pointer).AsSpan().SequenceEqual(before),"earlier save opens without its file");
        check(Only(folder,Digest(before),Digest(after)),"later moment kept aside");
        await Work(smith,order);
        check(Digest(Keep(world))==Digest(after),"the same work gives the same checkpoint");
        using (var next=Again(smith)) await next.NextSmith(order,"smelt");
        var redo=Keep(world);
        check(Only(folder,Digest(redo),Digest(after)),"still aside after new work");
        check(await Open(world,early,true)==null && Only(folder,Digest(early),Digest(redo)),"the next one takes its place");
        // Opening the moment that was set aside keeps what it needs.
        check(await Open(world,redo.ToArray(),true)==null && Only(folder,Digest(early),Digest(redo)),"the moment set aside can be opened again");
        await Society.ResidentClock.Release();

        // Another computer, or a cleared folder.
        Directory.Delete(folder,true);
        check(await Open(world,before.ToArray(),true) is {} gone && gone.Contains("missing") && !Directory.Exists(folder),"a record alone creates nothing");
        check(await Open(world,before,true)==null && Only(folder,Digest(before)),"a save opens where it was never played");
        await Work(smith,order);
        check(Only(folder,Digest(Keep(world))),"and carries on");
        await Society.ResidentClock.Release();

        // A copy that does not fit its record is never used.
        async Task Wrong(string name,byte[] content)
        {
            var held=Files(folder);
            string why=await Society.ResidentClock.Pair(world,early.ToArray(),content,true);
            check(why?.Contains("missing")==true && Same(held,Files(folder)),name+" is refused, files unchanged");
        }
        await Wrong("another moment's checkpoint",Content(after));
        await Wrong("a cut checkpoint",Content(early)[..^20]);
        await Wrong("an unreadable checkpoint",new byte[]{1,2,3});
        await Wrong("an empty checkpoint",Array.Empty<byte>());

        // The save's copy repairs a damaged file.
        await Open(world,before,true);
        await Society.ResidentClock.Release();
        File.WriteAllText(At(Digest(before)),"damaged");
        var hurt=Keep(world);
        check(Digest(hurt)==Digest(before) && Content(hurt).Length==0,"a damaged checkpoint is not saved as a good one");
        check(await Open(world,before,true)==null && File.ReadAllBytes(At(Digest(before))).AsSpan().SequenceEqual(Unpacked(before)),"damaged file repaired");

        // Written by an earlier version of the mod. A save may know it only by name.
        await Society.ResidentClock.Release();
        var plain=JsonNode.Parse(File.ReadAllBytes(pointer)).AsObject();
        plain.Remove("Carried");
        File.WriteAllText(pointer,plain.ToJsonString());
        File.Delete(Path.Combine(folder,"replaced.json"));
        await Work(smith,order);
        // The same work gives the same checkpoint. Its name was already in use, so that one stays as well.
        var again=Keep(world);
        using (var next=Again(smith))
        {
            var step=await next.NextSmith(order,"smelt");
            var newer=Keep(world);
            await next.Settle(step,true,4);
            check(Only(folder,Digest(before),Digest(again),Digest(Keep(world))) && Digest(newer)!=Digest(again),"only this version's own files go");
        }

        // The same work after opening an earlier save. The moment set aside is now the current one as well.
        {
            string o=Id();
            using var s=await SpecialistTests.Hire("smith",o);
            string w=s.Survey.Grant.Terms.World, f=Folder(w);
            await s.Settle(await s.NextSmith(o,"gather"),true,4);
            var s0=Keep(w);
            await Work(s,o);
            var s1=Keep(w);
            await Open(w,s0,true);
            await Work(s,o);
            check(Digest(Keep(w))==Digest(s1),"the same moment again");
            await Open(w,s1,true);
            using (var next=Again(s)) await next.NextSmith(o,"smelt");
            check(File.Exists(Path.Combine(f,Digest(s1)+".sim")),"the moment set aside outlives one more step");
            await Society.ResidentClock.Release();
        }

        // An older version of the mod was here in between. It saves a checkpoint by name only and forgets the mark.
        {
            string o=Id();
            using var s=await SpecialistTests.Hire("smith",o);
            string w=s.Survey.Grant.Terms.World, f=Folder(w), p=Path.Combine(f,"latest.json");
            await s.Settle(await s.NextSmith(o,"gather"),true,4);
            byte[] Older(byte[] mark)
            {
                var map=JsonNode.Parse(mark).AsObject();
                map.Remove("Carried");
                return System.Text.Encoding.UTF8.GetBytes(map.ToJsonString());
            }
            var s0=Keep(w);
            await Work(s,o);
            var k=Older(Keep(w));
            await Society.ResidentClock.Release();
            File.WriteAllBytes(p,k);
            await Open(w,k,true);
            using (var next=Again(s)) await next.NextSmith(o,"smelt");
            await Open(w,s0,true);
            await Work(s,o);
            using (var next=Again(s)) await next.NextSmith(o,"smelt");
            check(await Open(w,k,true)==null,"an older version's save still opens after many steps");
            await Society.ResidentClock.Release();
        }

        // The same, but an earlier save is opened next, so nobody ever plays on from the older version's moment.
        {
            string o=Id();
            using var s=await SpecialistTests.Hire("smith",o);
            string w=s.Survey.Grant.Terms.World, f=Folder(w), p=Path.Combine(f,"latest.json");
            await s.Settle(await s.NextSmith(o,"gather"),true,4);
            var s0=Keep(w);
            await Work(s,o);
            var older=JsonNode.Parse(Keep(w)).AsObject();
            older.Remove("Carried");
            var k=System.Text.Encoding.UTF8.GetBytes(older.ToJsonString());
            await Society.ResidentClock.Release();
            File.WriteAllBytes(p,k);
            for (int opened=0; opened<2; opened++)
            {
                await Open(w,s0,true);
                using var next=Again(s);
                await next.NextSmith(o,"gather");
            }
            check(File.Exists(Path.Combine(f,Digest(k)+".sim")) && await Open(w,k,true)==null,"an older version's save opens after two earlier ones");
            await Society.ResidentClock.Release();
        }

        // A live rebuild to older code saves the current name beside an earlier checkpoint.
        {
            string o=Id();
            using var s=await SpecialistTests.Hire("smith",o);
            string w=s.Survey.Grant.Terms.World, f=Folder(w);
            await s.Settle(await s.NextSmith(o,"gather"),true,4);
            var s0=Keep(w);
            await Work(s,o);
            byte[] mixed;
            using (var next=Again(s))
            {
                var step=await next.NextSmith(o,"smelt");
                mixed=Keep(w).ToArray();
                await Society.ResidentClock.Pair(w,mixed,Content(s0),false);
                await next.Settle(step,true,4);
            }
            check(File.Exists(Path.Combine(f,Digest(mixed)+".sim")) && await Society.ResidentClock.Pair(w,mixed,Content(s0),true)==null,"a mixed save still opens");
            await Society.ResidentClock.Release();
        }

        // Left over from a crash, or in use when it should have gone.
        {
            string o=Id();
            using var s=await SpecialistTests.Hire("smith",o);
            string w=s.Survey.Grant.Terms.World, f=Folder(w);
            await s.Settle(await s.NextSmith(o,"gather"),true,4);
            await Work(s,o);
            string stuck=Path.Combine(f,Digest(Keep(w))+".sim");
            bool stayed;
            using (var next=Again(s))
            {
                Step step;
                using (new FileStream(stuck,FileMode.Open,FileAccess.Read,FileShare.Read)) step=await next.NextSmith(o,"smelt");
                stayed=File.Exists(stuck);
                await next.Settle(step,true,4);
            }
            check(stayed && !File.Exists(stuck),"a file in use goes later");
        }

        // A live update brings the checkpoint for a world that is still refused.
        {
            string o=Id();
            using var s=await SpecialistTests.Hire("smith",o);
            string w=s.Survey.Grant.Terms.World;
            await s.Settle(await s.NextSmith(o,"gather"),true,4);
            var s0=Keep(w);
            await Work(s,o);
            var refused=await Open(w,s0.ToArray(),true);
            check(refused?.Contains("missing")==true && await Society.ResidentClock.Pair(w,s0.ToArray(),Content(s0),false)==null,"a live update finishes a refused world");
            using (var next=Again(s)) check((await next.NextSmith(o,"gather")).Offer.Verb=="gather","at the moment of that save");
            await Society.ResidentClock.Release();
            var bad=JsonNode.Parse(File.ReadAllBytes(Path.Combine(Folder(w),"latest.json"))).AsObject();
            bad["Digest"]="a\0b";
            File.WriteAllText(Path.Combine(Folder(w),"latest.json"),bad.ToJsonString());
            check(await Refused(()=>{ Keep(w); return Task.CompletedTask; })=="The villagers' current record is unreadable.","an unreadable name is reported");
        }

        // Lost with one file left. That is not an unfinished first call.
        await Society.ResidentClock.Release();
        string single=Id(), alone=Folder(single);
        using (var cook=await SpecialistTests.Hire("cook",Id(),90,single)) { }
        await Society.ResidentClock.Release();
        File.Delete(Path.Combine(alone,"latest.json"));
        var left=Files(alone);
        check(Kept(alone).Length==1 && await Refused(async()=>{ using var _=await SpecialistTests.Hire("cook",Id(),90,single); })=="Missing paired checkpoint." &&
            Same(left,Files(alone)),"a lost record is refused with one checkpoint left");
        check(await Refused(()=>{ Keep(single); return Task.CompletedTask; })!=null,"and is not saved as an empty world");

        // The game reads the record, and the next one is published before it reads the checkpoint.
        await Open(world,before,true);
        await Society.ResidentClock.Release();
        File.Delete(At(Digest(before)));
        var publishing=Task.Run(async () =>
        {
            await Task.Delay(60);
            File.WriteAllBytes(At(Digest(after)),Unpacked(after));
            // Swapped in like the real one, which waits for a reader.
            File.WriteAllBytes(pointer+".next",after);
            for (;;)
                try { File.Move(pointer+".next",pointer,true); break; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(5); }
        });
        var caught=Keep(world);
        await publishing;
        check(Digest(caught)==Digest(after) && Unpacked(caught).AsSpan().SequenceEqual(Unpacked(after)),"a save between two moments takes the newer one whole");

        // The game saves while villagers keep working. Every save must be complete.
        string busyOrder=Id();
        using var busy=await SpecialistTests.Hire("smith",busyOrder);
        string busyWorld=busy.Survey.Grant.Terms.World;
        using var stop=new CancellationTokenSource();
        var saves=new List<byte[]>();
        var saving=Task.Run(()=>{ while (!stop.IsCancellationRequested) saves.Add(Keep(busyWorld)); });
        await busy.Settle(await busy.NextSmith(busyOrder,"gather"),true,4);
        for (int i=0;i<16;i++) using (await SpecialistTests.Hire(i%2==0 ? "cook" : "smith",Id(),90,busyWorld)) { }
        stop.Cancel();
        await saving;
        var moments=saves.DistinctBy(Digest).ToArray();
        check(moments.Length>2 && saves.All(m=>Content(m).Length>0),$"{saves.Count} saves of {moments.Length} moments during work are complete");
        check(moments.All(m=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Unpacked(m)))==Digest(m)),"each holds the moment it names");
        check(Kept(Folder(busyWorld)).Length==1,"no files left behind by saving");
        foreach (var m in new[]{moments[0],moments[^1]})
            check(await Open(busyWorld,m,true)==null,"a save made during work opens");
        await Society.ResidentClock.Release();
    }
}
