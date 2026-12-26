using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace VillageTestSite
{
    // #467. The mod has no commands. A trial still gives an order in one line, so it brings a command of its own.
    static class Typed
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void Register(ICoreServerAPI api)
        {
            // An older version of the mod still has one.
            api.Event.SaveGameLoaded += () =>
            {
                if (api.ChatCommands.Get("villagepact") == null)
                    api.ChatCommands.Create("villagepact").RequiresPlayer().RequiresPrivilege(Privilege.chat).WithDescription("Used by the trials.")
                        .WithArgs(api.ChatCommands.Parsers.OptionalAll("action")).HandleWith(args => Run(api, (IServerPlayer)args.Caller.Player, ((string)args[0] ?? "").Trim()));
            };
        }

        static TextCommandResult Run(ICoreServerAPI api, IServerPlayer who, string text)
        {
            // The mod that runs now, also after the editor has built it again.
            var mod = api.ModLoader.Systems.Select(s => s.GetType()).First(t => t.Namespace == "VillageSample").Assembly;
            var kind = mod.GetType("VillageSample.Villages");
            var all = kind.GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType == typeof(ICoreServerAPI)).Invoke(null, new object[] { api });
            if (all == null) return TextCommandResult.Error("The mod rests in this world.");
            if (text == "camps") return Camps(api, who, mod, kind, all);
            var village = kind.GetMethod("For", All).Invoke(all, new object[] { who, text == "found" || text.StartsWith("found ", StringComparison.Ordinal) });
            return (TextCommandResult)village.GetType().GetMethod("Command", All).Invoke(village, new object[] { who, text });
        }

        // What an admin reads on the page of the village, in one line.
        static TextCommandResult Camps(ICoreServerAPI api, IServerPlayer who, Assembly mod, Type kind, object all)
        {
            if (!who.HasPrivilege(Privilege.controlserver)) return TextCommandResult.Error("Only an admin of this server can see where the camps are.");
            var ask = mod.GetType("VillageSample.AffairsAsk");
            var said = kind.GetMethod("Affairs", All).Invoke(all, new[] { who, Activator.CreateInstance(ask, null, null, null, 0) });
            object Of(object it, string name) => it.GetType().GetProperty(name, All).GetValue(it);
            var middle = api.World.DefaultSpawnPosition.AsBlockPos;
            // In the order in which they got their place, wherever the player stands.
            var wild = ((System.Collections.IEnumerable)Of(Of(all, "Wild"), "Places")).Cast<object>().Select(c => Of(c, "At")).Select(a => ((int)Of(a, "X"), (int)Of(a, "Z"))).ToList();
            var places = ((System.Collections.IEnumerable)Of(said, "Places")).Cast<object>().Select(p => (Of: p, Nr: wild.IndexOf(((int)Of(p, "X"), (int)Of(p, "Z"))))).Where(p => p.Nr >= 0).OrderBy(p => p.Nr).Select(p => p.Of)
                .Select(p => $"{(int)Of(p, "X") - middle.X}, {Of(p, "Y")}, {(int)Of(p, "Z") - middle.Z} ({(Of(p, "Name") is string name ? $"{name}, {Of(p, "People")} people" : "nobody has been there yet")})").ToArray();
            string note = (string)Of(said, "Note");
            if (note == "none") return TextCommandResult.Success("This server has no villages that begin by themselves. See Villages in ModConfig/villagers.json.");
            return TextCommandResult.Success((places.Length == 0 ? "No camp has a place yet." : "Camps: " + string.Join("; ", places) + ".") +
                (note == "searching" ? " Somebody still looks for a place for more." : note == "noplace" ? " There is no good place for more." : ""));
        }
    }
}
