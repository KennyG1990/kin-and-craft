using System.Text.Json;
using VillageSample;

// #164. Everybody has a name of their own.
static class NameTests
{
    internal static void Run(Action<bool,string> check,string json)
    {
        // The game reads files such as traits.json from every mod, and does not start when it finds something else in them.
        // It is meant to read remapentities.json, for the people of older worlds. (#707)
        var files=Directory.GetFiles("Villagers/assets/kinandcraft/config").Select(Path.GetFileName).ToArray();
        check(files.Length>2 && files.All(f=>f is "arrivals.json" or "remapentities.json" || f.StartsWith("villager")),"no settings file has a name that the game reads itself");
        var list=JsonSerializer.Deserialize<string[]>(json);
        check(list.Length>=50 && list.Distinct(StringComparer.OrdinalIgnoreCase).Count()==list.Length && list.All(n=>n.Length is >1 and <12 && n.All(char.IsLetter)),
            "the list has fifty different names of one word, so that commands can use them");
        check(Names.Choose("Bera",list,Array.Empty<string>(),"a")=="Bera","the first smith is called Bera");
        var taken=new List<string>();
        for (int n=0;n<list.Length+3;n++) taken.Add(Names.Choose("Bera",list,taken,"person-"+n));
        check(taken.Distinct(StringComparer.OrdinalIgnoreCase).Count()==taken.Count,"no two of many smiths have the same name");
        check(taken.Take(list.Length+1).Skip(1).All(list.Contains) && taken[^2]=="Bera 2" && taken[^1]=="Bera 3","with all names given, the next smith gets a number");
        check(Names.Choose("bera",list,new[] {"Bera"},"a")!="bera","small letters do not make another name");
        check(Names.Choose("Bera",list,new[] {"Bera"},"a")==Names.Choose("Bera",list,new[] {"Bera"},"a") &&
            Enumerable.Range(0,50).Select(n=>Names.Choose("Bera",list,new[] {"Bera"},"p"+n)).Distinct().Count()>15,"different people get different names");
    }
}
