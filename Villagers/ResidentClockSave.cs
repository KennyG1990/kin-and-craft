using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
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
            const string WaitingKey="villagersample:unrestored";
            static readonly ConcurrentDictionary<string,(byte[] Mark,string Reason)> waiting=Shared();
            static ConcurrentDictionary<string,(byte[],string)> Shared()
            {
                lock (AppDomain.CurrentDomain)
                {
                    if (AppDomain.CurrentDomain.GetData(WaitingKey) is not ConcurrentDictionary<string,(byte[],string)> known)
                        AppDomain.CurrentDomain.SetData(WaitingKey,known=new());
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
                    waiting.TryRemove(save,out _);
                    if (mark!=null) waiting[save]=(mark,"The villager records for this save are not open yet.");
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
                    var now=File.Exists(pointer) ? File.ReadAllBytes(pointer) : null;
                    bool lost=now==null && Directory.Exists(root) && Directory.EnumerateFiles(root,"*.sim").Any();
                    if (now==null ? map.Digest!=null || lost : !now.AsSpan().SequenceEqual(wanted.Mark))
                    {
                        await Drop().ConfigureAwait(false);
                        Directory.CreateDirectory(root);
                        using var claim=new FileStream(Path.Combine(root,"writer.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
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
                    waiting.TryRemove(save,out _);
                }
                catch (Exception e)
                {
                    string reason=e is InvalidDataException ? e.Message : "The villager records for this save could not be opened.";
                    waiting[save]=(wanted.Mark,reason);
                    throw new InvalidDataException(reason,e);
                }
            }
        }
    }
}
