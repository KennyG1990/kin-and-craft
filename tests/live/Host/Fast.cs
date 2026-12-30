using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Vintagestory.API.Server;
using Vintagestory.Server;

namespace VillageTestHost
{
    // #529. A year of the game lasts for days. Each step of the server still counts as a thirtieth of a second for everybody in the
    // world, but the next one comes sooner. So they walk, work and sleep as always, only the computer waits less in between. When it
    // cannot keep up, a step takes as long as it takes, and nothing is skipped.
    static class Fast
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly FieldInfo passed = typeof(Stopwatch).GetField("_elapsed", Hidden) ?? throw new MissingFieldException("Stopwatch", "_elapsed");
        static readonly long step = Stopwatch.Frequency / 30;
        static long listener, last, began, gained;

        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);

        static void Push(Stopwatch watch, long ticks) => passed.SetValue(watch, (long)passed.GetValue(watch) + ticks);

        // How many times as fast it may go, or 0 to ask only. The answer is how fast it really went since the last call.
        internal static object Go(ICoreServerAPI api, float times)
        {
            var server = (ServerMain)api.World;
            double went = began == 0 ? 1 : 1 + (double)gained / Math.Max(1, Stopwatch.GetTimestamp() - began);
            began = Stopwatch.GetTimestamp(); gained = 0;
            if (times > 0)
            {
                if (OperatingSystem.IsWindows() && listener == 0) timeBeginPeriod(1); // Otherwise the shortest sleep has 15 ms.
                server.Config.TickTime = 1000f / 30 / times;
                if (listener != 0) api.Event.UnregisterGameTickListener(listener);
                listener = 0; last = Stopwatch.GetTimestamp();
                var calendar = (Stopwatch)api.World.Calendar.GetType().GetField("watchIngameTime", Hidden).GetValue(api.World.Calendar);
                if (times > 1) listener = api.Event.RegisterGameTickListener(_ =>
                {
                    long now = Stopwatch.GetTimestamp(), more = step - (now - last);
                    last = now;
                    if (more <= 0) return;
                    Push(server.totalUnpausedTime, more);
                    Push(calendar, more);
                    gained += more;
                }, 1);
            }
            return new { Times = times, Went = Math.Round(went, 2) };
        }
    }
}
