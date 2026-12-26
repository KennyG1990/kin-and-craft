using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed partial class Society
    {
        // One serialized host world per save. A transaction works on a copy. Only a complete
        // generation can replace the previous checkpoint, including the map and receipt indexes.
        internal sealed partial class ResidentClock
        {
            sealed class Map
            {
                public string World { get; set; }
                public string Digest { get; set; }
                // Written by a version that puts the checkpoint itself into the world save. Without this an
                // older version was here, and its saves know their checkpoints only by name.
                public bool Carried { get; set; }
                public long Revision { get; set; }
                public Dictionary<string,Profile> People { get; set; } = new();
                public HashSet<string> Sites { get; set; } = new();
                public HashSet<string> Closed { get; set; } = new();
                public HashSet<string> Targets { get; set; } = new();
                public Dictionary<string,int> Connections { get; set; } = new();
                public Dictionary<string,int> Passages { get; set; } = new();
                public Dictionary<string,int> Supplies { get; set; } = new();
                public HashSet<string> Used { get; set; } = new();
                public Dictionary<string,long> Reports { get; set; } = new();
                // #273. Places that somebody does not use any more are given to new ones. Moved says which place such a name
                // stands for now, and Seen when somebody last looked at it.
                public Dictionary<string,string> Moved { get; set; } = new();
                public Dictionary<string,long> Seen { get; set; } = new();
                public int Refreshes { get; set; } // What a night's sleep gives back here. Zero in an older world, where that is 60.
            }
            // The last tick that the simulation knows.
            const long Forever=1_000_000_000_000;
            const int Refreshed=90;
            internal const string Untrained="unassigned";
            sealed record Rest(string Goal,string Target,long Start,long End,long Revision=1);
            sealed class Profile
            {
                public string Training { get; set; }
                public long Bound { get; set; }=1; // How often it was said who they are.
                public string Grant { get; set; }
                public long Farewells { get; set; } // How often they had to leave.
                public string Order { get; set; }
                public string Last { get; set; }
                public string Sleep { get; set; }
                public Rest Rest { get; set; }
                // #153. One commitment for each bed they ever had. It is switched on in the evening and off again in the morning.
                public Dictionary<string,Rest> Nights { get; set; } = new();
                public string Pending { get; set; }
                public long Since { get; set; } // How often the map had changed when that step began.
                public string Condition { get; set; }
                public string StopSite { get; set; }
                public Site StopPosition { get; set; }
                public string Locations { get; set; }
                public int Completed { get; set; }
                public long LastNight { get; set; } = -1;
                public bool Nightly { get; set; } // #497. They have promised to sleep only when they go to bed.
            }
            static readonly SemaphoreSlim Gate=new(1,1);
            Map map;
            Society cli;
            string actor;
            long tick, batch;
            Profile person => map.People[actor];
            string Node(string label) => Alias(actor)+"/"+label;
            static string HashFile(string path)
            {
                using var f=File.OpenRead(path);
                return Convert.ToHexString(SHA256.HashData(f));
            }
            static void Require(bool ok,string reason)
            {
                if (!ok) throw new InvalidDataException(reason);
            }
            // A Windows reader can deny replacement for the duration of a snapshot read.
            // Retry only the rename of the identical generation, never the simulation call.
            static async Task Publish(string temp,string pointer,CancellationToken cancel)
            {
                for(int attempt=0;;attempt++)
                {
                    try { File.Move(temp,pointer,true); return; }
                    catch(Exception ex) when ((ex is UnauthorizedAccessException or IOException) &&
                        attempt<12 && File.Exists(temp) && File.Exists(pointer))
                    {
                        await Task.Delay(10*(attempt+1),cancel).ConfigureAwait(false);
                    }
                }
            }

            // Each call is one transaction. It becomes real only when its checkpoint and map are published
            // together. Any failure discards the open session, so the next call starts from the last
            // published generation and never sees a half-finished change.
            static async Task<T> Run<T>(string save,string identity,Func<ResidentClock,Task<T>> action)
            {
                Require(Installed && Guid.TryParseExact(identity,"N",out _) && !string.IsNullOrWhiteSpace(save),"Missing identity or engine.");
                int opening=Volatile.Read(ref openings.Value);
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                await Gate.WaitAsync(timeout.Token).ConfigureAwait(false);
                try
                {
                    Require(opening==Volatile.Read(ref openings.Value),"That world was closed.");
                    await Restore(save,timeout.Token).ConfigureAwait(false);
                    var world=Alias(save);
                    var root=Path.Combine(Home,"residents",world);
                    Directory.CreateDirectory(root);
                    using var claim=new FileStream(Path.Combine(root,"writer.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
                    KeepNamed(save,root);
                    if (open?.Current(root)==false) await Drop().ConfigureAwait(false);
                    bool published=false;
                    try
                    {
                        open??=await Session.Start(world,root,timeout.Token).ConfigureAwait(false);
                        var session=open;
                        session.Engine.token=timeout.Token;
                        var clock=new ResidentClock { cli=session.Engine,map=session.Map,actor="npc/"+Alias(world+"/"+identity) };
                        if (session.Published==null) await clock.Create();
                        await clock.Refresh();
                        await clock.LetGo();
                        var result=await action(clock);
                        Require(opening==Volatile.Read(ref openings.Value),"That world was closed.");
                        await session.Publish(timeout.Token).ConfigureAwait(false);
                        published=true;
                        return result;
                    }
                    finally { if (!published) await Drop(true).ConfigureAwait(false); }
                }
                finally { Gate.Release(); }
            }
            async Task Create()
            {
                await cli.Call("defineNeed",new {needId="energy",capacity=100,weight=3,decay=0});
                await cli.Call("defineNeed",new {needId="lodging",capacity=100,weight=1,decay=1});
                await cli.Call("defineResource",new {resourceId="offer",capacity=1});
                await cli.Call("defineResource",new {resourceId="bed",capacity=1});
                await Sleep(1);
                await cli.Call("setupAutonomy",new {execution="host",retention=10000,
                    sites=new[]{new {siteId="village",neighbors=Array.Empty<string>(),targets=Array.Empty<string>()}}});
            }
            async Task Refresh()
            {
                var status=await cli.Call("autonomyStatus",new {});
                tick=status.GetProperty("tick").GetInt64();
                batch=status.GetProperty("batch").GetInt64();
            }
            // Nothing is folded that is newer than a step which waits for its answer. Whoever died in the middle of one, or lives
            // where nobody comes any more, would hold everything. Their step is refused after a very long time. If they do
            // come back, their order is still open.
            internal static long Patience=16384;
            async Task LetGo()
            {
                foreach (var (who,p) in map.People.Where(p=>p.Value.Pending!=null).ToArray())
                {
                    if (p.Since==0) p.Since=map.Revision;
                    if (map.Revision-p.Since<Patience || who==actor || p.Order==null) continue;
                    try
                    {
                        var one=new ResidentClock {cli=cli,map=map,actor=who,tick=tick,batch=batch};
                        var step=(await one.Mind()).GetProperty("step");
                        Require(step.GetProperty("token").GetString()==p.Pending,"Unknown step.");
                        await one.Declined(step);
                    }
                    // Somebody who is lost must not keep everybody else from their work. Tried again after as many changes.
                    catch (Exception e) when (e is InvalidDataException or System.Collections.Generic.KeyNotFoundException) { p.Since=map.Revision; }
                    await Refresh();
                }
            }
            async Task<JsonElement> Mind() => (await cli.Call("autonomyStatus",new {actorId=actor})).GetProperty("actor");
            async Task<int> Energy()
            {
                var status=await cli.Call("behaviorStatus",new {actorId=actor});
                return status.GetProperty("levels").EnumerateArray().Single(x=>x.GetProperty("needId").GetString()=="energy").GetProperty("level").GetInt32();
            }
            // #497. What somebody has promised for later they do not do by themselves before. Since ab33c7f a promise that was taken
            // back counts no longer, and whoever had little strength left lay down in the middle of the day. So everybody promises
            // to sleep at the end of all days as well. The nights have promises of their own.
            async Task OnlyAtNight()
            {
                foreach (var (who,p) in map.People.Where(p=>!p.Value.Nightly).ToArray())
                {
                    // Whoever cannot promise it must not keep everybody else from their work.
                    try
                    {
                        await cli.Call("setCommitment",new {actorId=who,authority="agreement",goalId="nights/"+Alias(who),revision=1,
                            actionId="sleep",start=Forever-2,end=Forever,importance=1,urgency=0});
                    }
                    catch (InvalidDataException) { continue; }
                    p.Nightly=true;
                    foreach (string bed in p.Nights.Keys.Where(t=>t!=p.Rest?.Target && map.Supplies.ContainsKey(t)).ToArray()) await Unmade(bed);
                }
            }
            // A need at zero does not wait for a promise. So a bed that nobody slept in is not there until the next night.
            async Task Unmade(string bed)
            {
                if (map.Used.Contains(bed)) return;
                await Refresh();
                // The simulation itself knows how often that happened. An older version of the mod would not.
                var there=(await cli.Call("behaviorStatus",new {targetId=bed})).GetProperty("stock");
                if (there.GetProperty("reserved").GetInt32()>0) return; // Somebody is about to lie down in it.
                long revision=(there.TryGetProperty("reconciliationRevision",out var last) && last.ValueKind==JsonValueKind.Number ? last.GetInt64() : 0)+1;
                if (there.GetProperty("units").GetInt32()>0)
                    await cli.Call("reconcileTarget",new {world=map.World,targetId=bed,units=0,revision,tick,source="host",reason="Nobody slept there."});
                map.Used.Add(bed);
            }
            async Task Advance(long until)
            {
                await OnlyAtNight();
                for (int i=0;i<64 && tick<until;i++)
                {
                    var res=await cli.Call("advanceAutonomy",new {batch=++batch,until,budget=256});
                    tick=res.GetProperty("tick").GetInt64();
                    if (res.GetProperty("caughtUp").GetBoolean()) return;
                }
                // Other residents can have advanced this same save past a late receipt.
                Require(tick>=until,"Incomplete scheduler advance.");
            }
            async Task Change(string kind,string siteId,string other=null,int cost=1) =>
                await cli.Call("reviseHabitat",new {kind,siteId,other,cost,revision=++map.Revision});
            async Task Site(string id)
            {
                if (map.Sites.Add(id)) await Change("add",id);
            }
            async Task Supply(string site,string target,string resource)
            {
                int revision=map.Supplies.GetValueOrDefault(target);
                // Still there if nobody used it. Everything holds one unit.
                if (revision>0 && !map.Used.Remove(target)) return;
                await cli.Call("supplyTarget",new {targetId=target,resourceId=resource,revision=revision+1,units=1});
                map.Supplies[target]=revision+1;
                if (map.Targets.Add(target)) await Change("attach",site,target);
            }
            async Task Register(string identity,string training,int energy)
            {
                if (map.People.TryGetValue(actor,out var current))
                {
                    if (current.Training==training) return;
                    // #285. A child has no trade. Once it is grown up it has one, and keeps it.
                    Require(current.Training==Untrained,"Changed enrollment.");
                    await cli.Call("bindActor",new {actorId=actor,hostKey="resident/"+identity,kind="villager",
                        tags=new[]{"qualified/"+training},capabilities=new[]{"witness"},expectedRevision=current.Bound});
                    (current.Training,current.Bound)=(training,current.Bound+1);
                    return;
                }
                await cli.Call("bindActor",new {actorId=actor,hostKey="resident/"+identity,kind="villager",
                    tags=new[]{"qualified/"+training},capabilities=new[]{"witness"}});
                await cli.Call("addNeed",new {actorId=actor,needId="energy",level=energy});
                await cli.Call("addNeed",new {actorId=actor,needId="lodging",level=0});
                await Site(Node("start"));
                await cli.Call("enrollActor",new {actorId=actor,home=Node("start"),threshold=20});
                await cli.Call("setRouteLearning",new {actorId=actor,revision=1,context="onfoot"});
                map.People.Add(actor,new Profile{Training=training});
            }
        }
    }
}
