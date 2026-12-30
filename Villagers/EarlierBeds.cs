namespace VillageSample
{
    // #918. In a village from an earlier version nobody moved by themselves, and nobody noted in which bed the player sleeps. So nobody moves there by themselves either, until a player has slept
    // once and the bed is known, or until the founder comes on another day for so many times without that.
    internal sealed record EarlierBeds(int Left=EarlierBeds.Long,int Last=-1)
    {
        internal const int Long=3;
        internal static readonly EarlierBeds None=new(0);
        internal bool Wait => Left>0;
        // Once a second. Day: the day of the game when the founder is there, and otherwise null.
        internal EarlierBeds Next(int? day,bool slept) => !Wait ? this : slept ? None : day is not { } now || now==Last ? this : Last<0 ? this with {Last=now} : new(Left-1,now);
    }
}
