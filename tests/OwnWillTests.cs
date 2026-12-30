using System.Text.Json;
using VillageSample;

// #892. A village that a player founded looks after itself, and what the player asks for comes first.
static class OwnWillTests
{
    internal static void Run(Action<bool, string> check)
    {
        string Id() => Guid.NewGuid().ToString("N");
        var village = Register.Found("w", "owner", "Oak", new Site(0, 4, 0, 0));
        Register Again(Register v) => JsonSerializer.Deserialize<Register>(JsonSerializer.Serialize(v));
        check(village.Runs == null && !JsonSerializer.Serialize(village).Contains("Runs"), "a new village has not begun with it, and its record is as before");
        check(Again(village).Runs == null && Again(village with { Runs = true }).Runs == true && Again(village with { Runs = false }).Runs == false, "it is kept whether they do, or whether the founder has switched it off");

        Building B(string id, bool asked = false, bool mends = false, string plan = "home") => new(id, plan, Id(), new(3, 4, 3, 0), 0, new()) { Asked = asked, Mends = mends };
        string Order(bool cold, params Building[] all) => string.Join(" ", Works.InOrder(all, () => cold).Select(b => b.Id));
        check(Order(false, B("a"), B("b", mends: true), B("c", asked: true)) == "c b a", "what a player asked for comes before a hole in the wall");
        check(Order(true, B("a"), B("b", asked: true, plan: "store")) == "b a", "and before a roof for somebody who has none");
        check(Order(false, B("a", asked: true), B("b", asked: true)) == "a b", "of two that a player asked for the first one comes first");
        var (one, two) = (Id(), Id());
        Building At(string id, bool asked) => new(id, "home", Id(), new(3, 4, 3, 0), 0, new()) { Asked = asked };
        var both = Again(village.Build(At(one, false)).Build(At(two, true)));
        check(both.Buildings.Single(b => b.Id == two).Asked && !both.Buildings.Single(b => b.Id == one).Asked && JsonSerializer.Serialize(both).Split("\"Asked\"").Length == 2, "the record says which one a player asked for, and nothing about the others");

        string Says(bool building, bool later, bool grows = false) => string.Join(" ", TalkReplies.For("Builder", true, true, _ => true, "builder", false, building, grows, later: later));
        check(Says(true, false) == "progress stophouse leave", "a builder with a house that somebody asked for builds that one");
        check(Says(true, true) == "house progress stophouse leave" && Says(true, true, true) == "house room progress stophouse leave", "with one that only the village wants they can be asked for another one");
        check(Says(false, true) == "house leave", "and without any it is as before");

        check(Arrivals.Leaves(new("a", "Ivo", "arborist", 0), 24 * 4, 24) && !Arrivals.Leaves(new("a", "Ivo", "arborist", 0, Moves: true), 24 * 4, 24), "who only moves into a house does not go away");
    }
}
