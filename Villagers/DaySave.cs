using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed partial class Society
    {
        internal sealed partial class Day
        {
            string slot;
            string Latest => Path.Combine(root,"latest.json");
            string Claim(DayIntent step) => Path.Combine(root,step.Token+".mill");
            static string Digest(string path)
            {
                using var file = File.OpenRead(path);
                return Convert.ToHexString(SHA256.HashData(file));
            }

            async Task Start(DayMark previous)
            {
                string contract = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(plan)));
                var manifest = Path.Combine(root,"day-v1.json");
                var settings = JsonSerializer.Serialize(new { version=1, world,
                    provides=new[] {"actorIds","opportunities","actionOutcomes","witnesses"},
                    enable=new[] {"identity","behavior","memory"} });
                slot = Path.Combine(root,Guid.NewGuid().ToString("N")+".sim");
                if (previous==null)
                {
                    Require(!File.Exists(Latest) && !File.Exists(manifest));
                    File.WriteAllText(manifest,settings);
                    Mark = new DayMark(Guid.NewGuid().ToString("N"),contract,0,0,null);
                }
                else
                {
                    Require(previous.Contract==contract && Guid.TryParseExact(previous.Context,"N",out _) &&
                        previous.Digest?.Length==64 && previous.Digest.All(Uri.IsHexDigit) &&
                        File.ReadAllText(manifest)==settings &&
                        JsonSerializer.Deserialize<DayMark>(File.ReadAllBytes(Latest))==previous);
                    File.Copy(Path.Combine(root,previous.Digest+".checkpoint"),slot);
                    Require(Digest(slot)==previous.Digest);
                    Mark=previous;
                }
                engine = new Society(manifest,slot,false,cancel.Token);
                var hello = await engine.Read();
                Require(hello.GetProperty("ready").GetBoolean() && hello.GetProperty("version").GetInt32()==1 &&
                    hello.GetProperty("world").GetString()==world);
                if (previous==null) await Configure();
                await Observe();
                // After a crash an armed but unsettled operation could already have
                // consumed its input. Neither a retry nor a refusal is safe.
                Require(!steps.Any(s=>s.Verb=="mill" && File.Exists(Claim(s))));
                if (previous==null) await Save();
            }

            async Task Save()
            {
                var receipt = await engine.Call("save",new {});
                Require(receipt.GetProperty("saved").GetBoolean());
                var next = Mark with { Digest=Digest(slot) };
                var snapshot = Path.Combine(root,next.Digest+".checkpoint");
                if (!File.Exists(snapshot)) File.Copy(slot,snapshot);
                Require(Digest(snapshot)==next.Digest);
                string temp = slot+".next";
                File.WriteAllBytes(temp,JsonSerializer.SerializeToUtf8Bytes(next));
                File.Move(temp,Latest,true);
                Mark = next;
            }
        }
    }
}
