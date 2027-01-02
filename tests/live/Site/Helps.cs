using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace VillageTestSite
{
    // This player helps to manage the closest village from now on, as if the people there had given them that rank.
    static class Helps
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        internal static TextCommandResult Give(ICoreServerAPI api, IServerPlayer who)
        {
            var mod = api.ModLoader.Systems.Select(s => s.GetType()).First(t => t.Namespace == "VillageSample").Assembly;
            var kind = mod.GetType("VillageSample.Villages");
            var all = kind.GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType == typeof(ICoreServerAPI)).Invoke(null, new object[] { api });
            var village = kind.GetMethod("For", All).Invoke(all, new object[] { who, false });
            if (village == null) return TextCommandResult.Error("Nobody lives here.");
            var book = village.GetType().GetMethods(All).First(m => m.Name == "Read" && m.GetParameters().Length == 0).Invoke(village, null);
            if (book == null) return TextCommandResult.Error("This village has no book yet.");
            var one = mod.GetType("VillageSample.Helper"); var helpers = Array.CreateInstance(one, 1);
            helpers.SetValue(one.GetConstructors(All).First(c => c.GetParameters().Length == 2).Invoke(new object[] { who.PlayerUID, who.PlayerName }), 0);
            village.GetType().GetMethods(All).First(m => m.Name == "Store" && m.GetParameters().Length == 2).Invoke(village, new[] { book, book.GetType().GetMethods(All).First(m => m.Name == "Helped").Invoke(book, new object[] { helpers }) });
            // Whoever asked before has made it remember the ranks of that moment.
            if (village.GetType().GetField("charter", All) is { } ranks) ranks.SetValue(village, Activator.CreateInstance(ranks.FieldType));
            return TextCommandResult.Success("Helps " + book.GetType().GetProperty("Name", All).GetValue(book) + ".");
        }
    }
}
