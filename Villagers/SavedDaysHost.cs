using Vintagestory.API.Common;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        string DaysKey => Kept("days");
        SavedDays days;
        internal SavedDays Days
        {
            get => days??=SavedDays.Read(save.GetData(DaysKey));
            private set => save.StoreData(DaysKey,(days=value).Save());
        }

        // What somebody pressed on the page of the days: keepday with the 24 letters and the name behind them, dropday with a name, newday with a day or nothing.
        void DecideDays(IPlayer who,string what,string value)
        {
            Require(Read() is { } v && Manages(v,who),"Only whoever manages the village can change its days.");
            value??="";
            var next=what switch
            {
                "keepday" => value.Length>Timetable.Hours ? Days.Keep(value[Timetable.Hours..],value[..Timetable.Hours]) : null,
                "dropday" => Days.Drop(value),
                _ => Days.Welcome(value)
            };
            Require(next!=null,what=="keepday" ? $"Use a short name for the day: letters, digits and spaces, {SavedDays.Long} at most. A village keeps {SavedDays.Most} days." :
                what=="dropday" ? "There is no saved day with this name." : "This is not a day.");
            Days=next;
        }

        // Each second. Whoever is new gets the day that is meant for them, once. A child gets it with its trade. Guards share day and night among themselves until somebody paints their day.
        internal void WatchDays()
        {
            if (Read() is not { } v) return;
            foreach (var g in Members(v))
            {
                if (!g.Current(Hour) || g.AwaitingReceipt || Loaded(g.Terms.Person) is not { } who || who.Read("welcomed")!="" || Duties.Training(who.Read("trade"))==null) continue;
                who.Write("welcomed","yes");
                if (Days.New is { } day && who.Day==null && g.Terms.Duty!="guard") who.Write("timetable",day);
            }
        }
    }
}
