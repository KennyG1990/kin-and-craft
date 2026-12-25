using System.Text.Json;
using VillageSample;

// #184. When there is enough of something, nobody makes more.
static class StockTests
{
    internal static void Run(Action<bool,string> check,string config)
    {
        void Same<T>(T found,T wanted,string message) => check(Equals(found,wanted),Equals(found,wanted) ? message : $"{message}. Expected {wanted}, found {found}");
        var usual=JsonSerializer.Deserialize<Dictionary<string,int>>(File.ReadAllText(config));
        foreach (var (duty,trade) in Trade.All)
            Same(usual.GetValueOrDefault(duty)>0,trade.Stores || duty=="breeder",$"{duty} {(trade.Stores ? "keeps a stock" : duty=="breeder" ? "keeps food in the trough" : "keeps no stock")}");
        check(usual.Keys.All(Trade.All.ContainsKey),"every stock belongs to a trade");

        var baker=Trade.All["baker"];
        Same(StockLevel.Count(baker,new[] {("game:bread-spelt-perfect",3),("game:bread-spelt-partbaked",2),("game:flour-spelt",9),(null,4)}),5,"bread counts however it is baked, and flour does not");
        Same(StockLevel.Count(Trade.All["cook"],new[] {("game:bowl-blue-meal",1),("game:claypot-blue-cooked",1),("game:bowl-blue-fired",1)}),1,"an empty bowl is no meal");
        Same(StockLevel.Count(Trade.All["builder"],new[] {("game:log-placed-oak-ud",9)}),0,"a builder makes nothing for a chest");

        Same(StockLevel.Wanted(null,usual,"baker"),usual["baker"],"without a word from the player the usual stock counts");
        Same(StockLevel.Wanted(new Dictionary<string,int> {["baker"]=0},usual,"baker"),0,"the player can say none at all");
        Same(StockLevel.Wanted(new Dictionary<string,int> {["baker"]=-3},usual,"baker"),0,"less than nothing is nothing");
        Same(StockLevel.Wanted(new Dictionary<string,int> {["baker"]=int.MaxValue},usual,"baker"),StockLevel.Most,"there is a limit");
        Same(StockLevel.Wanted(new Dictionary<string,int> {["smith"]=1},usual,"baker"),usual["baker"],"what the player says about one trade leaves the others alone");

        string id=Guid.NewGuid().ToString("N");
        var village=Register.Found(id,"owner","Oak",new Site(1,2,3,0));
        check(!JsonSerializer.Serialize(village).Contains("Wanted"),"an older village reads the same as before");
        var kept=Register.Decode(JsonSerializer.SerializeToUtf8Bytes(village with {Wanted=new() {["baker"]=3}}),id);
        Same(kept.Wanted["baker"],3,"the wish of the player is saved with the village");
    }
}
