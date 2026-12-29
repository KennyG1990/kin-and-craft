using System;
using System.Collections.Generic;

namespace VillageSample
{
    // #292. Remembers blocked ways per villager so walled-in villagers back off from 5s up to 15s,
    // while waking immediately when a nearby block changes.
    internal sealed class WayMemory
    {
        internal static readonly float[] Delays = { 5f, 8f, 12f, 15f };
        internal const float MaxDelay = 15f;
        internal const int WakeReach = 16;
        internal const long WakeDebounceMs = 1000;

        int failures;
        (int X, int Y, int Z)? trappedAt;
        long lastFailTick;
        long lastWakeTick;

        internal int Failures => failures;
        internal long LastFailTick => lastFailTick;
        internal float CurrentDelay => DelayFor(failures);
        internal float RemainingDelay(long nowTick) => failures <= 0 ? 0f : Math.Max(0f, DelayFor(failures) - Math.Max(0L, nowTick - lastFailTick) / 1000f);

        internal static float DelayFor(int count) => count <= 0 ? 0f : Delays[Math.Min(count - 1, Delays.Length - 1)];

        internal float Fail(long nowTick, int x, int y, int z)
        {
            if (trappedAt is { } prev && (Math.Abs(prev.X - x) > 1 || Math.Abs(prev.Y - y) > 1 || Math.Abs(prev.Z - z) > 1))
                failures = 0;
            trappedAt = (x, y, z);
            failures++;
            lastFailTick = nowTick;
            return DelayFor(failures);
        }

        internal void NoteMoved(int x, int y, int z)
        {
            if (trappedAt is { } prev && (Math.Abs(prev.X - x) > 1 || Math.Abs(prev.Y - y) > 1 || Math.Abs(prev.Z - z) > 1))
                Reset();
        }

        internal void Reset()
        {
            failures = 0;
            trappedAt = null;
            lastFailTick = 0;
        }

        // Keeps the elevated failure count so a still-trapped villager stays at 15s if the new try still fails,
        // while letting an escaped villager clear via NoteMoved/Reset.
        internal bool TryWake(long nowTick, long latestNearbyDirtyTick)
        {
            if (failures <= 0 || latestNearbyDirtyTick <= lastFailTick || nowTick - lastWakeTick < WakeDebounceMs)
                return false;
            lastWakeTick = nowTick;
            return true;
        }

        internal static bool NearChunk(int vx, int vy, int vz, int cx, int cy, int cz, int reach = WakeReach, int chunkSize = 32)
        {
            static int Gap(int v, int min, int max) => v < min ? min - v : v > max ? v - max : 0;
            int minX = cx * chunkSize, minY = cy * chunkSize, minZ = cz * chunkSize;
            return Gap(vx, minX, minX + chunkSize - 1) <= reach &&
                   Gap(vy, minY, minY + chunkSize - 1) <= reach &&
                   Gap(vz, minZ, minZ + chunkSize - 1) <= reach;
        }

        internal static long LatestNearbyDirty(int vx, int vy, int vz, IReadOnlyDictionary<(int X, int Y, int Z), long> dirtyChunks, int reach = WakeReach, int chunkSize = 32)
        {
            if (dirtyChunks == null || dirtyChunks.Count == 0) return 0;
            static int ChunkOf(int coord, int size) => coord >= 0 ? coord / size : (coord - size + 1) / size;
            int minCx = ChunkOf(vx - reach, chunkSize), maxCx = ChunkOf(vx + reach, chunkSize);
            int minCy = ChunkOf(vy - reach, chunkSize), maxCy = ChunkOf(vy + reach, chunkSize);
            int minCz = ChunkOf(vz - reach, chunkSize), maxCz = ChunkOf(vz + reach, chunkSize);
            long latest = 0;
            for (int cx = minCx; cx <= maxCx; cx++)
                for (int cy = minCy; cy <= maxCy; cy++)
                    for (int cz = minCz; cz <= maxCz; cz++)
                        if (dirtyChunks.TryGetValue((cx, cy, cz), out long tick) && tick > latest)
                            latest = tick;
            return latest;
        }
    }
}
