using System.Collections.Generic;

namespace VillageSample.Library
{
    // #542. What the villagers take the rooms of a farm for. The kinds are those of villagerrooms.json. Null is a place without a name of its own.
    internal static class FarmRooms
    {
        internal static readonly IReadOnlyDictionary<string,string[]> Meant=new Dictionary<string,string[]>
        {
            ["crib-barn"]=new[] {"storeroom","empty","veranda"}, ["pillar-granary"]=new[] {"storeroom"}, ["loft-store"]=new[] {"storeroom"}, ["rice-store"]=new[] {"storeroom"}, ["round-granary"]=new[] {"storeroom"},
            ["cart-shed"]=new[] {"storeroom",null}, ["round-dovecote"]=new[] {"henhouse"}, ["pigeon-tower"]=new[] {"henhouse"}, ["caravan-stable"]=new[] {"animalpen","storeroom",null}, ["elk-stable"]=new[] {"stable"},
            ["straw-barn"]=new[] {"storeroom"}, ["hay-yard"]=new[] {"yard"}, ["mound-cellar"]=new[] {"cellar"}, ["spring-house"]=new[] {"storeroom","cellar"}, ["butchers-yard"]=new[] {"yard"},
            // The beds of a camp are not dug yet, so it is a yard until somebody digs them.
            ["small-garden"]=new[] {"yard"}, ["vegetable-garden"]=new[] {"yard"}, ["small-field"]=new[] {"yard"}, ["strip-field"]=new[] {"yard"}, ["grain-field"]=new[] {"yard"}, ["quarter-garden"]=new[] {"garden"}, ["physic-garden"]=new[] {"garden"}, ["hedge-garden"]=new[] {"garden"}, ["fruit-walls"]=new[] {"garden"},
            ["berry-rows"]=new[] {"garden"}, ["basin-garden"]=new[] {"garden"}, ["orchard"]=new[] {"beeyard"}, ["round-garden"]=new[] {"yard"}, ["long-garden"]=new[] {"yard"}, ["corner-garden"]=new[] {"yard"},
            ["glass-hut"]=new[] {"greenhouse"}, ["leaning-glasshouse"]=new[] {"greenhouse"}, ["long-glasshouse"]=new[] {"greenhouse"}, ["glass-dome"]=new[] {"greenhouse"}, ["earth-wall-glasshouse"]=new[] {"greenhouse"}, ["pit-glasshouse"]=new[] {"greenhouse","entrancehall"}, ["orangery"]=new[] {"greenhouse"},
            ["breeding-pen"]=new[] {"animalpen"}, ["hurdle-fold"]=new[] {"animalpen"}, ["stone-stell"]=new[] {"animalpen"}, ["sorting-fold"]=new[] {"animalpen","yard"}, ["goat-rock"]=new[] {"animalpen"}, ["round-sty"]=new[] {"animalpen"}, ["sty-row"]=new[] {"animalpen"}, ["oak-pannage"]=new[] {"animalpen"}, ["hen-ark"]=new[] {"animalpen"}, ["coop-on-posts"]=new[] {"animalpen"}, ["deer-pale"]=new[] {"animalpen"}, ["wolf-run"]=new[] {"empty"}, ["elk-ring"]=new[] {"stable"}, ["shearing-place"]=new[] {"animalpen",null}, ["thorn-pen"]=new[] {"animalpen"}, ["lambing-shed"]=new[] {"animalpen","stable"}, ["roofed-pen"]=new[] {"animalpen"}, ["round-pen"]=new[] {"animalpen"}, ["corner-pen"]=new[] {"animalpen"}, ["wind-wall-pen"]=new[] {"animalpen"}
        };
    }
}
