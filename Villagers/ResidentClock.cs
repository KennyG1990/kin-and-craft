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
                public long Revision { get; set; }
                public Dictionary<string,Profile> People { get; set; } = new();
                public HashSet<string> Sites { get; set; } = new();
                public HashSet<string> Closed { get; set; } = new();
                public HashSet<string> Targets { get; set; } = new();
                public Dictionary<string,int> Connections { get; set; } = new();
                public Dictionary<string,long> Reports { get; set; } = new();
            }
            sealed class Profile
            {
                public string Training { get; set; }
                public string Grant { get; set; }
                public string Order { get; set; }
                public string Last { get; set; }
                public string Sleep { get; set; }
                public string Pending { get; set; }
                public string Condition { get; set; }
                public string StopSite { get; set; }
                public Site StopPosition { get; set; }
                public string Locations { get; set; }
                public int Completed { get; set; }
                public long LastNight { get; set; } = -1;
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

            static async Task<T> Run<T>(string save,string identity,Func<ResidentClock,Task<T>> action)
            {
                Require(Installed && Guid.TryParseExact(identity,"N",out _) && !string.IsNullOrWhiteSpace(save),"Missing identity or engine.");
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                await Gate.WaitAsync(timeout.Token).ConfigureAwait(false);
                try
                {
                    var world=Alias(save);
                    var root=Path.Combine(Home,"residents",world);
                    Directory.CreateDirectory(root);
                    using var claim=new FileStream(Path.Combine(root,"writer.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
                    string manifest=Path.Combine(root,"host.json");
                    var settings=JsonSerializer.Serialize(new { version=1,world,
                        provides=new[]{"actorIds","opportunities","actionOutcomes","witnesses"},
                        enable=new[]{"identity","behavior","memory"} });
                    string pointer=Path.Combine(root,"latest.json");
                    string slot=Path.Combine(root,Guid.NewGuid().ToString("N")+".sim");
                    bool fresh=!File.Exists(pointer);
                    if (fresh)
                    {
                        Require(!File.Exists(manifest) && !Directory.EnumerateFiles(root,"*.sim").Any(),"Missing paired checkpoint.");
                        File.WriteAllText(manifest,settings);
                    }
                    var state=fresh ? new Map {World=world} : JsonSerializer.Deserialize<Map>(File.ReadAllBytes(pointer));
                    Require(state!=null && state.World==world && File.ReadAllText(manifest)==settings,"Wrong simulation owner.");
                    if (!fresh)
                    {
                        Require(state.Digest?.Length==64 && state.Digest.All(Uri.IsHexDigit),"Invalid generation.");
                        File.Copy(Path.Combine(root,state.Digest+".sim"),slot);
                        Require(HashFile(slot)==state.Digest,"Corrupt simulation generation.");
                    }
                    try
                    {
                        T result;
                        using (var engine=new Society(manifest,slot,false,timeout.Token))
                        {
                            var hello=await engine.Read();
                            Require(hello.GetProperty("ready").GetBoolean() && hello.GetProperty("world").GetString()==world &&
                                hello.GetProperty("version").GetInt32()==1,"Wrong engine world.");
                            var clock=new ResidentClock { cli=engine,map=state,actor="npc/"+Alias(world+"/"+identity) };
                            if (fresh) await clock.Create();
                            await clock.Refresh();
                            result=await action(clock);
                            await engine.Call("save",new {});
                        }
                        state.Digest=HashFile(slot);
                        var final=Path.Combine(root,state.Digest+".sim");
                        if (File.Exists(final)) Require(HashFile(final)==state.Digest,"Checkpoint collision.");
                        else File.Move(slot,final);
                        File.WriteAllBytes(slot+".json",JsonSerializer.SerializeToUtf8Bytes(state));
                        await Publish(slot+".json",pointer,timeout.Token);
                        return result;
                    }
                    finally
                    {
                        if (File.Exists(slot)) File.Delete(slot);
                        if (fresh && !File.Exists(pointer)) File.Delete(manifest);
                    }
                }
                finally { Gate.Release(); }
            }
            async Task Create()
            {
                await cli.Call("defineNeed",new {needId="energy",capacity=100,weight=3,decay=0});
                await cli.Call("defineNeed",new {needId="lodging",capacity=100,weight=1,decay=1});
                await cli.Call("defineResource",new {resourceId="offer",capacity=1});
                await cli.Call("defineResource",new {resourceId="bed",capacity=1});
                await cli.Call("defineAction",new {actionId="sleep",version=1,resourceId="bed",units=1,duration=2,
                    effects=new[]{new Effect("energy",60)}.Select(e=>new {needId=e.NeedId,delta=e.Delta})});
                await cli.Call("setupAutonomy",new {execution="host",retention=10000,
                    sites=new[]{new {siteId="village",neighbors=Array.Empty<string>(),targets=Array.Empty<string>()}}});
            }
            async Task Refresh()
            {
                var status=await cli.Call("autonomyStatus",new {});
                tick=status.GetProperty("tick").GetInt64();
                batch=status.GetProperty("batch").GetInt64();
            }
            async Task<JsonElement> Mind() => (await cli.Call("autonomyStatus",new {actorId=actor})).GetProperty("actor");
            async Task<int> Energy()
            {
                var status=await cli.Call("behaviorStatus",new {actorId=actor});
                return status.GetProperty("levels").EnumerateArray().Single(x=>x.GetProperty("needId").GetString()=="energy").GetProperty("level").GetInt32();
            }
            async Task Advance(long until)
            {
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
                await cli.Call("supplyTarget",new {targetId=target,resourceId=resource,revision=1,units=1});
                if (map.Targets.Add(target)) await Change("attach",site,target);
            }
            async Task Register(string identity,string training,int energy)
            {
                if (map.People.TryGetValue(actor,out var current))
                {
                    Require(current.Training==training,"Changed enrollment.");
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
