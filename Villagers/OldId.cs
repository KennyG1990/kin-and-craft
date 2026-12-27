using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace VillageSample
{
    // #707. Up to 0.3.0-rc.6 this mod had another ID. A world of that time is read as if it had always been this one: nobody has to do anything,
    // and nothing is written before the game saves the world itself. The kinds of people and animals are in config/remapentities.json.
    internal static class OldId
    {
        internal const string Was=OldNames.Was, Is=OldNames.Is;

        // Before the game gives numbers to the blocks of its mods.
        internal static void Read(ICoreServerAPI api)
        {
            if (api.WorldManager.SaveGame is not { } save) return;
            int kinds=0, records=0;
            foreach (string list in new[] {"BlockIDs","ItemIDs"})
            {
                if (save.GetData(list) is not { Length: >0 } raw || !OldNames.In(raw)) continue;
                var names=SerializerUtil.Deserialize<Dictionary<int,string>>(raw);
                kinds+=names.Values.Count(n=>n.StartsWith(Was+":",StringComparison.Ordinal));
                save.StoreData(list,SerializerUtil.Serialize(OldNames.Renamed(names)));
            }
            foreach (string what in OldNames.Records(save.GetData(Was+":villages") is { Length: >0 } n ? SerializerUtil.Deserialize<int>(n) : 1))
            {
                if (save.GetData(Was+":"+what) is not { Length: >0 } old) continue;
                if (save.GetData(Is+":"+what)==null) { save.StoreData(Is+":"+what,OldNames.Renamed(old)); records++; }
                save.StoreData(Was+":"+what,Array.Empty<byte>()); // There is no way to take it out, and twice it would only fill the save.
            }
            if (kinds+records>0) api.Logger.Notification("Village: this world is from the time when Kin & Craft was called {0}. {1} kinds of blocks and items and {2} records have their new name now.",Was,kinds,records);
        }

        // The simulation has its files beside the saves.
        internal static string Folder(ICoreServerAPI api)
        {
            string all=Path.Combine(GamePaths.DataPath,"ModData"), old=Path.Combine(all,Was), now=Path.Combine(all,Is);
            try
            {
                if (OldNames.Bring(old,now) is > 0 and var worlds) api.Logger.Notification("Village: the files of the simulation of {0} worlds were copied from {1} to {2}. This version does not use the old folder.",worlds,old,now);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                api.Logger.Warning("The files of the simulation could not be copied from {0}, so it starts from what the save keeps of it. {1}",old,e.Message);
            }
            return api.GetOrCreateDataPath("ModData/"+Is);
        }

        // Somebody who comes out of the save, or out of the copy that their village has of them.
        internal static void Mend(Entity who)
        {
            if (who.Code?.Domain==Was) who.Code=new AssetLocation(Is,who.Code.Path);
            Mend(who.WatchedAttributes);
            Mend(who.Attributes);
        }
        internal static void Mend(ITreeAttribute tree)
        {
            if (tree==null) return;
            foreach (var (key,value) in tree.ToArray())
                if (value is ITreeAttribute inner) Mend(inner);
                else if (value is StringAttribute { value: { } text } && text.Contains(Was,StringComparison.Ordinal)) tree.SetString(key,OldNames.Renamed(text));
        }

        // Both at once would mean everybody twice. Then the old one goes on alone, and this one waits.
        internal static bool Twice(ICoreAPI api)
        {
            if (!api.ModLoader.IsModEnabled(Was)) return false;
            api.Logger.Error("Kin & Craft does not start, because its older version is still here. Take the file {0}_….zip out of the Mods folder. Your world and everybody in it stay.",Was);
            return true;
        }
    }

    public partial class Resident
    {
        public override void FromBytes(BinaryReader reader,bool isSync)
        {
            base.FromBytes(reader,isSync);
            if (!isSync) OldId.Mend(this);
        }
    }
}
