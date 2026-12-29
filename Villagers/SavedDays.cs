using System;
using System.Linq;
using System.Text.Json;

namespace VillageSample
{
    // #546. A day that whoever manages a village has saved under a name.
    internal sealed record NamedDay(string Name,string Day);

    // All of them in one village, and the day that somebody new gets. Without one they live as they like.
    internal sealed record SavedDays(NamedDay[] Own=null,string New=null)
    {
        internal const int Most=6, Long=16; // So many names fit into one line of the window.
        internal static readonly SavedDays None=new();
        internal NamedDay[] All => Own ?? Array.Empty<NamedDay>();
        internal NamedDay Of(string name) => All.FirstOrDefault(d=>string.Equals(d.Name,VillageTitles.Tidy(name),StringComparison.OrdinalIgnoreCase));

        // Nothing when this cannot be. The same name again changes the day, and it stays in its place.
        internal SavedDays Keep(string name,string day)
        {
            name=VillageTitles.Tidy(name);
            if (!VillageTitles.Allowed(name) || name.Length>Long || Timetable.Read(day) is not { } good) return null;
            var it=new NamedDay(name,good.Text);
            if (Of(name) is { } old) return this with {Own=All.Select(d=>d==old ? it : d).ToArray()};
            return All.Length<Most ? this with {Own=All.Append(it).ToArray()} : null;
        }
        internal SavedDays Drop(string name) => Of(name) is { } old ? this with {Own=All.Where(d=>d!=old).ToArray()} : null;
        // An empty day: they live as they like.
        internal SavedDays Welcome(string day) => string.IsNullOrEmpty(day) ? this with {New=null} : Timetable.Read(day) is { } good ? this with {New=good.Text} : null;

        internal byte[] Save() => JsonSerializer.SerializeToUtf8Bytes(this);
        // What cannot be read any more is left out, and the rest stays.
        internal static SavedDays Read(byte[] raw)
        {
            if (raw is not { Length: >0 }) return None;
            try
            {
                if (JsonSerializer.Deserialize<SavedDays>(raw) is not { } all) return None;
                var kept=None;
                foreach (var d in all.All) if (d!=null) kept=kept.Keep(d.Name,d.Day) ?? kept;
                return kept.Welcome(all.New) ?? kept;
            }
            catch (JsonException) { return None; }
        }
    }
}
