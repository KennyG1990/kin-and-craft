using System;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #254. What the owner of a world or server decides, in the file ModConfig/villagers.json. It is written at the first start.
    internal sealed class Settings
    {
        const string File="villagers.json";
        // Without this no villager decides or does anything, and nobody can found a village. What is there stays.
        public bool Enabled { get; set; }=true;

        // Who can found the village: "admins", who have the privilege controlserver, or "everyone".
        public string Founders { get; set; }="admins";
        // Whether people come to a village by themselves and look for a home.
        public bool Newcomers { get; set; }=true;
        // How many small camps the world gets by itself, which grow into villages. With 0 people only come to be hired.
        public int Villages { get; set; }=2;
        // How many villages this world can have.
        public int MostVillages { get; set; }=8;
        // How many villagers there can be in all villages together, with those who wait to be hired. Nobody more comes by themselves.
        public int MostVillagers { get; set; }=20;
        // Whether they bring all that their first houses take. Without it they build those from the land, too, where enough trees stand. (#682)
        public bool BringHouses { get; set; }
        // How many people one village gets that began by itself. With more than twelve it only grows while there is food for all of them. (#529)
        public int MostTogether { get; set; }=24;
        // Whether villagers who live together become couples and have children.
        public bool Children { get; set; }=true;
        // How many days of the world it takes until a child is born, and until it has grown up. With 0 each takes a season.
        public double DaysToBirth { get; set; }
        public double DaysToGrowUp { get; set; }
        // Whether the chests, beds and houses of villages that began by themselves are safe from players.
        public bool CampsAreSafe { get; set; }=true;

        // Whether the chests of a village that a player founded open only for players whose rank allows it. (#548)
        public bool ChestsNeedRank { get; set; }=true;

        // #697. How the fishponds of this world live.
        public PondSettings Fishponds { get; set; }=new();

        // #558. Which of the mods that work with the villagers are switched on. They are all written down here once they have been installed.
        public System.Collections.Generic.Dictionary<string,bool> Mods { get; set; }=new();

        internal static bool MayFound(IPlayer who) => string.Equals(Now.Founders,"everyone",StringComparison.OrdinalIgnoreCase) || who.HasPrivilege(Privilege.controlserver);

        internal static Settings Now { get; private set; }=new();
        internal static void Load(ICoreServerAPI api)
        {
            Now=new(); unread=false;
            try
            {
                Now=api.LoadModConfig<Settings>(File) ?? new();
                Now.Mods??=new(); Now.Fishponds??=new();
            }
            // A typing mistake in it is no reason to lose the file or to stop the server.
            catch (Exception e) { api.Logger.Error("The settings in ModConfig/{0} cannot be read, so the villagers rest until they can. {1}",File,e.Message); Now.Enabled=false; unread=true; return; }
            // So that new settings are in it too. A folder that cannot be written changes nothing for the village.
            Keep(api);
        }
        static bool unread;
        internal static bool Keep(ICoreServerAPI api)
        {
            if (unread) { api.Logger.Warning("ModConfig/{0} has a mistake in it, so nothing is written there.",File); return false; }
            try { api.StoreModConfig(Now,File); return true; }
            catch (Exception e) { api.Logger.Warning("ModConfig/{0} cannot be written: {1}",File,e.Message); return false; }
        }

        // One thing in the file as it is by now. What an admin has written there since the start stays, and counts from the next start as well.
        internal static bool Change(ICoreServerAPI api,Action<Settings> what)
        {
            try
            {
                var file=api.LoadModConfig<Settings>(File) ?? new(); file.Mods??=new();
                what(file);
                api.StoreModConfig(file,File);
                Now.Mods=file.Mods;
                return true;
            }
            catch (Exception e) { api.Logger.Warning("ModConfig/{0} cannot be read or written, so nothing is changed there: {1}",File,e.Message); return false; }
        }

        // The worlds where villagers live. A trial names its own world, and then no other one is touched.
        internal static bool Here(ISaveGame game) => game!=null && Now.Enabled &&
            (Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD") is not { } trial || game.WorldName==trial && trial.StartsWith("vs-live-test-",StringComparison.Ordinal));
    }
}
