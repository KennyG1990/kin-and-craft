using System.Collections.Generic;

namespace VillageSample.Library
{
    // #541, #569. What the villagers take the rooms of towers, cellars, tunnels, mazes and hidden places for. The kinds are those of
    // villagerrooms.json. An armoury counts as one as soon as weapons lie in it. Until then it is a store.
    internal static class RareRooms
    {
        // Their stairs come out under the open sky on purpose, or they have open slits to look out of, so they are never closed.
        internal static readonly HashSet<string> Open=new() {"sky-keep","signal-tower","broch","bell-tower","clock-belfry","century-watch-belfry","signal-semaphore-belfry","beacon-spire","atlas-cartographer-spire","observatory-tower",
            "mooring-tower","sky-cargo-tower","zeppelin-air-dock","horde-bastion-air-dock","horde-warband-air-dock","horde-skyship-keep","ranger-watchpost","sunken-guardroom"};
        internal static readonly IReadOnlyDictionary<string,string[]> Meant=new Dictionary<string,string[]>
        {
            ["hearth-alcove"]=new[] {"livingroom"}, ["corner-bedroom"]=new[] {"couplesbedroom"},
            ["double-spiral"]=new[] {"entrancehall","hallway","landing"}, ["grand-spiral"]=new[] {"empty","entrancehall","landing"}, ["lattice-spiral"]=new[]
            {"empty","entrancehall","landing"}, ["ramp-spiral"]=new[] {"empty","entrancehall","hallway"}, ["trunk-spiral"]=new[] {"entrancehall","hallway"}, ["border-keep"]=new[]
            {"landing","livingroom","sharedbedroom","storeroom"}, ["broch"]=new[] {"cellar","entrancehall","hallway","landing","moothall","sharedbedroom",null}, ["drum-tower"]=new[]
            {"balcony","landing","storeroom"}, ["lookout-house"]=new[] {"livingroom","sharedbedroom"}, ["pagoda"]=new[] {"couplesbedroom","hallway","kitchen"}, ["signal-tower"]=new[]
            {"empty"}, ["sky-keep"]=new[] {"empty"}, ["slim-tower"]=new[] {"hallway","kitchen","sharedbedroom","storeroom",null}, ["turret-foot"]=new[] {"study"}, ["turret-room"]=new[]
            {"privatebedroom"}, ["end-chimney"]=new[] {"home"}, ["fire-bay"]=new[] {"livingroom"}, ["floor-hearth"]=new[] {"home"}, ["four-hearths"]=new[] {"kitchen",null}, ["great-chimney"]=new[]
            {"kitchen","livingroom"}, ["louvre-hall"]=new[] {"livingroom"}, ["round-kitchen"]=new[] {"kitchen"}, ["smoke-bay"]=new[] {"livingroom","sharedbedroom"}, ["warm-wall"]=new[]
            {"home"}, ["bright-basement"]=new[] {"storeroom"}, ["cave-room"]=new[] {"home"}, ["deep-vault"]=new[] {"landing","storeroom"}, ["full-basement"]=new[] {"storeroom"},
            ["niche-cellar"]=new[] {"barrelroom"}, ["shared-cellar"]=new[] {"cellar"}, ["street-cellar"]=new[] {"storeroom"}, ["drain-tunnel"]=new[] {"empty"}, ["propped-tunnel"]=new[]
            {"entrancehall","hallway"}, ["tunnel-bend"]=new[] {"hallway"}, ["tunnel-fork"]=new[] {"lobby"}, ["tunnel-steps"]=new[] {"entrancehall","landing"}, ["vaulted-tunnel"]=new[]
            {"entrancehall","hallway"}, ["wall-passage"]=new[] {"hallway"}, ["well-room"]=new[] {"empty"}, ["catacombs"]=new[] {"empty","entrancehall","hallway","lobby"}, ["dark-maze"]=new[]
            {"empty","hallway","lobby"}, ["great-dark-maze"]=new[] {"empty","entrancehall","hallway","lobby",null}, ["barrel-wall"]=new[] {"barrelroom"}, ["book-room"]=new[] {"library"},
            ["closet-stairs"]=new[] {"kitchen","sharedbedroom","study"}, ["double-wall-house"]=new[] {"entrancehall","home"}, ["hay-room"]=new[] {"storeroom"}, ["hearth-room-behind"]=new[]
            {"kitchen","privatebedroom"}, ["low-floor"]=new[] {"kitchen","privatebedroom","sharedbedroom",null}, ["trapdoor-room"]=new[] {"home","storeroom"}, ["barred-passage"]=new[]
            {"cellar","entrancehall","livingroom"}, ["buried-armoury"]=new[] {"storeroom"}, ["long-shelter"]=new[] {"bunkhouse"}, ["water-store"]=new[] {"empty"}, ["chapel-porch"]=new[]
            {"livingroom"}, ["cold-lock"]=new[] {"hallway"}, ["toll-room"]=new[] {"livingroom"}
        };
    }
}
