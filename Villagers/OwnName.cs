using System;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace VillageSample
{
    public partial class Resident
    {
        const string NamesGiven = "villagersample:names";

        // Once, on arrival. Names of people who are far away or dead are not given again either.
        void OwnName()
        {
            var save = ((ICoreServerAPI)Api).WorldManager.SaveGame;
            var given = Given(save) ?? (save.IsNew ? Array.Empty<string>() : FirstNames());
            string name = Read("name");
            if (!Attributes.GetBool(Key + "named"))
            {
                var list = Api.Assets.Get(new AssetLocation("villagersample", "config/villagernames.json")).ToObject<string[]>();
                name = Names.Choose(name, list, given.Concat(((ICoreServerAPI)Api).World.LoadedEntities.Values.OfType<Resident>()
                    .Where(r => !ReferenceEquals(r, this)).Select(r => r.GetName())).ToArray(), Read("identity"));
                Write("name", name);
                Attributes.SetBool(Key + "named", true);
            }
            if (!given.Contains(name) || save.GetData(NamesGiven) == null) save.StoreData(NamesGiven, JsonSerializer.SerializeToUtf8Bytes(given.Append(name).Distinct()));
        }

        // Whoever goes away for good leaves the name to somebody else.
        internal void Unname()
        {
            var save = ((ICoreServerAPI)Api).WorldManager.SaveGame;
            if (Given(save) is { } given) save.StoreData(NamesGiven, JsonSerializer.SerializeToUtf8Bytes(given.Where(n => n != Read("name"))));
        }

        // In a save from before #164 everybody has the name of their kind. Not all of them are loaded, so nobody new gets one.
        string[] FirstNames() => Api.World.EntityTypes.Where(t => t.Code.Domain == Code.Domain && t.Code.Path.StartsWith("resident-", StringComparison.Ordinal))
            .Select(t => t.Code.Path.Substring("resident-".Length)).Select(n => char.ToUpperInvariant(n[0]) + n.Substring(1)).ToArray();

        static string[] Given(ISaveGame save)
        {
            try { return save.GetData(NamesGiven) is { } bytes ? JsonSerializer.Deserialize<string[]>(bytes) : null; }
            catch (JsonException) { return null; }
        }
    }
}
