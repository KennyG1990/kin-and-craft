using System.Text.Json;
using VillageSample;

internal static class MemoryTests
{
    // Replay the actual immutable receipts into an isolated, offline projection.
    internal static async Task Recorded(Action<bool,string> require)
    {
        Environment.SetEnvironmentVariable("VILLAGE_SEMANTIC","0");
        string root=Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME");
        var w=JsonSerializer.Deserialize<Witness>(File.ReadAllText(Path.Combine(root,"recorded.json")));
        require(w.Name=="Bera" && w.Trade=="Smith" && w.Work.Length==2 && w.Facts.Length==2 &&
            w.Facts.All(x=>x.Product=="hammer-copper" && x.Duty=="smith") &&
            w.Facts[0].Ticket!=w.Facts[1].Ticket && w.Facts[0].Hour<w.Facts[1].Hour,"two physical receipts");
        Task<Packet> Query() => Society.Compile(w,"Who made a copper hammer?",4315,CancellationToken.None,
            (_,_)=>Task.FromResult("""{"choice":0,"line":"I don't know."}"""));
        var first=await Query();
        string text=first.Messages[1].GetProperty("content").GetString();
        require(text.Contains("copper hammer") && !text.Contains("flour") && !text.Contains(w.Identity) &&
            !w.Facts.Any(f=>text.Contains(f.Ticket)),"actual work retrieved without private receipt IDs");
        require(JsonElement.DeepEquals(first.Messages,(await Query()).Messages),"replay after reopening the database");
        var alias=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(w.Save)))[..24];
        string snapshot=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(
            Path.Combine(root,"worlds",alias,"world.sim")));
        require(snapshot.Split("\"subject\":\"hammer-copper\"").Length==3 &&
            snapshot.Contains("/work/1") && snapshot.Contains("/work/2") &&
            !snapshot.Contains("flour") && !snapshot.Contains("\"mill\""),"two stored smith events without fabricated milling metadata");
    }

    internal static async Task Run(Action<bool, string> require)
    {
        // New world every time. No semantic calls from this offline suite.
        Environment.SetEnvironmentVariable("VILLAGE_SEMANTIC", "0");
        string save = Guid.NewGuid().ToString("N");
        var miller = new Witness(save, Guid.NewGuid().ToString("N"), "Orin", "Miller",
            "I was hungry.", "Nell taught me about seeds.", "mill", "Resting",
            ["I ground rye into flour.", "I ground spelt into flour."]);
        var botanist = new Witness(save, Guid.NewGuid().ToString("N"), "Nell", "Botanist",
            "I saved seeds.", "Orin shares.", "garden", "Gardening", []);
        const string question = "Who ground rye?";
        Task<Packet> Compile(Witness who, string q = question) =>
            Society.Compile(who, q, 4315, CancellationToken.None,
                (_, _) => Task.FromResult("{\"choice\":0,\"line\":\"I don't know.\"}"));
        async Task Reject(Witness who, string check)
        {
            try { await Compile(who); }
            catch (InvalidDataException) { require(true, check); return; }
            throw new Exception("Accepted " + check);
        }
        await Reject(miller with { Identity = "" }, "missing identity");
        await Reject(miller with { Work = [""] }, "history gap");
        var home = Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME");
        try
        {
            Environment.SetEnvironmentVariable("VILLAGE_SOCIETY_HOME", null);
            await Reject(miller, "absent host blocks dialogue");
        }
        finally { Environment.SetEnvironmentVariable("VILLAGE_SOCIETY_HOME", home); }
        var first = await Compile(miller);
        string Text(Packet packet) => packet.Messages[1].GetProperty("content").GetString();
        try
        {
            Environment.SetEnvironmentVariable("VILLAGE_SEMANTIC", "1");
            var changedPort = await Society.Compile(miller, question, 4316, CancellationToken.None,
                (_, _) => Task.FromResult("{\"choice\":0,\"line\":\"I don't know.\"}"));
            require(changedPort.Vectors == 0 && Text(changedPort) == Text(first),
                "nonstandard desktop port keeps retrieval local");
        }
        finally { Environment.SetEnvironmentVariable("VILLAGE_SEMANTIC", "0"); }
        require(Text(first).Contains("I ground rye") && Text(await Compile(miller, "What is your current activity?")).Contains("Resting") &&
            !Text(first).Contains(save) && !Text(first).Contains(miller.Identity), "older witness memory and private host IDs");
        var other = await Compile(botanist);
        require(!Text(other).Contains("I ground") && !Text(other).Contains("hungry") &&
            Text(await Compile(botanist, "Who saved seeds?")).Contains("I saved seeds"), "Nell has no access to Orin's memories");
        var rewind = await Compile(miller with { Work = [], Activity = "Arriving" });
        require(!Text(rewind).Contains("I ground") && !Text(rewind).Contains("Resting"), "no future memory or obsolete activity");
        // #151. The opened world's own history replaces the other account. The two are never mixed.
        // Only what the villager may use. The question repeats the words that are being looked for.
        static string Said(Packet p) => JsonDocument.Parse(p.Messages[1].GetProperty("content").GetString()).RootElement.GetProperty("accounts").GetRawText();
        string flax = Said(await Compile(miller with { Work = ["I ground flax."] }, "Who ground flax, rye or spelt?"));
        require(flax.Contains("I ground flax") && !flax.Contains("rye") && !flax.Contains("spelt"), "a different history replaces the old account");
        var replay = await Compile(miller);
        require(Text(replay) == Text(first), "idempotent reopen after conflict");
        var smith=new Witness(save,Guid.NewGuid().ToString("N"),"Bera","Smith",
            "I learned metalwork.", "", "smith", "Resting",
            ["I delivered a copper hammer to the east store.", "I delivered a second copper hammer to the west store."],
            Facts:[new("smith","hammer-copper","smith/0/1/4/3","first",21),new("smith","hammer-copper","smith/0/5/4/3","second",30)]);
        string smithText=Text(await Compile(smith,"Who delivered a copper hammer?"));
        require(smithText.Contains("east store") && smithText.Contains("west store") &&
            !smithText.Contains("flour") && !smithText.Contains("mill") &&
            smithText==Text(await Compile(smith,"Who delivered a copper hammer?")),"two distinct smith deliveries on reopen");
        await Reject(smith with { Facts=[smith.Facts[0],smith.Facts[0]] },"duplicate work receipt");
        await Reject(smith with { Facts=[smith.Facts[0],smith.Facts[1] with { Site="mill/0/5/4/3" }] },"crossed station");
        string[] slots = ["haircolor", "face", "hair-base", "iris", "head"];
        string[] brown = ["liver", "face-fullmask", "hair-short-bangs", "iris-2", "head-innkeeper"];
        var covered = Appearance.Read(slots, brown, "1.22.7", true);
        require(covered.Hair == "My hair is dark brown." && covered.Preference.Contains("like my dark brown hair") &&
            covered.Outfit.Contains("face covering") && !covered.Outfit.Contains("innkeeper") &&
            covered.Features.Contains("blue-gray"), "covered hair, opinion, eyes and mask without inferred job");
        require(covered == Appearance.Read(slots.Reverse().ToArray(), brown.Reverse().ToArray(), "1.22.7", true),
            "slot ordering independent");
        require(Appearance.Read(["face","face"], ["a","b"], "1.22.7", true) == null &&
            Appearance.Read(slots, ["none"], "1.22.7", false) == null &&
            Appearance.Read(slots, brown, "other", false) == null, "invalid or unreviewed mapping");
        var unknown = Appearance.Read(slots, ["exotic", "none", "hair-19", "iris-500", "custom"], "1.22.7", true);
        require(unknown.Hair == null && unknown.Preference == null && unknown.Features == "" && unknown.Outfit == "",
            "unknown options supply no fact or opinion");
        var black = Appearance.Read(slots, ["eerieblack", "nothing", "hair-19", "iris-5", "head-tailor"], "1.22.7", false);
        require(black.Preference == null && black.Hair == "My hair is black." && black.Fingerprint != covered.Fingerprint,
            "appearance change invalidates the witness");
        var rehat = Appearance.Read(slots, ["liver", "face-fullmask", "hair-short-bangs", "iris-2", "head-tailor"], "1.22.7", true);
        require(covered.Outfit == rehat.Outfit && rehat != covered, "change under a shared label also invalidates pending reply");
        const string hair = "What color is your hair?";
        string options = Text(await Compile(botanist with { Looks = covered }, hair));
        require(options.Contains("dark brown") && !options.Contains("liver") && !options.Contains(covered.Fingerprint) &&
            !options.Contains(botanist.Identity), "speaker-scoped physical description in native compiler without raw keys");
        string later = Text(await Compile(botanist with { Looks = black }, hair));
        require(later.Contains("black") && !later.Contains("brown") &&
            !Text(await Compile(miller, hair)).Contains("dark brown"), "no stale garment or other speaker leakage");
        require(!Text(await Compile(botanist, hair)).Contains("My hair"), "temporary self facts do not persist");
        require(Text(await Compile(miller with { Looks = covered })).Contains("I ground rye"),
            "appearance does not displace witnessed work");
        var wire = new Probe { Body = """{"client_version":"test"}""" };
        using var client = new Player2(wire, () => 4315);
        await client.Heartbeat(0);
        wire.Body = """{"choices":[{"message":{"content":"I remember the rye."}}]}""";
        await client.Ask(replay.Messages);
        using var request = JsonDocument.Parse(wire.Calls.Last().body);
        require(JsonElement.DeepEquals(request.RootElement.GetProperty("messages"), replay.Messages),
            "exact compiler output at Player2 handler");
        require(other.Calls == 0 && other.Status == "unknown", "no account, no inference");
        async Task<Packet> Propose(string support)
        {
            int round = 0;
            return await Society.Compile(miller, question, 4315, CancellationToken.None, (messages, review) =>
            {
                if (review != (round == 1)) throw new Exception("Wrong response schema for this pass");
                if (++round == 1)
                {
                    require(JsonElement.DeepEquals(messages, replay.Messages), "native spoken prompt");
                    return Task.FromResult("""{"choice":1,"line":"I ground rye."}""");
                }
                require(messages[1].GetProperty("content").GetString().Contains("I ground rye"), "review uses selected account");
                return Task.FromResult(support);
            });
        }
        require((await Propose("""{"supported":false,"quote":""}""")).Status == "unknown", "reject unsupported proposal");
        require((await Propose("""{"supported":true,"quote":"This is a fabricated source."}""")).Status == "fallback",
            "never accept an invented quote");
        require((await Propose("""{"supported":true,"quote":"I ground rye into flour."}""")).Text == "I ground rye.",
            "reviewed line speaks from an exact source");
        string World(string id) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id)))[..24];
        var world = World(save);
        string db = Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"), "worlds", world, "world.sim");
        var original = File.ReadAllBytes(db);
        var otherSave = Guid.NewGuid().ToString("N");
        await Compile(botanist with { Save = otherSave });
        string second = World(otherSave);
        require(world != second, "world separation");
        try
        {
            File.Copy(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(db)), second, "world.sim"), db, true);
            await Reject(miller, "crossed world");
            File.WriteAllBytes(db, [1, 2, 3]);
            await Reject(miller, "corrupt checkpoint");
        }
        finally { File.WriteAllBytes(db, original); }
        require(Text(await Compile(miller)) == Text(first), "checkpoint restored");

        // #151. An older save is opened and the same villager does a different second job there.
        const string day = "Who ground rye, spelt or oats?";
        var older = miller with { Work = ["I ground rye into flour.", "I ground oats for the horses."] };
        string there = Said(await Compile(older, day));
        require(there.Contains("oats") && there.Contains("rye") && !there.Contains("spelt"), "an older save talks about its own work");
        require(Said(await Compile(older, day)) == there, "and keeps doing so");
        string newer = Said(await Compile(miller, day));
        require(newer.Contains("spelt") && !newer.Contains("oats"), "the newer save has its own memories back");
        require(!File.Exists(db + ".earlier"), "the replaced account is removed");
        require(Said(await Compile(older with { Work = ["I ground rye into flour."] }, day)) is var early &&
            early.Contains("rye") && !early.Contains("spelt") && !early.Contains("oats"), "nothing from a later moment is mentioned");
        // The same product, made for a different order at another place.
        WorkFact Fact(string site, string ticket) => new("mill", "flour-rye", "mill/0/" + site, ticket, 9);
        var facts = miller with { Work = ["I ground rye into flour."], Facts = [Fact("1/4/1", "one")] };
        await Compile(facts);
        require(Said(await Compile(facts with { Facts = [Fact("9/4/9", "two")] }, question)).Contains("rye"), "a different place for the same job is accepted");
        // Another villager in this world is unaffected, whichever save was open last.
        var saver = botanist with { Work = ["I saved the last oak seeds."] };
        string seeds = Said(await Compile(saver, "Who saved seeds?"));
        await Compile(older, day);
        await Compile(miller, day);
        require(Said(await Compile(saver, "Who saved seeds?")) == seeds && seeds.Contains("oak seeds"), "another villager keeps their memories");
        // The game ended after the settings were written and before the first memory was saved.
        File.Delete(db);
        require(Text(await Compile(miller)) == Text(first), "a missing memory file is written again");
        // A mod update gives a trade its first job, or words a life story differently.
        var smelter = new Witness(save, Guid.NewGuid().ToString("N"), "Rolf", "Smelter", "I grew up hungry. I prefer mill work.", "", "unassigned", "Resting", ["I carried the ore home."]);
        const string ore = "Who carried the ore home?";
        require(!(await Compile(smelter, ore)).Renewed && !(await Compile(smelter, ore)).Renewed, "nothing is told again without a reason");
        var trained = smelter with { Preference = "smelt" };
        var taught = await Compile(trained, ore);
        require(taught.Renewed && Said(taught).Contains("ore") && !(await Compile(trained, ore)).Renewed, "a trade that gains a job keeps its villagers talking");
        var reworded = trained with { Story = "I grew up hungry." };
        var told = await Compile(reworded, ore);
        require(told.Renewed && Said(told).Contains("ore") && !(await Compile(reworded, ore)).Renewed, "a life story that is worded differently does too");
        // The player stops a talk and starts another at once.
        for (int i = 0; i < 16; i++)
        {
            using var stop = new CancellationTokenSource(10 + i * 15);
            try { await Society.Compile(reworded, ore, 4315, stop.Token, (_, _) => Task.FromResult("{\"choice\":0,\"line\":\"I don't know.\"}")); }
            catch (OperationCanceledException) { }
            await Compile(reworded, ore);
        }
        require(true, "a stopped talk does not disturb the next one");
        // Memories that belong with other settings are never used, and never written over.
        string manifest = Path.Combine(Path.GetDirectoryName(db), "manifest.json"), settings = File.ReadAllText(manifest);
        File.WriteAllText(manifest, settings.Replace(world, second));
        await Reject(miller, "memories with other settings");
        File.WriteAllText(manifest, settings);
        // A refusal that starting again cannot fix is still an error, and the stored memories stay.
        var kept = File.ReadAllBytes(db);
        await Reject(miller with { Work = ["I ground rye into flour.", new string('x', 1 << 20)] }, "an impossible memory");
        require(File.ReadAllBytes(db).AsSpan().SequenceEqual(kept) && !File.Exists(db + ".earlier"),
            "a refused memory changes nothing");
    }
}
