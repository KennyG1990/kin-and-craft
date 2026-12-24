using System.Text.Json;
using VillageSample;

// #281. What villages are called.
static class VillageTitlesTests
{
    internal static void Run(Action<bool,string> check)
    {
        var titles=JsonSerializer.Deserialize<VillageTitles>(File.ReadAllText("Villagers/assets/villagersample/config/villagertowns.json"),new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
        string[][] lands={Array.Empty<string>(),new[]{"water"},new[]{"wood"},new[]{"hill"},new[]{"hill","water","wood"}};
        var names=Enumerable.Range(0,1000).Select(n=>titles.Name("world "+n,lands[n%lands.Length])).ToArray();
        check(names.All(n=>VillageTitles.Allowed(n) && n.Length is >=4 and <=VillageTitles.Longest),"a name that the window has room for: "+string.Join(", ",names.Where(n=>!VillageTitles.Allowed(n) || n.Length is <4 or >VillageTitles.Longest)));
        int different=names.Distinct(StringComparer.OrdinalIgnoreCase).Count();
        check(different>=750,$"few names are double, {different} of 1000 are different");
        check(!names.Any(n=>System.Text.RegularExpressions.Regex.IsMatch(n,@"(.)\1\1|[aeiou]{4}",System.Text.RegularExpressions.RegexOptions.IgnoreCase)),"all of them can be read aloud: "+string.Join(", ",names.Where(n=>System.Text.RegularExpressions.Regex.IsMatch(n,@"(.)\1\1|[aeiou]{4}",System.Text.RegularExpressions.RegexOptions.IgnoreCase))));
        check(titles.Name("a",lands[4])==titles.Name("a",new[]{"wood","hill","water"}),"the same village always gets the same name");
        bool Watery(string n) => titles.Land["water"].Starts.Concat(titles.Land["water"].Ends).Concat(titles.Land["water"].Nouns).Any(p=>n.Contains(p,StringComparison.OrdinalIgnoreCase));
        int Share(string[] land) => Enumerable.Range(0,400).Count(n=>Watery(titles.Name("w"+n,land)));
        check(Share(new[]{"water"})>200 && Share(lands[0])<100,$"by the water they are named after it: {Share(new[]{"water"})} and {Share(lands[0])} of 400");
        check(new VillageTitles().Name("a").Length>3,"a name also without the file");
        foreach (string good in new[]{"Dale","St. Petersburg","Saint Osric","Old Oak-End","Odo's Well","Nr 7","Übersee"}) check(VillageTitles.Allowed(good),good+" is a name");
        foreach (string bad in new[]{""," Dale","Dale ","a  b","<b>x</b>","Dale.","a\nb",new string('a',31),null}) check(!VillageTitles.Allowed(bad),bad+" is no name");
        check(VillageTitles.Tidy("  Old   Mill ")=="Old Mill" && VillageTitles.Tidy(null)=="","spaces around a name do not matter");
        if (Environment.GetEnvironmentVariable("SHOW_NAMES")!=null) for (int n=0;n<lands.Length;n++) Console.WriteLine(string.Join("+",lands[n])+": "+string.Join(", ",names.Where((_,i)=>i%lands.Length==n).Take(24)));

        // What the land is like.
        Look Brook(int x,int z) => x is <-30 and >-36 ? new(null,Water:true) : new(100);
        Look Wood(int x,int z) => new(100,Tree:(x*7+z*13)%5==0);
        Look Hill(int x,int z) => new(100+(x+48)/8);
        check(Wilds.Land(Brook,0,0).SequenceEqual(new[]{"water"}) && Wilds.Land(Wood,0,0).SequenceEqual(new[]{"wood"}) && Wilds.Land(Hill,0,0).SequenceEqual(new[]{"hill"}) && Wilds.Land((_,_)=>new(100),0,0).Length==0,"a brook, a wood, a hill, and nothing of it");
    }
}
