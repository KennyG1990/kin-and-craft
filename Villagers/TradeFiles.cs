using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VillageSample
{
    // #425. What a mod brings along so that villagers work with its things: config/villagertrades/<name>.json in its own assets.
    // Either it is a new trade, or it gives one that exists more to make. Codes are full ones here, with the mod in front.
    internal sealed record TradeFile(string Mod,string Trade,string Name,string Doing,string Skill,TradeFile.Product[] Makes)
    {
        // Keep is how many of it a village wants to have in store.
        internal sealed record Product(string Code,int Keep);
        internal const int Most=999;
        internal string Title => char.ToUpperInvariant(Name[0])+Name[1..];
        static readonly string[] known={"trade","name","doing","skill","makes"}, each={"code","keep"};

        // Null when nothing in it can be used. Everything that is wrong gets a line of its own, and what is right counts all the same.
        internal static TradeFile Read(string text,string mod,Action<string> wrong)
        {
            JsonElement file;
            try { file=JsonDocument.Parse(text,new() {CommentHandling=JsonCommentHandling.Skip,AllowTrailingCommas=true}).RootElement; }
            catch (JsonException e) { wrong($"cannot be read: {e.Message.Split(" LineNumber")[0].TrimEnd('.')}, in line {(e.LineNumber ?? 0)+1}"); return null; }
            if (file.ValueKind!=JsonValueKind.Object) { wrong("has to be one trade in { }"); return null; }
            void Others(JsonElement of,string[] names,string where) { foreach (var p in of.EnumerateObject().Where(p=>!names.Contains(p.Name))) wrong($"{where}has \"{p.Name}\", which means nothing. There is {string.Join(", ",names)}"); }
            string Word(JsonElement of,string key) => of.TryGetProperty(key,out var w) && w.ValueKind==JsonValueKind.String && w.GetString().Trim() is { Length: >0 } s ? s : null;
            Others(file,known,"");
            string trade=Word(file,"trade");
            if (trade==null || trade.Length>24 || trade.Any(c=>c is not (>='a' and <='z'))) { wrong("needs a \"trade\": one word of small letters, such as \"ropemaker\""); return null; }
            string name=Word(file,"name") ?? trade;
            if (name.Length>32 || name.Any(c=>!char.IsLetter(c) && c is not (' ' or '-'))) { wrong($"has the name \"{name}\". It can have letters and spaces, and 32 of them at most"); name=trade; }
            string doing=Word(file,"doing");
            if (doing!=null && (doing.Length>48 || doing.Any(c=>!char.IsLetter(c) && c is not (' ' or '-' or ',' or '\'')))) { wrong("has something else than words in \"doing\", or more than 48 letters"); doing=null; }
            string skill=Word(file,"skill");
            if (skill!=null && !Sheet.Fields.Contains(skill)) { wrong($"has the skill \"{skill}\". There is {string.Join(", ",Sheet.Fields)}"); skill=null; }
            if (!file.TryGetProperty("makes",out var list) || list.ValueKind!=JsonValueKind.Array || list.GetArrayLength()==0) { wrong("needs \"makes\": a list of what they make"); return null; }
            var makes=new List<Product>(); int n=0;
            foreach (var one in list.EnumerateArray())
            {
                string where=$"product {++n} ";
                // Just the code is enough.
                string code=one.ValueKind==JsonValueKind.String ? one.GetString().Trim() : one.ValueKind==JsonValueKind.Object ? Word(one,"code") : null; int keep=1;
                if (string.IsNullOrEmpty(code) || code.Any(char.IsWhiteSpace) || code.Contains('*') || code.Count(c=>c==':')>1) { wrong(where+"needs a \"code\", such as \"coil-flax\" or \"game:rope\""); continue; }
                if (one.ValueKind==JsonValueKind.Object)
                {
                    Others(one,each,where);
                    if (one.TryGetProperty("keep",out var k) && (k.ValueKind!=JsonValueKind.Number || !k.TryGetInt32(out keep) || keep is <1 or >Most)) { wrong($"{where}has to keep between 1 and {Most}"); keep=1; }
                }
                code=(code.Contains(':') ? code : mod+":"+code).ToLowerInvariant();
                if (makes.Any(m=>m.Code==code)) { wrong($"{where}is {code} again"); continue; }
                makes.Add(new(code,keep));
            }
            return makes.Count==0 ? null : new(mod,trade,name,doing ?? "working as "+("aeiou".Contains(char.ToLowerInvariant(name[0])) ? "an " : "a ")+name,skill ?? "building",makes.ToArray());
        }
    }

    // #425. The trades and products of all files that could be read.
    internal static class Crafters
    {
        static IReadOnlyDictionary<string,TradeFile> trades=new Dictionary<string,TradeFile>();
        static ILookup<string,TradeFile.Product> products=Array.Empty<(string,TradeFile.Product)>().ToLookup(p=>p.Item1,p=>p.Item2);

        // Later files add to a trade that an earlier one made. Exists says which ones this mod has itself.
        internal static void Take(IEnumerable<TradeFile> files,Func<string,bool> exists,Action<string,string> wrong=null)
        {
            // Two trades with one name would be one for everybody who reads it, and for the villagers too.
            var all=new List<TradeFile>();
            foreach (var f in files)
            {
                bool Free(TradeFile n) => !Duties.Named(n.Name) && !all.Any(o=>o.Trade!=n.Trade && o.Title.Equals(n.Title,StringComparison.OrdinalIgnoreCase));
                if (exists(f.Trade) || all.Any(o=>o.Trade==f.Trade)) all.Add(f);
                else if (Duties.Taken(f.Trade)) wrong?.Invoke(f.Mod,$"has the trade {f.Trade}, and this word means something else here. It is left out");
                else if (Free(f)) all.Add(f);
                else if (Free(f with {Name=f.Trade})) { wrong?.Invoke(f.Mod,$"calls its {f.Trade} a {f.Name}, and there is one already"); all.Add(f with {Name=f.Trade}); }
                else wrong?.Invoke(f.Mod,$"calls its {f.Trade} a {f.Name}, and there is one already. It is left out until it has another name");
            }
            products=all.SelectMany(f=>f.Makes.Select(m=>(f.Trade,m))).GroupBy(p=>(p.Trade,p.m.Code)).Select(g=>g.OrderByDescending(p=>p.m.Keep).First()).ToLookup(p=>p.Trade,p=>p.m);
            trades=all.Where(f=>!exists(f.Trade)).GroupBy(f=>f.Trade).ToDictionary(g=>g.Key,g=>g.First());
            missed.Clear();
        }
        internal static IEnumerable<TradeFile> Known => trades.Values;
        // A trade that somebody here has, although no mod brings it any more. It makes nothing. True when it was not known.
        internal static bool Remember(string duty)
        {
            if (!Duties.Word(duty) || Duties.Taken(duty) || Duties.Own(duty) || Has(duty)) return false;
            trades=new Dictionary<string,TradeFile>(trades) {[duty]=new("",duty,duty,"working as "+("aeiou".Contains(duty[0]) ? "an " : "a ")+duty,"building",Array.Empty<TradeFile.Product>())};
            Trade.Add(Known);
            return true;
        }
        // Whoever has this trade is here, and no mod brings it. True once for each such trade, for the log. The village may have remembered it before.
        internal static bool Missed(string duty) { Remember(duty); return Of(duty) is { Mod: "" } && missed.Add(duty); }
        static readonly HashSet<string> missed=new();
        internal static IEnumerable<TradeFile> All => Known.Where(t=>products.Contains(t.Trade)); // Who has nothing to make does not come.
        internal static IEnumerable<string> Trades => products.Select(p=>p.Key);
        internal static void Keep(Func<string,bool> can) => products=products.SelectMany(g=>g.Where(p=>can(p.Code)).Select(p=>(g.Key,p))).ToLookup(p=>p.Key,p=>p.p);
        internal static bool Has(string duty) => duty!=null && trades.ContainsKey(duty);
        internal static TradeFile Of(string duty) => duty==null ? null : trades.GetValueOrDefault(duty);
        internal static string Duty(string title) => trades.Values.FirstOrDefault(t=>t.Title==title)?.Trade;
        internal static IEnumerable<TradeFile.Product> Makes(string duty) => products[duty ?? ""];
        // Whether something that lies there is made by this trade, or goes into what it makes.
        internal static bool Uses(string duty,IEnumerable<string> goods) => goods.Any(g=>g!=null && Makes(duty).Any(m=>m.Code==g || Handwork.Takes(Codes.Short(m.Code),Codes.Short(g))));
        // What this trade is most short of, by how much of it there should be. Stock counts what lies in all stores of the village.
        internal static (string Code,int Lacks)[] Short(string duty,Func<string,int> stock,Func<string,int,int> target=null) =>
            Makes(duty).Select(p=>{ int want=Math.Clamp(target?.Invoke(p.Code,p.Keep) ?? p.Keep,1,TradeFile.Most); return (p.Code,Lacks:want-stock(p.Code),Want:want); })
                .Where(p=>p.Lacks>0).OrderByDescending(p=>p.Lacks/(double)p.Want).ThenBy(p=>p.Code,StringComparer.Ordinal).Select(p=>(p.Code,p.Lacks)).ToArray();
    }
}
