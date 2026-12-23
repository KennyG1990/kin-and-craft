using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VillageSample
{
    // A world save and the simulation are separate files. The save carries the exact pointer that was
    // current when it was written, so reopening it brings villagers back to that same moment.
    internal sealed partial class Society
    {
        internal sealed partial class ResidentClock
        {
            // Worlds whose record is not restored yet, with the reason. Nobody acts there until it is.
            // A rebuilt mod is a new assembly in the same process and must not forget this.
            static readonly ConcurrentDictionary<string,(byte[] Mark,string Reason)> waiting=
                Shared<ConcurrentDictionary<string,(byte[],string)>>("villagersample:unrestored");
            // How many times a world was opened. A call left over from an earlier opening must not act in this one.
            static readonly StrongBox<int> openings=Shared<StrongBox<int>>("villagersample:openings");
            static T Shared<T>(string key) where T:class,new()
            {
                lock (AppDomain.CurrentDomain)
                {
                    if (AppDomain.CurrentDomain.GetData(key) is not T known) AppDomain.CurrentDomain.SetData(key,known=new());
                    return known;
                }
            }

            // Why villagers in this world cannot act, or null.
            internal static string Problem(string save) => waiting.TryGetValue(save,out var w) ? w.Reason : null;

            // What to store with the world now. Null means keep whatever the save already has.
            internal static byte[] Mark(string save)
            {
                if (!Installed || waiting.ContainsKey(save)) return null;
                string world=Alias(save), root=Path.Combine(Home,"residents",world), pointer=Path.Combine(root,"latest.json");
                for (int attempt=0;;attempt++)
                    try
                    {
                        if (File.Exists(pointer)) return File.ReadAllBytes(pointer);
                        // Checkpoints without a pointer mean it was lost. That is not a world with nobody in it.
                        if (Directory.Exists(root) && Directory.EnumerateFiles(root,"*.sim").Any())
                            throw new InvalidDataException("The villagers' current record is missing.");
                        return JsonSerializer.SerializeToUtf8Bytes(new Map {World=world});
                    }
                    // The pointer is being replaced at this instant.
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt<20) { Thread.Sleep(10); }
            }

            // Put the simulation where this save left it. Returns why it could not, or null. A rebuilt mod
            // in a running world never rewinds, it only finishes a restore that is still waiting.
            internal static async Task<string> Pair(string save,byte[] mark,bool reopened)
            {
                if (reopened)
                {
                    Interlocked.Increment(ref openings.Value);
                    if (mark!=null) waiting[save]=(mark,"The villager records for this save are not open yet.");
                    else waiting.TryRemove(save,out _);
                }
                if (!waiting.ContainsKey(save)) return null;
                try
                {
                    // The next villager who acts tries again, so do not hold the world up for long.
                    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    await Gate.WaitAsync(timeout.Token).ConfigureAwait(false);
                    try { await Restore(save,timeout.Token).ConfigureAwait(false); }
                    finally { Gate.Release(); }
                }
                catch (Exception e) when (e is InvalidDataException or OperationCanceledException) { }
                return Problem(save);
            }

            // Another opening may have asked for a different moment meanwhile. That request is not ours to touch.
            static bool Ours(string save,byte[] mark,out (byte[] Mark,string Reason) request) =>
                waiting.TryGetValue(save,out request) && ReferenceEquals(request.Mark,mark);

            // Call with the gate held.
            static async Task Restore(string save,CancellationToken cancel)
            {
                if (!waiting.TryGetValue(save,out var wanted)) return;
                try
                {
                    Require(Installed,"The villagers' simulation is not installed.");
                    string world=Alias(save), root=Path.Combine(Home,"residents",world), pointer=Path.Combine(root,"latest.json");
                    var map=JsonSerializer.Deserialize<Map>(wanted.Mark);
                    Require(map?.World==world,"This save's villager records belong to another world.");
                    if (map.Digest!=null)
                    {
                        Require(map.Digest.Length==64 && map.Digest.All(Uri.IsHexDigit),"This save's villager records are unreadable.");
                        var generation=Path.Combine(root,map.Digest+".sim");
                        Require(File.Exists(generation),"The villager records for this save are missing.");
                        Require(HashFile(generation)==map.Digest,"The villager records for this save are damaged.");
                    }
                    // A call from an older build of the mod may still be finishing. Read only once nobody can write.
                    using var claim=Directory.Exists(root)
                        ? new FileStream(Path.Combine(root,"writer.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None) : null;
                    var now=File.Exists(pointer) ? File.ReadAllBytes(pointer) : null;
                    bool lost=now==null && Directory.Exists(root) && Directory.EnumerateFiles(root,"*.sim").Any();
                    if (now==null ? map.Digest!=null || lost : !now.AsSpan().SequenceEqual(wanted.Mark))
                    {
                        await Drop().ConfigureAwait(false);
                        var temp=Path.Combine(root,Guid.NewGuid().ToString("N")+".mark.json");
                        try
                        {
                            File.WriteAllBytes(temp,wanted.Mark);
                            await Publish(temp,pointer,cancel).ConfigureAwait(false);
                            // The later moment, in case it was wanted after all.
                            if (now!=null) try { File.WriteAllBytes(Path.Combine(root,"replaced.json"),now); }
                                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                        }
                        finally { File.Delete(temp); }
                    }
                    while (Ours(save,wanted.Mark,out var request) && !waiting.TryRemove(new(save,request))) { }
                }
                catch (Exception e)
                {
                    string reason=e is InvalidDataException ? e.Message : "The villager records for this save could not be opened.";
                    while (Ours(save,wanted.Mark,out var request) && !waiting.TryUpdate(save,(wanted.Mark,reason),request)) { }
                    throw new InvalidDataException(reason,e);
                }
            }
        }
    }
}
