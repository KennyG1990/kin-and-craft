using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace VillageTestSite
{
    public sealed partial class Site : ModSystem
    {
        static TextCommandResult Batch20PushSighting(ICoreServerAPI api)
        {
            var mem = ActiveMembership(api) ?? throw new InvalidOperationException("No active village found.");
            var memType = mem.GetType();
            var reg = memType.GetMethod("Read", AllFlags)?.Invoke(mem, null)
                ?? throw new InvalidOperationException("No village register found.");

            var resident = api.World.LoadedEntities.Values
                .Where(e => e.Alive && e.GetType().Name == "Resident")
                .OrderBy(e => e.GetName(), StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault()
                ?? throw new InvalidOperationException("No loaded resident found.");

            var centreObj = memType.GetProperty("Centre", AllFlags)?.GetValue(mem)
                ?? throw new InvalidOperationException("Village has no centre.");
            var centreType = centreObj.GetType();
            int cx = (int)centreType.GetProperty("X", AllFlags).GetValue(centreObj);
            int cy = (int)centreType.GetProperty("Y", AllFlags).GetValue(centreObj);
            int cz = (int)centreType.GetProperty("Z", AllFlags).GetValue(centreObj);
            int dim = (int)centreType.GetProperty("Dimension", AllFlags).GetValue(centreObj);

            api.ObjectCache["aetherkin.society.demand"] = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["aetherkin:resonanceprism-brass"] = 3,
                ["aetherkin:skyharness"] = 2
            };

            double now = api.World.Calendar?.TotalHours ?? 0.0;

            var apex = new TreeAttribute();
            apex.SetString("species", "sovereignwyrm");
            apex.SetString("entityCode", "aetherkin:sovereignwyrm");
            apex.SetBool("juvenile", false);
            apex.SetFloat("scale", 2.4f);
            apex.SetString("sizeTier", "Elder");
            apex.SetString("diet", "Aether Predator");
            apex.SetString("activity", "Circling Ridge");
            apex.SetDouble("distance", 38.0);
            apex.SetDouble("x", cx + 28.0);
            apex.SetDouble("y", cy + 16.0);
            apex.SetDouble("z", cz + 25.0);
            apex.SetInt("dimension", dim);
            apex.SetString("witnessName", resident.GetName() ?? "Arne");
            apex.SetDouble("hour", now);
            api.Event.PushEvent("aetherkin:village-sighting", apex);

            var juvenile = new TreeAttribute();
            juvenile.SetString("species", "canopystag");
            juvenile.SetString("entityCode", "aetherkin:canopystag");
            juvenile.SetBool("juvenile", true);
            juvenile.SetFloat("scale", 0.6f);
            juvenile.SetString("sizeTier", "Juvenile");
            juvenile.SetString("diet", "Wild Forage");
            juvenile.SetString("activity", "Grazing");
            juvenile.SetDouble("distance", 22.0);
            juvenile.SetDouble("x", cx - 15.0);
            juvenile.SetDouble("y", cy + 1.0);
            juvenile.SetDouble("z", cz + 16.0);
            juvenile.SetInt("dimension", dim);
            juvenile.SetString("witnessName", resident.GetName() ?? "Arne");
            juvenile.SetDouble("hour", now);
            api.Event.PushEvent("aetherkin:village-sighting", juvenile);

            var ledger = (Array)memType.GetMethod("GuildLedger", AllFlags)?.Invoke(mem, new[] { reg });
            int sightings = 0, commissions = 0;
            foreach (var entry in ledger)
            {
                string kind = (string)entry.GetType().GetProperty("Kind", AllFlags)?.GetValue(entry);
                if (kind == "sighting") sightings++;
                else if (kind == "commission") commissions++;
            }

            var targetKeep = memType.GetMethod("TargetKeep", AllFlags);
            int boostBrass = (int)targetKeep.Invoke(mem, new object[] { reg, "aetherkin:resonanceprism-brass", 2 });
            int boostSteel = (int)targetKeep.Invoke(mem, new object[] { reg, "fangforge:harpoonbolt-steel", 4 });
            int boostSnare = (int)targetKeep.Invoke(mem, new object[] { reg, "fangforge:snaretrap", 2 });

            int cacheSteel = 0;
            if (api.ObjectCache.TryGetValue("kinandcraft.guild.commissions", out var rawCache) &&
                rawCache is IDictionary<string, int> cacheMap &&
                cacheMap.TryGetValue("fangforge:harpoonbolt-steel", out int cs))
                cacheSteel = cs;

            var hostType = VillageAsm.GetType("VillageSample.GuildCommissionHost", true);
            string fangStatus = (string)hostType.GetMethod("StatusSummary", AllFlags)?.Invoke(null, new object[] { api }) ?? "";

            return TextCommandResult.Success("Batch20 " + JsonSerializer.Serialize(new
            {
                witness = resident.GetName(),
                sightings,
                commissions,
                cacheSteel,
                boostBrass,
                boostSteel,
                boostSnare,
                fangStatus
            }));
        }

        static TextCommandResult Batch20CheckResting(ICoreServerAPI api)
        {
            var mem = ActiveMembership(api) ?? throw new InvalidOperationException("No active village found.");
            var memType = mem.GetType();
            var reg = memType.GetMethod("Read", AllFlags)?.Invoke(mem, null)
                ?? throw new InvalidOperationException("No village register found.");

            var linkedType = VillageAsm.GetType("VillageSample.LinkedMods", true);
            var hostType = VillageAsm.GetType("VillageSample.GuildCommissionHost", true);
            var targetKeep = memType.GetMethod("TargetKeep", AllFlags);
            var ledgerMethod = memType.GetMethod("GuildLedger", AllFlags);
            var hear = linkedType.GetMethod("Hear", AllFlags);
            var decide = linkedType.GetMethod("Decide", AllFlags);
            var refresh = hostType.GetMethod("RefreshCache", AllFlags);

            int beforeCount = ((Array)ledgerMethod.Invoke(mem, new[] { reg })).Length;
            int activeBrass = (int)targetKeep.Invoke(mem, new object[] { reg, "aetherkin:resonanceprism-brass", 2 });
            int activeSteel = (int)targetKeep.Invoke(mem, new object[] { reg, "fangforge:harpoonbolt-steel", 4 });

            string prevOff = api.World.Config.GetString("villagersOff");
            try
            {
                api.World.Config.SetString("villagersOff", "aetherkin,fangforge");
                hear.Invoke(null, new object[] { api });
                refresh.Invoke(null, new object[] { api });

                int restBrass = (int)targetKeep.Invoke(mem, new object[] { reg, "aetherkin:resonanceprism-brass", 2 });
                int restSteel = (int)targetKeep.Invoke(mem, new object[] { reg, "fangforge:harpoonbolt-steel", 4 });

                int cacheWhileResting = api.ObjectCache.TryGetValue("kinandcraft.guild.commissions", out var rc) && rc is IDictionary<string, int> rm ? rm.Count : -1;

                var restedSighting = new TreeAttribute();
                restedSighting.SetString("species", "borealdragon");
                restedSighting.SetString("entityCode", "aetherkin:borealdragon");
                restedSighting.SetBool("juvenile", false);
                restedSighting.SetFloat("scale", 2.8f);
                restedSighting.SetString("sizeTier", "Colossal");
                restedSighting.SetDouble("distance", 30.0);
                restedSighting.SetDouble("hour", api.World.Calendar?.TotalHours ?? 0.0);
                api.Event.PushEvent("aetherkin:village-sighting", restedSighting);

                int duringCount = ((Array)ledgerMethod.Invoke(mem, new[] { reg })).Length;

                if (string.IsNullOrEmpty(prevOff)) api.World.Config.RemoveAttribute("villagersOff");
                else api.World.Config.SetString("villagersOff", prevOff);
                decide.Invoke(null, new object[] { api });
                refresh.Invoke(null, new object[] { api });

                int restoredBrass = (int)targetKeep.Invoke(mem, new object[] { reg, "aetherkin:resonanceprism-brass", 2 });
                int restoredSteel = (int)targetKeep.Invoke(mem, new object[] { reg, "fangforge:harpoonbolt-steel", 4 });
                int cacheAfterRestore = api.ObjectCache.TryGetValue("kinandcraft.guild.commissions", out var ac) && ac is IDictionary<string, int> am ? am.Count : -1;

                return TextCommandResult.Success("Batch20Rest " + JsonSerializer.Serialize(new
                {
                    activeBrass,
                    activeSteel,
                    restBrass,
                    restSteel,
                    cacheWhileResting,
                    ignoredWhileResting = duringCount == beforeCount,
                    restoredBrass,
                    restoredSteel,
                    cacheAfterRestore
                }));
            }
            catch
            {
                if (string.IsNullOrEmpty(prevOff)) api.World.Config.RemoveAttribute("villagersOff");
                else api.World.Config.SetString("villagersOff", prevOff);
                decide.Invoke(null, new object[] { api });
                refresh.Invoke(null, new object[] { api });
                throw;
            }
        }
    }
}
