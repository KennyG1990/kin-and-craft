using System;

namespace VillageSample
{
    // #672. Pure firebrick demand, kiln batching, and synthetic fire-clay production planner for potters.
    internal static class Firebricks
    {
        internal const int Threshold = 24;
        internal const int BatchMax = 12;
        internal const int ClayPerBrick = 4;
        internal const int SynthClayOut = 8;
        internal const int MinCalcineTemp = 1000;

        internal const string FireClay = "clay-fire";
        internal const string RawBrick = "rawbrick-fire";
        internal const string BurnedBrick = "burnedbrick-fire";
        internal const string Flint = "flint";
        internal const string CalcinedFlint = "calcined-flint";
        internal const string PowderFlint = "powder-flint";

        internal static int BatchSize(
            bool playerAsked,
            bool lacksPot,
            int lacksBowls,
            bool needsGlass,
            int currentBricks,
            int inProgressBricks,
            int availableFireClay,
            int availableRawBricks)
        {
            if (playerAsked || lacksPot || lacksBowls > 0 || !needsGlass) return 0;
            int deficit = Threshold - Math.Max(0, currentBricks) - Math.Max(0, inProgressBricks);
            if (deficit <= 0) return 0;
            int canMake = Math.Max(0, availableRawBricks) + Math.Max(0, availableFireClay) / ClayPerBrick;
            return Math.Min(BatchMax, Math.Min(deficit, canMake));
        }

        internal static int RawToCraft(int targetBatch, int availableRawBricks) =>
            Math.Max(0, Math.Clamp(targetBatch, 0, BatchMax) - Math.Max(0, availableRawBricks));

        internal static string NextSynthStep(
            bool playerAsked,
            bool lacksPot,
            int lacksBowls,
            bool needsGlass,
            int currentBricks,
            int inProgressBricks,
            int availableFireClay,
            int availableRawBricks,
            int regularClay,
            int powderFlint,
            int calcinedFlint,
            int rawFlint,
            int charcoal)
        {
            if (playerAsked || lacksPot || lacksBowls > 0 || !needsGlass) return null;
            if (Math.Max(0, currentBricks) + Math.Max(0, inProgressBricks) >= Threshold) return null;
            if (availableRawBricks > 0 || availableFireClay >= ClayPerBrick) return null;
            if (regularClay >= SynthClayOut && powderFlint >= 1) return "craft_clay";
            if (calcinedFlint >= 1) return "grind_flint";
            if (rawFlint >= 1 && charcoal >= 1) return "calcine_flint";
            return null;
        }
    }
}
