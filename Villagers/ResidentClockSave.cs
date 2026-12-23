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
            static readonly ConcurrentDictionary<string,string> unpaired=new();

            // What to store with the world now. Null means keep whatever the save already has.
            internal static byte[] Mark(string save)
            {
                if (!Installed || unpaired.ContainsKey(save)) return null;
                string world=Alias(save), pointer=Path.Combine(Home,"residents",world,"latest.json");
                for (int attempt=0;;attempt++)
                    try
                    {
                        return File.Exists(pointer) ? File.ReadAllBytes(pointer) :
                            JsonSerializer.SerializeToUtf8Bytes(new Map {World=world});
                    }
                    // The pointer is being replaced at this instant.
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt<20) { Thread.Sleep(10); }
            }

            // Put the simulation where this save left it. A rebuilt mod in a running world only checks.
            internal static async Task Pair(string save,byte[] mark,bool reopened)
            {
                unpaired.TryRemove(save,out _);
                if (mark==null || !Installed) return;
                try
                {
                    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                    await Gate.WaitAsync(timeout.Token).ConfigureAwait(false);
                    try
                    {
                        string world=Alias(save), root=Path.Combine(Home,"residents",world), pointer=Path.Combine(root,"latest.json");
                        var map=JsonSerializer.Deserialize<Map>(mark);
                        Require(map?.World==world,"This save's villager records belong to another world.");
                        if (map.Digest!=null)
                        {
                            Require(map.Digest.Length==64 && map.Digest.All(Uri.IsHexDigit),"This save's villager records are unreadable.");
                            var generation=Path.Combine(root,map.Digest+".sim");
                            Require(File.Exists(generation),"The villager records for this save are missing.");
                            Require(HashFile(generation)==map.Digest,"The villager records for this save are damaged.");
                        }
                        if (!reopened) return;
                        bool any=File.Exists(pointer);
                        if (any ? File.ReadAllBytes(pointer).AsSpan().SequenceEqual(mark) : map.Digest==null) return;
                        await Drop().ConfigureAwait(false);
                        Directory.CreateDirectory(root);
                        using var claim=new FileStream(Path.Combine(root,"writer.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
                        if (any) File.Copy(pointer,Path.Combine(root,"replaced.json"),true);
                        var temp=Path.Combine(root,Guid.NewGuid().ToString("N")+".mark.json");
                        try
                        {
                            File.WriteAllBytes(temp,mark);
                            await Publish(temp,pointer,timeout.Token).ConfigureAwait(false);
                        }
                        finally { File.Delete(temp); }
                    }
                    finally { Gate.Release(); }
                }
                catch (Exception e)
                {
                    string reason=e is InvalidDataException ? e.Message : "The villager records for this save could not be opened.";
                    unpaired[save]=reason;
                    throw new InvalidDataException(reason,e);
                }
            }
        }
    }
}
