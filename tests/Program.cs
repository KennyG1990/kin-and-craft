using System.Net;
using System.Text.Json;
using VillageSample;

// No requests reach the network. Exercise the actual HttpClient headers at the handler.
static void Require(bool ok, string check)
{
    if (!ok) throw new Exception(check);
    Console.WriteLine("PASS " + check);
}

var wire = new Probe();
var input = JsonSerializer.SerializeToElement(new[] {
    new {role = "system", content = "Nell"}, new {role = "user", content = "What did you save?"}
});
int port = 4315;
using var p = new Player2(wire, () => port);
Require(await p.Ask(input) == null && wire.Calls.Count == 0, "no chat before heartbeat");
wire.Body = """{"client_version":"test"}""";
Require(await p.Heartbeat(0) && p.Ready && p.Heartbeats == 1, "healthy");
Require(await p.Heartbeat(59999) && wire.Calls.Count == 1, "no extra beat");
Require(await p.Heartbeat(60000) && wire.Calls.Count == 2, "60 second cadence");
wire.Body = """{"choices":[{"message":{"content":"I saved the seeds."}}]}""";
Require(await p.Ask(input) == "I saved the seeds.", "plain reply");
var calls = wire.Calls;
Require(calls.Select(c => c.method).SequenceEqual(new[] {"GET", "GET", "POST"}) &&
    calls.Take(2).All(c => c.url == "http://127.0.0.1:4315/v1/health") &&
    calls[2].url == "http://127.0.0.1:4315/v1/chat/completions", "health first on loopback");
using var json = JsonDocument.Parse(calls[2].body);
var format = json.RootElement.GetProperty("response_format");
Require(json.RootElement.GetProperty("temperature").GetDouble() == 0 &&
    format.GetProperty("type").GetString() == "json_schema" &&
    format.GetProperty("json_schema").GetProperty("name").GetString() == "spoken",
    "factual dialogue uses zero temperature and spoken schema");
await p.Ask(input, review: true);
using var check = JsonDocument.Parse(calls.Last().body);
var schema = check.RootElement.GetProperty("response_format").GetProperty("json_schema");
var properties = schema.GetProperty("schema").GetProperty("properties");
Require(schema.GetProperty("name").GetString() == "review" && schema.GetProperty("strict").GetBoolean() &&
    properties.GetProperty("supported").GetProperty("type").GetString() == "boolean" &&
    properties.GetProperty("quote").EnumerateObject().Single().Name == "type",
    "review schema supplies no quotation or verdict");
var messages = json.RootElement.GetProperty("messages");
Require(messages.GetArrayLength() == 2 && messages[0].GetProperty("content").GetString().EndsWith("Nell") &&
    messages[1].GetProperty("content").GetString() == "What did you save?", "only selected context and question");
foreach (var text in new[] { "/command", ".command", "<a>link</a>", "two\nlines", new string('a', 421), "" })
{
    wire.Body = JsonSerializer.Serialize(new {choices = new[] {new {message = new { content = text }}}});
    Require(!Player2.SafeLine(await p.Ask(input)), "reject unsafe or empty reply");
}
const string receipt = "I ground game:grain-spelt into game:flour-spelt.";
string LocalName(string key) => key switch {
    "item-grain-spelt" => "Spelt grain", "item-flour-spelt" => "Spelt flour",
    "item-grain-rye" => "Roggen", "item-flour-rye" => "Roggenmehl", _ => key
};
Require(Player2.DisplayLine(receipt, LocalName) == "I ground Spelt grain into Spelt flour.", "render game names");
Require(Player2.DisplayLine(receipt.Replace("spelt", "rye"), LocalName) == "I ground Roggen into Roggenmehl.",
    "render different grain with alternate translations");
Require(Player2.DisplayLine("I remember the seeds.", LocalName) == "I remember the seeds.", "plain speech unchanged");
Require(Player2.DisplayLine(receipt.Replace("spelt", "unlisted"), LocalName) == null &&
    Player2.DisplayLine("According to npc/123: grain.", LocalName) == null, "hide unknown item and actor identifiers");
Require(Player2.DisplayLine(receipt, _ => "<script>") == null &&
    Player2.DisplayLine(receipt, _ => new string('x', 300)) == null, "check translations and final size");
