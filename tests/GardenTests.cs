using VillageSample;

internal static class GardenTests
{
    internal static async Task Run(Action<bool, string> check)
    {
        string Id() => Guid.NewGuid().ToString("N");
        var save = Id();
        var identity = Id();
        var site = "0-512066-4-512006";

        // 1. Walk -> Plant with stale receipt rejection and zero-cost decline before successful plant
        using (var sim = new Society.Actions(save, identity, "garden-plant-" + Id(),
            new Need("access", 0), new Need("energy", 90, 3), new Need("order", 0),
            new Need("satiety", 50, 2), new Need("materials", 0)))
        {
            var walk = await sim.Choose(new Offer("walk", site, 1, 1, new Effect("access", 100)));
            check(walk.Offer.Verb == "walk", "garden chose walk to nursery");
            check(await sim.Settle(walk, true, 6) == "completed", "garden walk settled");
            try
            {
                await sim.Settle(walk, true, 6);
                throw new Exception("stale garden walk receipt accepted");
            }
            catch (InvalidOperationException)
            {
                check(true, "rejected stale garden walk receipt");
            }

            var declined = await sim.Choose(new Offer("plant", site, 4, 0, new Effect("order", 100)));
            check(declined.Offer.Verb == "plant", "garden chose plant at nursery");
            check(await sim.Settle(declined, false, 4) == "declined", "garden declined changed stock");

            var plant = await sim.Choose(new Offer("plant", site, 4, 0, new Effect("order", 100)));
            check(plant.Offer.Verb == "plant" && plant.Token != declined.Token, "fresh plant token after decline");
            check(await sim.Settle(plant, true, 4) == "completed", "garden plant completed");
        }

        // 2. Return visits: Walk -> Inspect (missing declined, plus living seed / sprouted / mature survival stages)
        using (var missing = new Society.Actions(save, identity, "garden-lost-" + Id(),
            new Need("access", 0), new Need("energy", 90, 3), new Need("order", 0),
            new Need("satiety", 50, 2), new Need("materials", 0)))
        {
            var walk = await missing.Choose(new Offer("walk", site, 1, 1, new Effect("access", 100)));
            check(walk.Offer.Verb == "walk" && await missing.Settle(walk, true, 5) == "completed", "lost inspect walk");
            var inspect = await missing.Choose(new Offer("inspect", site, 2, 0, new Effect("order", 100)));
            check(inspect.Offer.Verb == "inspect", "chose seedling inspect");
            check(await missing.Settle(inspect, false, 2) == "declined", "missing seedling check declined");
        }

        foreach (var stage in new[] { "seed", "sprouted", "mature" })
        {
            using var visit = new Society.Actions(save, identity, $"garden-{stage}-" + Id(),
                new Need("access", 0), new Need("energy", 90, 3), new Need("order", 0),
                new Need("satiety", 50, 2), new Need("materials", 0));
            var walk = await visit.Choose(new Offer("walk", site, 1, 1, new Effect("access", 100)));
            check(walk.Offer.Verb == "walk" && await visit.Settle(walk, true, 5) == "completed", $"walk for {stage}");
            var inspect = await visit.Choose(new Offer("inspect", site, 2, 0, new Effect("order", 100)));
            check(inspect.Offer.Verb == "inspect" && await visit.Settle(inspect, true, 2) == "completed",
                $"completed survival inspect for {stage}");
        }
    }
}
