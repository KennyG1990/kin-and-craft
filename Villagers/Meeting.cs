using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #172. What somebody shows of themselves when you walk up and click on them.
    public partial class Resident
    {
        public override void OnInteract(EntityAgent byEntity, ItemSlot slot, Vec3d hitPosition, EnumInteractMode mode)
        {
            base.OnInteract(byEntity, slot, hitPosition, mode);
            if (mode == EnumInteractMode.Interact && Alive && Api is Vintagestory.API.Client.ICoreClientAPI client &&
                ReferenceEquals(byEntity, client.World.Player?.Entity))
            {
                if (Helpless) client.TriggerIngameError(this, "baby", ((Child)this).Needs.Lacks.FirstOrDefault() is { } lacks ? Lang.Get("villagersample:baby-" + lacks, GetName()) : Lang.Get("villagersample:baby", GetName()));
                else client.ModLoader.GetModSystem<Village>()?.Open(this);
            }
        }

        // #286. What somebody says who has read the hiring board, until they live here.
        internal string Applies() => Read("notice") is not { Length: > 0 } read || Read("home") != "" ? null : read.Split(',') is var wanted && string.Join(", ",
            wanted.Take(1).Where(d => d != "").Select(Duties.Role).Concat(wanted.Skip(1).Where(t => t != "").Select(t => Lang.Get("villagersample:trait-" + t)).Select(t => char.ToLower(t[0]) + t[1..]))) is { Length: > 0 } like ?
            Lang.Get("villagersample:board-applies", like) : Lang.Get("villagersample:board-applies-any");
        internal string Greeting() => Lang.Get("villagersample:greet-" + (Nature.Greet > 1 ? "friendly" : Nature.Greet < 1 ? "gruff" : "plain"));

        internal VillagerPage Page()
        {
            var known = Capture();
            return new VillagerPage(GetName(), Read("trade"), Read("activity"), Read("story"), Read("opinion"), Read("home"), Read("workplace"),
                Nature.Traits.Select(t => (Lang.Get("villagersample:trait-" + t.Code), Lang.Get("villagersample:trait-" + t.Code + "-text"), Lang.Get("villagersample:trait-" + t.Code + "-me"))).ToArray(),
                Rest, (known?.Work ?? Array.Empty<string>()).Select((text, i) => (text, known.Facts?[i]?.Hour)).ToArray(), Able(), Lang.Get("villagersample:trait-faith-" + Sheet.Faith + "-me"), Membership.Say(Read("goal")), Read("family"),
                this is Child child ? child.Mood() : string.Join(" ", new[] { Duties.Training(Read("trade")) is { } duty && Read("job") is "" or "done" && Tired(duty) ? Lang.Get("villagersample:worn") : "",
                    Read("duty") is { Length: > 0 } duties ? Lang.Get("villagersample:duty-" + duties) : "",
                    Read("hungry") is { Length: > 0 } hungry ? Lang.Get("villagersample:hungry-" + hungry) : "" }.Where(s => s != "")));
        }

        // #461. What a child lacks, or that it is happy.
        internal string Mood() => ((Child)this).Needs.Lacks is { Length: > 0 } lacks ? string.Join(" ", lacks.Select(l => Lang.Get("villagersample:needs-" + l))) : Lang.Get("villagersample:needs-happy");

        // #280. What they say about their character sheet. They name the best and the worst of it, and not a whole list.
        string Able()
        {
            static string Say(string key, params object[] with) => Lang.Get("villagersample:able-" + key, with);
            var sheet = Sheet;
            string Names(int gift) => string.Join(Say("and"), sheet.Gifts.Where(g => g.Value == gift).Select(g => Lang.Get("villagersample:field-" + g.Key).ToLowerInvariant()));
            int best = sheet.Gifts.Values.DefaultIfEmpty(VillageSample.Sheet.Average).Max(), worst = VillageSample.Sheet.Never;
            var lines = new System.Collections.Generic.List<string> { Lang.Get("villagersample:trait-hand-" + VillageSample.Sheet.Hands[sheet.Hand] + "-me") };
            if (best >= VillageSample.Sheet.Good) lines.Add(Say(best == VillageSample.Sheet.Born ? "born" : "good", Names(best)));
            if (Names(worst) is { Length: > 0 } never) lines.Add(Say("never", never));
            if (sheet.Likes != null && sheet.Hates != null) lines.Add(Say("likes", Lang.Get("villagersample:field-" + sheet.Likes).ToLowerInvariant(), Lang.Get("villagersample:field-" + sheet.Hates).ToLowerInvariant()));
            return string.Join(" ", lines);
        }

        // Every player gets to see what a villager carries along, so it never holds the id of a player. A player can
        // tell that this mark is their own. Nobody can read an id from it.
        internal static string Mark(string player, string identity) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity + "/" + player)), 0, 8);

        // The game takes away how somebody looks as soon as they are out of sight.
        internal bool Drawable => Alive && Properties?.Client?.Renderer != null;

        // The village keeps these. The window of a player only sees what the villager carries along.
        internal void Settled(string village, string patron, string home, string workplace)
        {
            Write("village", village);
            Write("patron", patron == null ? "" : Mark(patron, Read("identity")));
            Write("home", home);
            Write("workplace", workplace);
        }
    }
}
