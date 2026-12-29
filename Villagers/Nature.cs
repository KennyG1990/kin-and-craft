using System;
using System.Globalization;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VillageSample
{
    // #170. What somebody is like, and how that shows in walking, working, sleeping and greeting.
    public partial class Resident
    {
        static TraitList traitList;
        Character nature;
        string natureOf;

        TraitList KnownTraits() => Traits(Api);
        internal static TraitList Traits(ICoreAPI api)
        {
            if (traitList != null) return traitList;
            try { return traitList = TraitList.Read(api.Assets.TryGet(new AssetLocation("kinandcraft:config/villagertraits.json")).ToText()); }
            catch (Exception ex)
            {
                api.Logger.Error("Villagers have no traits. Check villagertraits.json: {0}", ex.Message);
                return traitList = TraitList.Read("""{"traits":[]}""");
            }
        }

        internal Character Nature
        {
            get
            {
                var saved = Read("traits");
                if (nature == null || natureOf != saved) nature = KnownTraits().Of(natureOf = saved);
                return nature;
            }
        }

        // Drawn once, also for somebody who arrived before there were traits.
        void DrawTraits()
        {
            if (Api.Side != EnumAppSide.Server || Read("identity") == "" || WatchedAttributes.HasAttribute(Key + "traits")) return;
            Write("traits", KnownTraits().Choose(Read("identity")));
        }

        // #280. The same for the character sheet, as soon as they have a trade.
        Sheet sheet;
        string sheetOf;
        internal Sheet Sheet
        {
            get
            {
                var saved = Read("sheet");
                if (sheet == null || sheetOf != saved) sheet = Sheet.Of(sheetOf = saved) ?? Sheet.Draw(Read("identity"), Duties.Training(Read("trade")));
                return sheet;
            }
        }
        void DrawSheet()
        {
            if (Api.Side != EnumAppSide.Server || Read("identity") == "" || Read("trade") == "" || Sheet.Of(Read("sheet")) != null) return;
            Write("sheet", Sheet.Draw(Read("identity"), Duties.Training(Read("trade"))).Save());
        }

        // Their own trade, or what they help with on the side.
        double Skill() => OpenOrder is { Aside: true } side ? Sheet.Help(side.Helps ? "building" : side.Gathers ? "farming" : side.Makes != null || side.Stage == "split" ? "wood" : null) :
            Sheet.Trade(Sheet.Field(Read("job")));

        public override void OnEntityLoaded()
        {
            base.OnEntityLoaded();
            Practised();
            DrawTraits();
            DrawSheet();
            if (Api is Vintagestory.API.Server.ICoreServerAPI server) server.Event.EnqueueMainThreadTask(() => { if (Alive && Villages.Of(server) is { } villages) foreach (var village in villages.Founded.ToArray()) village.OnlyOne(this); },"village-only-one");
            if (Api.Side != EnumAppSide.Server || Read("name") == "") return;
            Attributes.SetBool(Key + "named", true); // They keep the name from before #164.
            OwnName();
        }

        internal Rest Rest => SetHours && World.Calendar.TotalHours < Relieved ? OwnHours.At(OwnHours.Bedtime + Watch.Late) : OwnHours;
        // #546. The day that somebody painted for them, or nothing.
        string painted; Timetable timetable;
        internal Timetable Day
        {
            get
            {
                string text = WatchedAttributes.GetString(Key + "timetable", "");
                if (text != painted) (painted, timetable) = (text, Timetable.Read(text));
                return timetable;
            }
        }
        // Whether whoever manages the village has decided when they sleep. Then they do not take turns by themselves.
        internal bool SetHours => Day != null || Read("bedtime") != "";
        internal TimeFor Now => Day?.At(World.Calendar.TotalHours, World.Calendar.HoursPerDay) ?? TimeFor.Anything;
        internal Rest OwnHours => Day is { } set ? set.Rest : Nature.Rest(Read("identity")) is var own &&
            double.TryParse(Read("bedtime"), NumberStyles.Float, CultureInfo.InvariantCulture, out var chosen) ? own.At(chosen) :
            Read("watch") == "night" ? own.At(own.Bedtime + Watch.Late) : own;
        float Stride => (float)(.035 * Nature.Walk * Hunger.Pace(Fed) * (Weary ? .85 : 1));

        // Walking has its own speed, sleep takes as long as it takes, and hot metal waits for nobody.
        float Pace(Execution a)
        {
            if (a.Returning || a.Intent.Target == "bed" || a.Intent.Offer.Verb is "walk" or "rest" or "shape") return 1;
            double awake = double.TryParse(Read("bedLeft"), NumberStyles.Float, CultureInfo.InvariantCulture, out var left) ?
                World.Calendar.TotalHours - left : -1;
            return (float)(Nature.Work(awake) * Skill());
        }

        internal string TraitNames() => string.Join(" · ", Nature.Traits.Select(t => Lang.Get("kinandcraft:trait-" + t.Code)));
    }
}
