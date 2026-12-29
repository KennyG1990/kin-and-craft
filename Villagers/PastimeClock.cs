using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VillageSample
{
    // One person who has nothing to do for a while. Offers: what there is, and how many steps away. Did: what they have done since the last time, "" when it came to nothing, or null.
    internal sealed record FreePerson(string Id,IReadOnlyDictionary<string,int> Likes,IReadOnlyDictionary<string,int> Offers,string Did);

    internal sealed partial class Society
    {
        // #545. What people do in their free hours. The world of their work is run by the simulation's own clock and takes no single questions, so this is
        // a small world of its own beside it: what each person misses, what they like, and what they did last. Losing it costs nobody anything.
        internal static class PastimeClock
        {
            sealed class Person
            {
                public string Actor { get; set; }
                public long Turn { get; set; }
                public string Intent { get; set; }
                public string Doing { get; set; }
                public long Due { get; set; }
                public List<string> Before { get; set; } = new();
                public Dictionary<string,long> Vain { get; set; } = new(); // What did not come about, and until when they leave it.
                public Dictionary<string,int> Likes { get; set; } = new();
                public Dictionary<string,int> Said { get; set; } = new(); // How often each liking was told.
            }
            sealed class Book
            {
                public string World { get; set; }
                public long Tick { get; set; }
                public long Uses { get; set; }
                public int Refills { get; set; }
                public Dictionary<string,Person> People { get; set; } = new();
            }

            const int Stock=1_000_000, Quarter=4; // A pastime is no thing that runs out. Four ticks are an hour.
            const long Idle=120_000;
            static readonly SemaphoreSlim Gate=new(1,1);
            static Society engine; static Book book; static string open, pages; static long used;
            static readonly Timer Sweep=new(_=>CloseIdle(),null,Idle,Idle);
            internal static bool Running => engine!=null; // For checks.

            static async void CloseIdle()
            {
                if (engine==null || Environment.TickCount64-Volatile.Read(ref used)<Idle || !await Gate.WaitAsync(0).ConfigureAwait(false)) return;
                try { await Close().ConfigureAwait(false); }
                catch (Exception) { }
                finally { Gate.Release(); }
            }
            internal static async Task Release()
            {
                await Gate.WaitAsync().ConfigureAwait(false);
                try { await Close().ConfigureAwait(false); }
                finally { Gate.Release(); }
            }
            static async Task Close(bool failed=false)
            {
                var was=engine; (engine,book,open)=(null,null,null);
                if (was==null) return;
                was.token=CancellationToken.None;
                try { await was.Retire(failed).ConfigureAwait(false); } catch (Exception) { }
            }

            static async Task Open(string save,CancellationToken cancel)
            {
                if (engine!=null && open==save && !engine.child.HasExited) { engine.token=cancel; return; }
                await Close().ConfigureAwait(false);
                string world=Alias(save+"/pastimes"), root=Path.Combine(Home,"pastimes",Alias(save));
                string manifest=Path.Combine(root,"host.json"), slot=Path.Combine(root,"world.sim");
                pages=Path.Combine(root,"people.json");
                Directory.CreateDirectory(root);
                string settings=JsonSerializer.Serialize(new { version=1,world,provides=new[] {"actorIds","opportunities","actionOutcomes"},enable=new[] {"identity","behavior"},checkpointEncoding="br2" });
                Book kept=null;
                try { if (File.Exists(slot) && File.Exists(pages) && File.Exists(manifest) && File.ReadAllText(manifest)==settings) kept=JsonSerializer.Deserialize<Book>(File.ReadAllText(pages)); }
                catch (JsonException) { }
                if (kept?.World!=world) kept=null;
                if (kept==null) { foreach (string old in new[] {slot,pages}) File.Delete(old); File.WriteAllText(manifest,settings); }
                var host=new Society(manifest,slot,false,cancel);
                try
                {
                    var hello=await host.Read().ConfigureAwait(false);
                    if (!hello.GetProperty("ready").GetBoolean() || hello.GetProperty("version").GetInt32()!=1 || hello.GetProperty("world").GetString()!=world) throw new InvalidDataException("Another world.");
                    (engine,book,open)=(host,kept ?? new Book {World=world},save);
                    if (kept==null) await Begin().ConfigureAwait(false);
                }
                catch
                {
                    engine=host;
                    await Close(true).ConfigureAwait(false);
                    // The next time begins with a new one.
                    foreach (string old in new[] {slot,pages}) File.Delete(old);
                    throw;
                }
            }

            static async Task Begin()
            {
                foreach (var (need,weight,loses) in Pastime.Needs) await engine.Call("defineNeed",new {needId=need,capacity=Pastime.Full,weight,decay=loses}).ConfigureAwait(false);
                foreach (var p in Pastime.All)
                {
                    await engine.Call("defineResource",new {resourceId="place/"+p.Code,capacity=Stock}).ConfigureAwait(false);
                    var gives=p.Gives.Select(g=>new {needId=g.Need,delta=g.Gives}).ToArray();
                    await engine.Call("defineAction",new {actionId=p.Code,version=1,resourceId="place/"+p.Code,units=1,duration=1,effects=gives,family=p.Code}).ConfigureAwait(false);
                }
                await Refill().ConfigureAwait(false);
            }
            static async Task Refill()
            {
                book.Refills++;
                foreach (var p in Pastime.All) await engine.Call("supplyTarget",new {targetId=p.Code,resourceId="place/"+p.Code,revision=book.Refills,units=Stock/2}).ConfigureAwait(false);
                book.Uses=0;
            }

            // What each of them does next, or nothing when they would rather stay as they are.
            internal static async Task<Dictionary<string,string>> Choose(string save,FreePerson[] people,double hours)
            {
                if (!Installed || people.Length==0) return new();
                using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                await Gate.WaitAsync(limit.Token).ConfigureAwait(false);
                bool done=false;
                try
                {
                    await Open(save,limit.Token).ConfigureAwait(false);
                    Volatile.Write(ref used,Environment.TickCount64);
                    book.Tick=Math.Max(book.Tick,(long)(hours*Quarter)); // The clock of a world can be put back. This one never goes back.
                    var next=new Dictionary<string,string>();
                    foreach (var who in people)
                    {
                        if (await One(who).ConfigureAwait(false) is { } does) next[who.Id]=does;
                        if (++book.Uses>=Stock/2-1000) await Refill().ConfigureAwait(false);
                    }
                    await engine.Call("save",new {}).ConfigureAwait(false);
                    string temp=pages+".new";
                    await File.WriteAllTextAsync(temp,JsonSerializer.Serialize(book),limit.Token).ConfigureAwait(false);
                    File.Move(temp,pages,true);
                    done=true;
                    return next;
                }
                finally
                {
                    // Their book and the simulation's no longer agree. Both begin anew.
                    if (!done) { string both=pages; await Close(true).ConfigureAwait(false); if (both!=null) File.Delete(both); }
                    Gate.Release();
                }
            }

            static async Task<long> Now() => (await engine.Call("behaviorStatus",new {}).ConfigureAwait(false)).GetProperty("tick").GetInt64();

            static async Task<string> One(FreePerson who)
            {
                if (!book.People.TryGetValue(who.Id,out var p))
                {
                    p=new Person {Actor="free/"+Alias(who.Id)};
                    await engine.Call("bindActor",new {actorId=p.Actor,hostKey="person/"+Alias(who.Id),kind="villager"}).ConfigureAwait(false);
                    // They do not all begin with the same wish.
                    foreach (var (need,_,_) in Pastime.Needs) await engine.Call("addNeed",new {actorId=p.Actor,needId=need,level=TraitList.Draw(who.Id,"misses-"+need).Next(200,700)}).ConfigureAwait(false);
                    book.People[who.Id]=p;
                }
                long? now=null; // The simulation takes these only for its own present.
                foreach (var (code,likes) in who.Likes)
                {
                    if (p.Likes.TryGetValue(code,out int said) && said==likes) continue;
                    p.Said[code]=p.Said.GetValueOrDefault(code)+1;
                    await engine.Call("setInclination",new {actorId=p.Actor,family=code,affinity=likes,revision=p.Said[code],tick=now ??= await Now().ConfigureAwait(false),source="character"}).ConfigureAwait(false);
                    p.Likes[code]=likes;
                }
                bool told=false;
                if (p.Intent!=null)
                {
                    bool happened=who.Did==p.Doing && book.Tick>=p.Due;
                    await engine.Call("resolveAction",new {actorId=p.Actor,intentId=p.Intent,tick=book.Tick,success=happened}).ConfigureAwait(false);
                    if (who.Did=="") p.Vain[p.Doing]=book.Tick+Quarter;
                    if (happened) told=true;
                    (p.Intent,p.Doing)=(null,null);
                }
                if (Pastime.Of(who.Did) is { } did)
                {
                    // Somebody asked them to come along, whatever they had wanted. It does them as much good.
                    if (!told)
                        foreach (var (need,gives) in did.Gives)
                            await engine.Call("reportNeedDelta",new {world=book.World,eventId=$"{p.Actor}/{p.Turn}/{need}",actorId=p.Actor,needId=need,delta=gives,tick=await Now().ConfigureAwait(false),source="server",reason=did.Code}).ConfigureAwait(false);
                    p.Before=p.Before.Append(did.Code).TakeLast(4).ToList();
                }
                foreach (string over in p.Vain.Where(x=>x.Value<=book.Tick).Select(x=>x.Key).ToArray()) p.Vain.Remove(over);
                var offers=Pastime.Fresh(who.Offers.Keys.Where(o=>!p.Vain.ContainsKey(o)),p.Before);
                if (offers.Length==0) return null;
                var result=await engine.Call("chooseAction",new {actorId=p.Actor,turn=++p.Turn,tick=book.Tick,contextId="free",
                    opportunities=offers.Select(o=>new {targetId=o,cost=Math.Clamp(who.Offers[o],0,1000)*Step})}).ConfigureAwait(false);
                if (result.GetProperty("state").GetString()!="pending") return null;
                var intent=result.GetProperty("intent");
                (p.Intent,p.Doing,p.Due)=(intent.GetProperty("intentId").GetString(),intent.GetProperty("actionId").GetString(),intent.GetProperty("dueTick").GetInt64());
                if (!who.Offers.ContainsKey(p.Doing)) throw new InvalidDataException("Something that nobody offered.");
                return p.Doing;
            }
            const int Step=500; // What a step on the way there counts. Fifty steps weigh as much as a tenth of a missing talk.
        }
    }
}
