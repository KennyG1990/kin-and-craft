using VillageSample;

internal static class ActionTests
{
    internal static async Task Run(Action<bool, string> require)
    {
        string save = Guid.NewGuid().ToString("N"), actor = Guid.NewGuid().ToString("N");
        var mill = new Offer("mill", "station", 27, 0, new Effect("order", 100), new Effect("energy", -8));
        var rest = new Offer("rest", "here", 1, 0, new Effect("energy", 40));
        var walk = new Offer("walk", "station", 1, 2, new Effect("access", 100));
        Society.Actions Session(int energy) => new(save, actor, "one", new Need("energy", energy, 3),
            new Need("order", 0), new Need("access", 0));
        async Task Reject(Func<Task> attempt, string message)
        {
            try { await attempt(); }
            catch (InvalidOperationException) { require(true, message); return; }
            throw new Exception(message);
        }
        using var rested = Session(90);
        var path = await rested.Choose(walk, rest);
        require(path.Offer == walk, "native decision to travel");
        await Reject(() => rested.Choose(mill), "no competing work while walking");
        await Reject(() => rested.Settle(path with { Actor = "other" }, true, 1), "foreign receipt rejected");
        require(await rested.Settle(path, true, 7) == "completed", "confirmed movement");
        var work = await rested.Choose(rest, mill);
        require(work.Offer == mill, "work beats rest at high energy");
        await Reject(() => rested.Settle(work, true, 1), "premature work rejected");
        require(await rested.Settle(work, true, 27) == "completed", "completed order");
        await Reject(() => rested.Settle(work, true, 27), "no second effect");
        require(await rested.Choose(mill) == null, "fulfilled order stays idle");
        using var tired = Session(12);
        var recovery = await tired.Choose(mill, rest);
        require(recovery.Offer == rest, "same options change with fatigue");
        require(await tired.Settle(recovery, true, 40) == "completed", "recovered");
        var resume = await tired.Choose(mill, rest);
        require(resume.Offer == mill, "resumes after recovery");
        require(await tired.Settle(resume, false, 1) == "declined", "unavailable input declined");
        require(await tired.Choose() == null, "no offered work stays idle");
    }
}
