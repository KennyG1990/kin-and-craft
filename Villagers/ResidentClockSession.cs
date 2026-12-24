using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed partial class Society
    {
        internal sealed partial class ResidentClock
        {
            // Guarded by Gate. The game runs one save at a time, so one session is enough.
            static Session open;
            static TimeSpan idle=TimeSpan.FromMinutes(1);
            static readonly Timer Sweep=new(_=>CloseIdle(),null,idle,idle);
            // Diagnostics for the offline checks.
            internal static int Launches { get; private set; }
            internal static int? Engine => open?.Engine.child.Id;
            internal static string Working => open?.Slot;
            internal static void CloseAfter(TimeSpan quiet) { idle=quiet; Sweep.Change(quiet,quiet); }

            sealed class Session
            {
                internal Society Engine { get; private init; }
                internal Map Map { get; private init; }
                // The exact pointer bytes this session last wrote or opened. Null before the first publish.
                internal byte[] Published { get; private set; }
                internal DateTime Used { get; private set; }=DateTime.UtcNow;
                string root, slot, settings, first, aside;
                internal string Slot => slot;
                string Manifest => Path.Combine(root,"host.json");
                string Pointer => Path.Combine(root,"latest.json");

                // A computer that goes off in the middle leaves the old file or the new one, never half of one.
                static void Replace(string path,string text)
                {
                    File.WriteAllText(path+".new",text);
                    File.Move(path+".new",path,true);
                }
                static bool Whole(string path)
                {
                    try { using var _=JsonDocument.Parse(File.ReadAllBytes(path)); return true; }
                    catch (Exception e) when (e is JsonException or FileNotFoundException) { return false; }
                }

                internal static async Task<Session> Start(string world,string root,CancellationToken cancel)
                {
                    string manifest=Path.Combine(root,"host.json"), pointer=Path.Combine(root,"latest.json");
                    string[] provides={"actorIds","opportunities","actionOutcomes","witnesses"}, enable={"identity","behavior","memory"};
                    // #273. The simulation takes 65536 changes of its map and 4096 orders, and keeps each of them for good
                    // unless it may fold what is long over. So a village would come to an end after some weeks.
                    var settings=JsonSerializer.Serialize(new { version=1,world,provides,enable,checkpointEncoding="br2",
                        compaction=new {retainObservations=64,retainTransfers=64,retainUses=64,retainHabitatChanges=64,retainSettledOrders=64} });
                    // The engine locks its working file for as long as it is open. Keep that out of the save
                    // folder, which a player or tool may copy, move or replace between calls.
                    var working=Path.Combine(Home,"sessions");
                    Directory.CreateDirectory(working);
                    Tidy(working);
                    string slot=Path.Combine(working,Guid.NewGuid().ToString("N")+".sim");
                    var seen=File.Exists(pointer) ? File.ReadAllBytes(pointer) : null;
                    var map=seen==null ? new Map {World=world} : JsonSerializer.Deserialize<Map>(seen);
                    // A pointer without a generation is a world saved before anyone was hired. Other
                    // generations beside it belong to newer saves of the same world.
                    bool fresh=seen==null || map is {Digest:null};
                    if (seen==null)
                    {
                        // The game can die during a save's first call. Without a pointer that call never
                        // counted, so set its one generation aside. Otherwise the pointer was lost.
                        var left=Directory.GetFiles(root,"*.sim");
                        Require(left.Length<2 && !File.Exists(Path.Combine(root,Confirmed)),"Missing paired checkpoint.");
                        foreach (var path in left) File.Move(path,path+".unconfirmed",true);
                    }
                    if (map?.Carried!=true) File.Delete(Path.Combine(root,Own));
                    // Its content follows from the world's name, so a lost one can be written again.
                    if (fresh || !Whole(manifest)) Replace(manifest,settings);
                    // From before #273. An older version of the mod cannot read what is written from now on, so keep the last
                    // record that it could. Only the first one: whoever put it back can still have a newer save of the world.
                    else if (map?.Digest is { } last && Name(last) && File.Exists(Path.Combine(root,last+".sim")) &&
                        File.ReadAllText(manifest)==JsonSerializer.Serialize(new { version=1,world,provides,enable }))
                    {
                        var before=Path.Combine(root,"before-folding");
                        Directory.CreateDirectory(before);
                        if (!File.Exists(Path.Combine(before,"latest.json")))
                            foreach (var file in new[] {last+".sim","host.json","latest.json"}) File.Copy(Path.Combine(root,file),Path.Combine(before,file),true);
                        Replace(manifest,settings);
                    }
                    Society engine=null;
                    try
                    {
                        Require(map!=null && map.World==world && File.ReadAllText(manifest)==settings,"Wrong simulation owner.");
                        if (!fresh)
                        {
                            Require(Name(map.Digest),"Invalid generation.");
                            File.Copy(Path.Combine(root,map.Digest+".sim"),slot);
                            Require(HashFile(slot)==map.Digest,"Corrupt simulation generation.");
                        }
                        engine=new Society(manifest,slot,false,cancel);
                        Launches++;
                        // It ends without a word when it cannot read a record. A newer version of it can write what an older one cannot read.
                        var hello=await (fresh ? engine.Read() : engine.Read("The record of this village does not open. Perhaps a newer version of the mod wrote it. It stays as it is")).ConfigureAwait(false);
                        Require(hello.GetProperty("ready").GetBoolean() && hello.GetProperty("world").GetString()==world &&
                            hello.GetProperty("version").GetInt32()==1,"Wrong engine world.");
                        Trouble=null;
                        return new Session { Engine=engine,Map=map,Published=fresh ? null : seen,root=root,slot=slot,settings=settings,
                            aside=Named(Path.Combine(root,Aside))?.Digest };
                    }
                    catch
                    {
                        if (engine!=null) await engine.Retire(true).ConfigureAwait(false);
                        Discard(slot);
                        if (seen==null) Remove(manifest);
                        throw;
                    }
                }

                // The files are the authority. A restored, replaced or damaged generation ends this session.
                internal bool Current(string wanted)
                {
                    try
                    {
                        return root==wanted && Published!=null && !Engine.child.HasExited &&
                            File.ReadAllBytes(Pointer).AsSpan().SequenceEqual(Published) &&
                            File.ReadAllText(Manifest)==settings &&
                            HashFile(Path.Combine(root,Map.Digest+".sim"))==Map.Digest;
                    }
                    catch (IOException) { return false; }
                }

                internal async Task Publish(CancellationToken cancel)
                {
                    await Engine.Call("save",new {}).ConfigureAwait(false);
                    // The engine closes each finished save. Taking the file leaves its next save a clean slot.
                    Map.Digest=HashFile(slot);
                    var final=Path.Combine(root,Map.Digest+".sim");
                    Map.Carried=true;
                    // A file that is already here may belong to an older save. Otherwise it is ours to remove later.
                    var ours=OwnFiles(root);
                    if (!File.Exists(final)) Claim(root,ours,Map.Digest);
                    // The name is the content's hash. A file that does not match it was cut short, so replace it.
                    if (!File.Exists(final) || HashFile(final)!=Map.Digest)
                    {
                        if (Published==null) first=final;
                        File.Move(slot,final,true);
                    }
                    var next=JsonSerializer.SerializeToUtf8Bytes(Map);
                    var temp=Path.Combine(root,Path.GetFileName(slot)+".json");
                    try
                    {
                        File.WriteAllBytes(temp,next);
                        await ResidentClock.Publish(temp,Pointer,cancel).ConfigureAwait(false);
                    }
                    finally { Remove(temp); }
                    Published=next;
                    Used=DateTime.UtcNow;
                    Confirm(root);
                    ClearOwn(root,ours,Map.Digest,aside);
                }

                internal async Task Close(bool failed)
                {
                    try { await Engine.Retire(failed).ConfigureAwait(false); }
                    finally
                    {
                        Discard(slot);
                        // A save that never published should look untouched.
                        if (Published==null && !File.Exists(Pointer))
                        {
                            if (first!=null) Remove(first);
                            Remove(Path.Combine(root,Own));
                            Remove(Manifest);
                        }
                    }
                }

                // A crash leaves working files that nothing reads again. An engine still running holds its
                // lock, so its files stay. Creation time spares a session another game is just starting.
                static void Tidy(string working)
                {
                    foreach (var path in Directory.GetFiles(working,"*.sim*"))
                    {
                        string slot=path.EndsWith(".lock",StringComparison.Ordinal) ? path[..^5] : path;
                        try
                        {
                            if (File.GetCreationTimeUtc(path)>DateTime.UtcNow.AddMinutes(-10)) continue;
                            File.Delete(slot+".lock");
                            File.Delete(slot);
                        }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                    }
                }

                // Windows can hold one of these for a moment after an engine dies. Tidy removes it later.
                static void Discard(string slot)
                {
                    Remove(slot);
                    Remove(slot+".lock");
                }
            }

            // The state that was current when an older save was opened.
            const string Aside="replaced.json";
            // This world has had a pointer. If there is none now, it was lost.
            const string Confirmed="confirmed";
            // Checkpoints this version made, one in each line. Every save that needs one of them carries a copy,
            // so these files may go. All others stay. The list is dropped once an older version has been here,
            // because its saves may need any of them. Use it only with the folder claimed.
            const string Own="own.txt";
            static HashSet<string> OwnFiles(string root)
            {
                var path=Path.Combine(root,Own);
                try
                {
                    if (File.Exists(path)) return File.ReadAllLines(path)
                        .Where(d=>Name(d) && File.Exists(Path.Combine(root,d+".sim"))).ToHashSet();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                return new();
            }
            static bool Name(string digest) => digest?.Length==64 && digest.All(Uri.IsHexDigit);
            // Written before the file itself, so a crash leaves nothing that nobody remembers.
            static void Claim(string root,HashSet<string> ours,string digest)
            {
                try
                {
                    ours.Add(digest);
                    File.WriteAllLines(Path.Combine(root,Own),ours);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ours.Remove(digest); }
            }
            static void ClearOwn(string root,HashSet<string> ours,string current,string aside)
            {
                // One that is in use now goes next time.
                foreach (var digest in ours.Where(d=>d!=current && d!=aside)) Remove(Path.Combine(root,digest+".sim"));
            }
            static void Confirm(string root)
            {
                var path=Path.Combine(root,Confirmed);
                try { if (!File.Exists(path)) File.WriteAllBytes(path,Array.Empty<byte>()); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            static bool Lost(string root) => Directory.Exists(root) &&
                (File.Exists(Path.Combine(root,Confirmed)) || Directory.EnumerateFiles(root,"*.sim").Any());
            static Map Named(string path)
            {
                try { return File.Exists(path) ? JsonSerializer.Deserialize<Map>(File.ReadAllBytes(path)) : null; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
            }
            static void Remove(string path)
            {
                try { File.Delete(path); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }

            static async Task Drop(bool failed=false)
            {
                var ending=open;
                open=null;
                if (ending!=null) await ending.Close(failed).ConfigureAwait(false);
            }

            // Call when the world closes. The next call can always reopen from the published files.
            internal static async Task Release()
            {
                await Gate.WaitAsync().ConfigureAwait(false);
                try { await Drop().ConfigureAwait(false); }
                finally { Gate.Release(); }
            }

            // A rebuilt mod leaves its old session behind. Nothing uses that one again, so it ends here.
            static async void CloseIdle()
            {
                if (!Gate.Wait(0)) return;
                try { if (open!=null && DateTime.UtcNow-open.Used>=idle) await Drop().ConfigureAwait(false); }
                catch (Exception) { } // Nothing awaits a timer. A failed cleanup must not end the game.
                finally { Gate.Release(); }
            }
        }
    }
}
