using System;

namespace VillageSample
{
    // #703. Somebody with a net at the gate of a fishpond: when it is worth the way, and when they go home. It does not know the game, only its names.
    internal static class Netting
    {
        internal const string Net="kinandcraft:dipnet", Catch="fish-raw";
        internal const int Fish=5, Dips=16; // So many fish are enough for one walk, and after so many tries they go home.
        internal const int Least=4; // So many grown fish stay, and the pond never runs empty.
        internal const float Each=3, Wait=150; // Seconds between two dips, and how long somebody waits at the gate for the tide.
        internal const double Good=.25, Poor=.2; // How likely a dip has to bring a fish before somebody sets out, and before they stop.
        internal const double Soon=1; // Hours. The tide may begin while they are on the way.

        // Whose turn it is. The house and the wood come first for a builder and an arborist, so they only go when nobody else can, and the builder last.
        // A guard never leaves the watch for it.
        static int Turn(string duty) => duty switch { "guard"=>3, "builder"=>2, "arborist"=>1, _=>0 };
        internal static bool Goes(string duty,System.Collections.Generic.IEnumerable<string> others)
        {
            int own=Turn(duty);
            if (own==3) return false;
            foreach (string other in others) if (Turn(other)<own) return false;
            return true;
        }

        internal static bool Is(string code) => code!=null && (code==Net || code.StartsWith("game:bugnet-",StringComparison.Ordinal));
        internal static bool Worth(double hope,double grown) => grown>=Least+1 && hope>=Good;
        // Now: how likely the next dip is. Later: the same for the time while they would wait here.
        internal static bool Enough(int fish,int dips,float seconds,double now,double later,double grown) =>
            fish>=Fish || dips>=Dips || grown<Least+1 || now<Poor && (later<Good || seconds>Wait);
    }

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            // With a net out of the chest to the gate of the pond, and back with the fish.
            static readonly (string verb,string result,string site)[] FishOps = { ("take_net","fish","tools"), ("fish","stow","patch"), ("stow","deposit","tools") };
            internal static Job FishJob(string duty,string order) => new(order,duty,"fishing","take_net",FishOps);
        }
    }

    internal sealed partial record OrderNote
    {
        internal bool Fishes => Gathers && Whose==Shelf.Pond;
    }
}