wire.Body = "bad";
Require(await p.Ask(input) == null, "malformed JSON");
port = 4321;
int before = calls.Count;
Require(await p.Ask(input) == null && calls.Count == before, "port change needs health");
Require(!await p.Heartbeat(120000) && !p.Ready, "reject invalid health");
wire.Body = """{"client_version":"test"}""";
wire.Code = HttpStatusCode.ServiceUnavailable;
Require(!await p.Heartbeat(180000) && !p.Ready, "offline");
wire.Code = HttpStatusCode.OK;
Require(await p.Heartbeat(240000) && calls.Last().url == "http://127.0.0.1:4321/v1/health", "recover on discovered port");
Require(calls.All(c => c.key == "01a26a99-9db0-7223-b598-94937aa87728"), "exact game ID on all " + calls.Count + " requests");
wire.Hold = true;
var waiting = p.Ask(input);
p.Dispose();
Require(await waiting.WaitAsync(TimeSpan.FromSeconds(2)) == null, "cancel on exit");
string[] names = ["Nell", "Nell Rose", "Nell", "Orín"];
foreach (var ordinary in new[] { "I saw Nell", ".Nell", "/tell Nell", "Nellish", "Nell is here", "Nell! hey", "Nell,\nhi", "Orin" })
    Require(!LocalAddress.Match(ordinary, names, out _, out _), "pass through " + ordinary.TrimEnd());
