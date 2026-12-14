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
                "ida" => ("Ida", "Beekeeper", "I moved my first colony from a hollow tree to a skep."),
                _ => (null, null, null)
            };
            if (name == null) return false;
            Write("name", name);
            Write("trade", trade);
            if (trade == "Weaver") Write("choice","weave");
            if (trade == "Smith") Write("choice","smith");
            if (trade == "Carpenter") Write("choice","carpentry");
            if (trade == "Arborist") Write("choice","arborist");
            if (trade == "Potter") Write("choice","potter");
            if (trade == "Glassmaker") Write("choice","glass");
            if (trade == "Cook") Write("choice","cook");
            if (trade == "Baker") Write("choice","baker");
            Write("story", story);
            Write("activity", "Available for discussion");
            Stat("energy", Village.ArrivalEnergy(Api, person));
            return true;
        }
    }
}
