using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VillageSample
{
    // A world save and the simulation are separate files. The save carries the exact pointer that was
    // current when it was written and the checkpoint it names, so reopening it brings villagers back to
    // that same moment. Checkpoints that a newer one replaced can then be removed.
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
            // The checkpoint that came with a record, found by that exact record.
            static readonly ConditionalWeakTable<byte[],byte[]> contents=Shared<ConditionalWeakTable<byte[],byte[]>>("villagersample:contents");
            // Checkpoints that a save was seen to know only by name. An older version of the mod wrote it.
            static readonly ConcurrentDictionary<string,string> named=Shared<ConcurrentDictionary<string,string>>("villagersample:named");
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

            // What a save says in which the villagers never decided anything.
            static byte[] Nobody(string save) => JsonSerializer.SerializeToUtf8Bytes(new Map {World=Alias(save),Carried=true});
            internal static bool Empty(string save,byte[] mark) => mark.AsSpan().SequenceEqual(Nobody(save));
            // #254. Such a save has no record of its own, so that a world without a village stays as it is. When a later
            // moment of the same world had villagers, they have to forget it.
            internal static byte[] Before(string save) =>
                Installed && File.Exists(Path.Combine(Home,"residents",Alias(save),"latest.json")) ? Nobody(save) : null;

            // What to store with the world now: the pointer, and the checkpoint it names in packed form.
            // Null means keep whatever the save already has. The two always belong together.
            internal static byte[] Mark(string save,out byte[] content)
            {
                content=Array.Empty<byte>();
                if (!Installed || waiting.ContainsKey(save)) return null;
                string world=Alias(save), root=Path.Combine(Home,"residents",world), pointer=Path.Combine(root,"latest.json");
                for (int attempt=0;;attempt++)
                    try
                    {
                        if (File.Exists(pointer))
                        {
                            var mark=File.ReadAllBytes(pointer);
                            string digest;
                            try { digest=JsonSerializer.Deserialize<Map>(mark)?.Digest; }
                            catch (JsonException e) { throw new InvalidDataException("The villagers' current record is unreadable.",e); }
                            if (digest==null) return mark;
                            Require(Name(digest),"The villagers' current record is unreadable.");
                            var file=Path.Combine(root,digest+".sim");
                            // One that is lost or damaged is reported when the world opens, as it is on the next decision now.
                            if (attempt<20 || File.Exists(file)) content=Pack(file,digest);
                            return mark;
                        }
                        // That is not a world with nobody in it.
                        if (Lost(root)) throw new InvalidDataException("The villagers' current record is missing.");
                        return Nobody(save);
                    }
                    // A newer pair is being published at this instant. Read both again.
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt<20) { Thread.Sleep(10); }
            }

            static byte[] Pack(string file,string digest)
            {
                byte[] data;
                // The simulation may remove this file at any moment. Reading it must not get in the way.
                using (var from=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                {
                    data=new byte[from.Length];
                    from.ReadExactly(data);
                }
                if (Convert.ToHexString(SHA256.HashData(data))!=digest) return Array.Empty<byte>();
                using var packed=new MemoryStream();
                using (var zip=new GZipStream(packed,CompressionLevel.Fastest)) zip.Write(data);
                return packed.ToArray();
            }

            // The checkpoint a save brought along, or null if it has none that fits its record.
            static byte[] Brought(byte[] mark,string digest) => contents.TryGetValue(mark,out var packed) ? Unpack(packed,digest) : null;
            static byte[] Unpack(byte[] packed,string digest)
            {
                if (packed.Length==0) return null;
                try
                {
                    using var data=new MemoryStream();
                    using (var zip=new GZipStream(new MemoryStream(packed),CompressionMode.Decompress)) zip.CopyTo(data);
                    var content=data.ToArray();
                    return Convert.ToHexString(SHA256.HashData(content))==digest ? content : null;
                }
                catch (InvalidDataException) { return null; }
            }

            // Call with the folder claimed. Such a file has to stay for good.
            static void KeepNamed(string save,string root)
            {
                if (!named.TryGetValue(save,out var digest)) return;
                var ours=OwnFiles(root);
                if (ours.Remove(digest)) File.WriteAllLines(Path.Combine(root,Own),ours);
                named.TryRemove(new(save,digest));
            }

            // Put the simulation where this save left it. Returns why it could not, or null. A rebuilt mod
            // in a running world never rewinds, it only finishes a restore that is still waiting.
            internal static async Task<string> Pair(string save,byte[] mark,byte[] content,bool reopened)
            {
                if (mark!=null)
                {
                    // A live update can bring the checkpoint for a restore that is still waiting.
                    if (content!=null)
                        contents.AddOrUpdate(!reopened && waiting.TryGetValue(save,out var held) && held.Mark.AsSpan().SequenceEqual(mark) ? held.Mark : mark,content);
                    string known=null;
                    try { known=JsonSerializer.Deserialize<Map>(mark)?.Digest; }
                    catch (JsonException) { } // Restore reports it.
                    if (known!=null && (content==null || Unpack(content,known)==null)) named[save]=known;
                }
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

            // Keep the later moment, in case it was wanted after all. It takes the place of the one before.
            static void SetAside(string root,byte[] later,string opened)
            {
                var path=Path.Combine(root,Aside);
                try
                {
                    File.WriteAllBytes(path,later);
                    ClearOwn(root,OwnFiles(root),opened,Named(path)?.Digest);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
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
                    Require(map.Digest==null || Name(map.Digest),"This save's villager records are unreadable.");
                    if (map.Digest!=null && !Directory.Exists(root))
                    {
                        Require(Brought(wanted.Mark,map.Digest)!=null,"The villager records for this save are missing.");
                        Directory.CreateDirectory(root);
                    }
                    // A call from an older build of the mod may still be finishing. Read only once nobody can write.
                    using var claim=Directory.Exists(root)
                        ? new FileStream(Path.Combine(root,"writer.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None) : null;
                    var now=File.Exists(pointer) ? File.ReadAllBytes(pointer) : null;
                    if (claim!=null)
                    {
                        if (Named(pointer)?.Carried!=true) File.Delete(Path.Combine(root,Own));
                        KeepNamed(save,root);
                    }
                    if (map.Digest!=null)
                    {
                        var generation=Path.Combine(root,map.Digest+".sim");
                        bool found=File.Exists(generation);
                        if (!found || HashFile(generation)!=map.Digest)
                        {
                            var content=Brought(wanted.Mark,map.Digest);
                            Require(content!=null,"The villager records for this save are "+(found ? "damaged." : "missing."));
                            var part=Path.Combine(root,Guid.NewGuid().ToString("N")+".part");
                            try
                            {
                                if (!found) Claim(root,OwnFiles(root),map.Digest);
                                File.WriteAllBytes(part,content);
                                File.Move(part,generation,true);
                            }
                            finally { Remove(part); }
                        }
                    }
                    bool lost=now==null && Lost(root);
                    if (now==null ? map.Digest!=null || lost : !now.AsSpan().SequenceEqual(wanted.Mark))
                    {
                        await Drop().ConfigureAwait(false);
                        var temp=Path.Combine(root,Guid.NewGuid().ToString("N")+".mark.json");
                        try
                        {
                            File.WriteAllBytes(temp,wanted.Mark);
                            await Publish(temp,pointer,cancel).ConfigureAwait(false);
                            if (map.Digest!=null) Confirm(root);
                            if (now!=null) SetAside(root,now,map.Digest);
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
