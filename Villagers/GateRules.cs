namespace VillageSample
{
    // #593. When a draw gate is open, and what somebody does at its winch. It knows nothing about the game.
    internal static class Gatekeeping
    {
        internal const double Morning=6, Evening=20, Close=24, Hour=1;

        // Foe and own: how far the closest one is that hunts out there, and the closest one of the village who is still outside. Whoever is
        // closer to the gate than what hunts them gets in first. By night it is only open as long as somebody is outside.
        internal static bool Open(double hour,double foe,double own) => foe<=Close && foe<own ? false : own<double.MaxValue || hour>=Morning && hour<Evening;

        // The next thing to do there, or null when it is as it should be.
        internal static string Next(bool open,bool up,bool down,bool barred,string wants) => open
            ? barred ? "unbar" : up ? null : wants=="up" ? "crank" : "up"
            : barred ? null : down ? "bar" : wants=="down" ? "wait" : "down";
        internal static string Says(string what) => what switch {"unbar" => "Taking the bar off the gate", "up" or "crank" => "Opening the gate", "bar" => "Barring the gate", _ => "Shutting the gate"};
    }
}
