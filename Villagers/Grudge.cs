namespace VillageSample
{
    // #370. When a village turns on a player who hurts its people. It knows nothing about the game.
    internal static class Grudge
    {
        internal const double Bears=10;     // Health that a player of the village can take from its people in all. A villager has 20.
        internal const double Forgets=24;   // Hours without another blow after which nobody thinks of it any more.
        internal const int Angry=120000, Murder=600000; // ms that they go for somebody after the last blow, and after a death.

        internal static double Add(double harm,double hours,double damage,bool dead) => (hours>Forgets ? 0 : harm)+(dead && damage<Bears ? Bears : damage);
        // Whoever has no part in the village is no friend from the first blow on.
        internal static bool Turns(bool ours,double harm) => harm>0 && (!ours || harm>=Bears);
    }
}
