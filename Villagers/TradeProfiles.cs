namespace VillageSample
{
    public partial class Resident
    {
        // Authored backgrounds are world inputs. They confer neither a contract nor a chosen action.
        bool SetTradeProfile(string person)
        {
            (string name, string trade, string story) = person switch
            {
                "bera" => ("Bera", "Smith", "I took over the forge from my aunt and keep her first set of tongs above my bench."),
                "ivo" => ("Ivo", "Arborist", "I grew up tending coppices. I mark the young trees that must stay."),
                "tala" => ("Tala", "Potter", "My first bowl cracked in the pit. I still keep it for mixing slip."),
                "enno" => ("Enno", "Glassmaker", "I learned furnace work making window panes for the village hall."),
                "pia" => ("Pia", "Cook", "I grew up cooking one big pot of stew for the mill crew."),
                "aldo" => ("Aldo", "Charcoal burner", "I tended woodland pits with my brothers and know how a good seal smells."),
                "mira" => ("Mira", "Farmer", "I saved the seed from our first rye harvest after the flood."),
                "joss" => ("Joss", "Preserver", "I stocked the cellar through two harsh winters."),
                "fenn" => ("Fenn", "Herdsman", "I raised a lost lamb in the yard behind the inn."),
                "una" => ("Una", "Panner", "I sift gravel for copper and collect unusual stones."),
                "rolf" => ("Rolf", "Smelter", "I learned to pour copper in my grandfather’s foundry."),
                "ada" => ("Ada", "Prospector", "I chart the seams I find in the hills."),
                "kurt" => ("Kurt", "Millwright", "I spent my apprenticeship replacing broken wooden gear teeth."),
                "hana" => ("Hana", "Steelmaker", "I learned to tend the cementation furnace on the far side of the valley."),
                "bo" => ("Bo", "Coke burner", "I learned to judge the oven by its heat and smoke."),
                "lise" => ("Lise", "Cheesemaker", "I cared for the cheeses in the cold cellar as a child."),
                "runa" => ("Runa", "Orchardist", "I kept cuttings from my old orchard when we moved."),
                "edric" => ("Edric", "Brewer", "My first batch of cider went sour, so I learned to clean every barrel."),
                "sela" => ("Sela", "Dyer", "I keep swatches of cloth from every dye vat."),
                "dain" => ("Dain", "Tanner", "I learned to scrape hides by the river."),
                "vela" => ("Vela", "Shipwright", "I repaired river boats before I built my own."),
                "hugo" => ("Hugo", "Stablehand", "I have looked after pack animals since I could carry a bucket."),
                "wren" => ("Wren", "Fisher", "I learned to read the shallows with my mother."),
                "edda" => ("Edda", "Stone knapper", "I learned to shape flint while repairing the tools on our farm."),
                "otto" => ("Otto", "Baker", "I fired the bread oven each morning before the mill opened."),
                "elsa" => ("Elsa", "Weaver", "I spun flax for the sailmakers before I had my own loom."),
                "nico" => ("Nico", "Carpenter", "I helped build the timber roof over the old mill."),
                "thea" => ("Thea", "Builder", "I laid the footings of the old mill with my father. It still stands straight."),
                // The other half of the trades that somebody can be hired for.
                "arne" => ("Arne", "Builder", "I carried stones for the bridge as a boy. I still count them when I cross it."),
                "frida" => ("Frida", "Arborist", "My grandmother planted the oaks that I learned to fell. I plant one for each that I take."),
                "bram" => ("Bram", "Cook", "I cooked on a river barge. There was one pot, and nobody ever left hungry."),
                "linus" => ("Linus", "Potter", "I dug clay for my uncle until he let me near the wheel."),
                "viggo" => ("Viggo", "Smith", "I worked the bellows for six years before I was allowed to strike."),
                "greta" => ("Greta", "Baker", "The whole street woke up to the smell of our oven. I miss that."),
                "astrid" => ("Astrid", "Glassmaker", "I found a bead of melted sand under a hearth once. I have wanted to know how ever since."),
                "sigrun" => ("Sigrun", Guard, "I kept the gate of a town by the sea for nine winters. Nothing got past me, and nobody ever thanked me."),
                "halvar" => ("Halvar", Guard, "I walked beside the salt carts and kept the wolves off them. I still wake up at every sound."),
                "hilda" => ("Hilda", "Breeder", "We had goats on a steep farm. I knew each of them by the way she coughed."),
                "olaf" => ("Olaf", "Breeder", "I raised a fawn by hand when I was nine. It followed me to the well every morning for a year."),
                "ylva" => ("Ylva", "Butcher", "My mother taught me to be quick with the knife, so that no animal is afraid."),
                "torben" => ("Torben", "Butcher", "I waste nothing. From one sheep come six meals, a rug and the fat for a lamp."),
                "anders" => ("Anders", "Farmer", "My father measured a year by its rye. I still taste a grain before I say that it is ripe."),
                "ida" => ("Ida", "Beekeeper", "I moved my first colony from a hollow tree to a skep."),
                _ => (null, null, null)
            };
            if (name == null) return false;
            Write("name", name);
            Write("trade", trade);
            Write("story", story);
            Write("activity", "Available for discussion");
            Stat("energy", Village.ArrivalEnergy(Api, person));
            if (trade == Guard) TakeSpear();
            return true;
        }
    }
}