Require(LocalAddress.Match(" nell! ", names, out var bare, out var empty) && bare == "Nell" && empty == "", "local call");
Require(LocalAddress.Match("NELL ROSE: hello", names, out var both, out var line) && both == "Nell Rose" && line == "hello", "longest");
Require(LocalAddress.Match("Ori\u0301n, Where?", names, out _, out var where) && where == "Where?", "composed accents");
if (args.SequenceEqual(new[]{"damaged"})) await MemoryTests.Damaged(Require);
if (args.SequenceEqual(new[]{"routes"})) await SpecialistTests.Routes(Require);
if (args.SequenceEqual(new[]{"interrupted"})) await SpecialistTests.Interrupted(Require);
if (args.SequenceEqual(new[]{"nights"})) await SpecialistTests.Nights(Require);
if (args.SequenceEqual(new[]{"session"})) await SessionTests.Run(Require);
if (args.SequenceEqual(new[]{"pairing"})) await PairingTests.Run(Require);
if (args.SequenceEqual(new[]{"checkpoints"})) await CheckpointTests.Run(Require);
if (args.SequenceEqual(new[]{"timetable"})) { TimetableTests.Run(Require); return; }
if (args.SequenceEqual(new[]{"ranks"})) { RanksTests.Run(Require); StandingTests.Run(Require); VillagerPageTests.Run(Require); HerdTests.Run(Require); return; }
if (args.SequenceEqual(new[]{"pond"})) { PondTests.Run(Require); PondLifeTests.Run(Require); NettingTests.Run(Require); BayTests.Run(Require); return; }
if (args.SequenceEqual(new[]{"crafts"})) { CraftTests.Run(Require); WorksTests.Run(Require); OrderFirstTests.Run(Require); DrawGateTests.Run(Require); EstateTests.Run(Require); ZoneTests.Run(Require); LotsTests.Run(Require); LandViewTests.Run(Require); LandSaleTests.Run(Require); SortingTests.Run(Require); PatternTests.Run(Require); return; }
if (args.SequenceEqual(new[]{"lots"})) { LotsTests.Run(Require); ZoneTests.Run(Require); return; } // Also a part of crafts.
if (args.SequenceEqual(new[]{"mods"})) { ModInteractionsTests.Run(Require); GuildCommissionTests.Run(Require); return; }
if (args.SequenceEqual(new[]{"pastimes"})) { await PastimeTests.Run(Require); return; }
if (args.SequenceEqual(new[]{"wildlife"})) { await WildlifeTests.Run(Require); return; }
if (args.SequenceEqual(new[]{"enclaves"})) { await EnclaveTests.Run(Require); return; }
if (args.SequenceEqual(new[]{"family"})) { FamilyTests.Run(Require); PavingTests.Run(Require); HungerTests.Run(Require); await FamilyTests.Homes(Require); return; }
if (args.SequenceEqual(new[]{"ground"})) { GroundTests.Run(Require); CampStorageTests.Run(Require); return; } // Also a part of places, which takes much longer.
if (args.SequenceEqual(new[]{"places"})) { await TradePlacesTests.Run(Require); OldIdTests.Run(Require); TradeNeedsTests.Run(Require); BedAccessTests.Run(Require); ToolRefreshTests.Run(Require); DoorSpanTests.Run(Require); StationClearTests.Run(Require); PotteryTests.Run(Require); RoomFinderTests.Run(Require); DoorReachTests.Run(Require); GlassPartsTests.Run(Require); StepSettleTests.Run(Require); PenClearanceTests.Run(Require); CampStorageTests.Run(Require); FallenTests.Run(Require); WayMemoryTests.Run(Require); CampToolsTests.Run(Require); ModuleAssemblyTests.Run(Require); GlasshouseTests.Run(Require); HelpingTests.Run(Require); CraftTests.Run(Require); ClimbTests.Run(Require); SheetTests.Run(Require); FamilyTests.Run(Require); WorkshopTests.Run(Require); PlanTests.Run(Require,"Villagers/assets/kinandcraft/config/villagerplans"); StockTests.Run(Require,"Villagers/assets/kinandcraft/config/villagerstock.json"); WaysTests.Run(Require); ArrivalsTests.Run(Require); WatchTests.Run(Require); TimetableTests.Run(Require); HerdTests.Run(Require); GroundTests.Run(Require); WildsTests.Run(Require); VillageTitlesTests.Run(Require); HiringBoardTests.Run(Require,await File.ReadAllTextAsync("Villagers/assets/kinandcraft/config/villagertraits.json")); VillagerPageTests.Run(Require); NameTests.Run(Require,await File.ReadAllTextAsync("Villagers/assets/kinandcraft/config/villagernames.json")); TraitTests.Run(Require,await File.ReadAllTextAsync("Villagers/assets/kinandcraft/config/villagertraits.json")); }
// They think out hundreds of houses, which takes ten minutes and more.
if (args.SequenceEqual(new[]{"extensions"})) { SettlingTests.Run(Require); RoomExpansionTests.Run(Require); return; }
if (args.SequenceEqual(new[]{"furnish"})) { FurnishingTests.Run(Require); await FurnishingTests.Simulated(Require); HelpingTests.Run(Require); await HelpingTests.Simulated(Require); }
if (args.SequenceEqual(new[]{"errands"})) { ErrandTests.Run(Require); CraftTests.Run(Require); MineTests.Run(Require); MeatTests.Run(Require); BreadTests.Run(Require); CoalTests.Run(Require); HammeringTests.Run(Require); GlazingTests.Run(Require); VegetableTests.Run(Require); await ErrandTests.Simulated(Require); await ErrandTests.Split(Require); }
if (args.SequenceEqual(new[]{"busy"})) { await BusyTests.Run(Require); foreach (int energy in new[]{90,20,12}) await BusyTests.Disturbed(Require,energy); await BusyTests.Weary(Require); await BusyTests.Straight(Require); await BusyTests.Beds(Require); await BusyTests.Exhausted(Require); }
if (args.SequenceEqual(new[]{"lodger"})) await BusyTests.Nights(Require);
if (args.SequenceEqual(new[]{"ordernote"})) OrderNoteTests.Run(Require);
if (args.Length==3 && args[0]=="recovery") await RecoveryTests.Run(Require,args[1].TrimEnd('+'),args[1].EndsWith('+'),args[2]);
if (args.Length==2 && args[0]=="first") using (await SpecialistTests.Hire("cook",Guid.NewGuid().ToString("N"),90,args[1])) Require(true,"first call");
if (args.Length==2 && args[0]=="upgrade") await SessionTests.Upgrade(Require,args[1]);
if (args.Length==2 && args[0]=="bench") await VillageBench.Run(int.Parse(args[1]));
if (args.Length==2 && args[0]=="long") await LongTests.Grow(int.Parse(args[1]));
if (args.Length==2 && args[0]=="leave") await LongTests.Leave(args[1]);
if (args.SequenceEqual(new[]{"takeover"})) await LongTests.Takeover(Require);
if (args.SequenceEqual(new[]{"forgotten"})) foreach (var working in new[]{false,true}) await LongTests.Forgotten(Require,working);
if (args.SequenceEqual(new[]{"six"})) await SpecialistTests.Shared(Require);
if (args.Length==2 && args[0]=="overnight") await SpecialistTests.Run(Require,args[1]);
if (args.SequenceEqual(new[] { "simulation" })) await MemoryTests.Run(Require);
if (args.SequenceEqual(new[] { "actions" })) await ActionTests.Run(Require);
if (args.SequenceEqual(new[] { "orders" })) await OrderTests.Run(Require);
if (args.SequenceEqual(new[] { "agreements" })) await AgreementTests.Run(Require);
if (args.SequenceEqual(new[] { "day" })) await DayTests.Run(Require);
if (args.SequenceEqual(new[] { "life" })) await VillageLifeTests.Run(Require);

sealed class Probe : HttpMessageHandler
{
    public string Body;
    public bool Hold;
    public HttpStatusCode Code = HttpStatusCode.OK;
    public List<(string method, string url, string key, string body)> Calls = new();
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Calls.Add((request.Method.Method, request.RequestUri.AbsoluteUri,
            request.Headers.GetValues("player2-game-key").Single(),
            request.Content == null ? "" : await request.Content.ReadAsStringAsync(token)));
        if (Hold) await Task.Delay(Timeout.Infinite, token);
        return new HttpResponseMessage(Code) { Content = new StringContent(Body) };
    }
}
