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
            static readonly TimeSpan Idle=TimeSpan.FromMinutes(1);
            static readonly Timer Sweep=new(_=>CloseIdle(),null,Idle,Idle);
            // Diagnostics for the offline checks.
            internal static int Launches { get; private set; }
            internal static int? Engine => open?.Engine.child.Id;

            sealed class Session
            {
                internal Society Engine { get; private init; }
                internal Map Map { get; private init; }
                // The exact pointer bytes this session last wrote or opened. Null before the first publish.
                internal byte[] Published { get; private set; }
                internal DateTime Used { get; private set; }=DateTime.UtcNow;
                string root, slot, settings;
                string Manifest => Path.Combine(root,"host.json");
                string Pointer => Path.Combine(root,"latest.json");

                internal static async Task<Session> Start(string world,string root,CancellationToken cancel)
                {
                    string manifest=Path.Combine(root,"host.json"), pointer=Path.Combine(root,"latest.json");
                    var settings=JsonSerializer.Serialize(new { version=1,world,
                        provides=new[]{"actorIds","opportunities","actionOutcomes","witnesses"},
                        enable=new[]{"identity","behavior","memory"} });
                    string slot=Path.Combine(root,Guid.NewGuid().ToString("N")+".sim");
                    bool fresh=!File.Exists(pointer);
                    if (fresh)
                    {
                        Require(!File.Exists(manifest) && !Directory.EnumerateFiles(root,"*.sim").Any(),"Missing paired checkpoint.");
                        File.WriteAllText(manifest,settings);
                    }
                    Society engine=null;
                    try
                    {
                        var seen=fresh ? null : File.ReadAllBytes(pointer);
                        var map=fresh ? new Map {World=world} : JsonSerializer.Deserialize<Map>(seen);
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
                        return new Session { Engine=engine,Map=map,Published=seen,root=root,slot=slot,settings=settings };
                    }
                    catch
                    {
                        if (engine!=null) await engine.Retire().ConfigureAwait(false);
                        Discard(slot);
                        if (fresh) File.Delete(manifest);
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
                    if (File.Exists(final)) Require(HashFile(final)==Map.Digest,"Checkpoint collision.");
                    else File.Move(slot,final);
                    var next=JsonSerializer.SerializeToUtf8Bytes(Map);
                    File.WriteAllBytes(slot+".json",next);
                    await ResidentClock.Publish(slot+".json",Pointer,cancel).ConfigureAwait(false);
                    Published=next;
                    Used=DateTime.UtcNow;
                }

                internal async Task Close()
                {
                    try { await Engine.Retire().ConfigureAwait(false); }
                    finally
                    {
                        Discard(slot);
                        if (Published==null && !File.Exists(Pointer)) File.Delete(Manifest);
                    }
                }

                // A scanner can hold one of these for a moment. A leftover is harmless and never read again.
                static void Discard(string slot)
                {
                    foreach (var path in new[]{slot,slot+".json",slot+".lock"})
                        try { File.Delete(path); }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }
            }

            static async Task Drop()
            {
                var ending=open;
                open=null;
                if (ending!=null) await ending.Close().ConfigureAwait(false);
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
                try { if (open!=null && DateTime.UtcNow-open.Used>=Idle) await Drop().ConfigureAwait(false); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { }
                finally { Gate.Release(); }
            }
        }
    }
}
