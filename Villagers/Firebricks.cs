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
            if (rawFlint >= 1 && charcoal >= CalcineFuel(1)) return "calcine_flint";
            return null;
        }

        internal static bool IsBrickTrade(Trade trade) => trade?.Makes is [BurnedBrick];

        internal static Trade KilnTrade(int count)
        {
            int clamped = Math.Clamp(count, 1, BatchMax);
            var basePotter = Trade.All["potter"];
            var goods = (Good[])basePotter.Goods.Clone();
            goods[0] = new Good("supply", RawBrick, clamped, "raw firebricks");
            return basePotter with
            {
                Goods = goods,
                Makes = new[] { BurnedBrick },
                Stations = Array.Empty<(string, string, string)>()
            };
        }

        internal static int CalcineFuel(int flintCount) =>
            flintCount <= 0 ? 0 : flintCount + 1;

        internal static int CalcineBatch(int rawFlint, int charcoal, int deficitBricks)
        {
            int needFlint = Math.Max(1, (Math.Min(BatchMax, Math.Max(1, deficitBricks)) * ClayPerBrick + SynthClayOut - 1) / SynthClayOut);
            int count = Math.Min(Math.Min(Math.Max(0, rawFlint), needFlint), 4);
            while (count > 0 && charcoal < CalcineFuel(count)) count--;
            return count;
        }

        internal static string PickRegularClay(int blueClay, int redClay) =>
            blueClay >= SynthClayOut ? "clay-blue" : redClay >= SynthClayOut ? "clay-red" : null;

        internal static int SynthClayBatches(int regularClay, int powderFlint, int deficitBricks)
        {
            int needBatches = Math.Max(1, (Math.Min(BatchMax, Math.Max(1, deficitBricks)) * ClayPerBrick + SynthClayOut - 1) / SynthClayOut);
            return Math.Min(needBatches, Math.Min(Math.Max(0, regularClay) / SynthClayOut, Math.Max(0, powderFlint)));
        }
    }
}
