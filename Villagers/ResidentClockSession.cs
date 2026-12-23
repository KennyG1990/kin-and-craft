using System;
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
                string root, slot, settings, first;
                internal string Slot => slot;
                string Manifest => Path.Combine(root,"host.json");
                string Pointer => Path.Combine(root,"latest.json");

                internal static async Task<Session> Start(string world,string root,CancellationToken cancel)
                {
                    string manifest=Path.Combine(root,"host.json"), pointer=Path.Combine(root,"latest.json");
                    var settings=JsonSerializer.Serialize(new { version=1,world,
                        provides=new[]{"actorIds","opportunities","actionOutcomes","witnesses"},
                        enable=new[]{"identity","behavior","memory"} });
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
                    // Its content follows from the world's name, so a lost one can be written again.
                    if (fresh || !File.Exists(manifest)) File.WriteAllText(manifest,settings);
                    Society engine=null;
                    try
                    {
                        Require(map!=null && map.World==world && File.ReadAllText(manifest)==settings,"Wrong simulation owner.");
                        if (!fresh)
                        {
                            Require(map.Digest?.Length==64 && map.Digest.All(Uri.IsHexDigit),"Invalid generation.");
                            File.Copy(Path.Combine(root,map.Digest+".sim"),slot);
                            Require(HashFile(slot)==map.Digest,"Corrupt simulation generation.");
                        }
                        engine=new Society(manifest,slot,false,cancel);
                        Launches++;
                        var hello=await engine.Read().ConfigureAwait(false);
                        Require(hello.GetProperty("ready").GetBoolean() && hello.GetProperty("world").GetString()==world &&
                            hello.GetProperty("version").GetInt32()==1,"Wrong engine world.");
                        return new Session { Engine=engine,Map=map,Published=fresh ? null : seen,root=root,slot=slot,settings=settings };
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
                    string before=Map.Digest;
                    bool carried=Map.Carried;
                    // The engine closes each finished save. Taking the file leaves its next save a clean slot.
                    Map.Digest=HashFile(slot);
                    var final=Path.Combine(root,Map.Digest+".sim");
                    // An older save, or the moment set aside, may already know a file with this name. Then it stays.
                    if (Map.Digest!=before) Map.Carried=!File.Exists(final);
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
                    if (carried && before!=null && before!=Map.Digest) Remove(Path.Combine(root,before+".sim"));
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
