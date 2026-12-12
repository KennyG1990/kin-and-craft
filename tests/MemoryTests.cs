using System.Text.Json;
using VillageSample;

internal static class MemoryTests
{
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
        await Reject(miller with { Work = ["I ground flax."] }, "conflicting order ID");
        var replay = await Compile(miller);
        require(Text(replay) == Text(first), "idempotent reopen after conflict");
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
    }
}
