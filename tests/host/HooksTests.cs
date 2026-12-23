using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using VillageSample;

// #147. The game's own order matters: on quit it disposes mods first and saves the world after.
// This drives the real mod class through that order with a stand-in server.
void Check(bool ok,string what) { if (!ok) throw new Exception(what); Console.WriteLine("PASS "+what); }
string Id() => Guid.NewGuid().ToString("N");
string Folder(string world) => Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"),"residents",
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(world)))[..24]);
byte[] Pointer(string world) => File.ReadAllBytes(Path.Combine(Folder(world),"latest.json"));
bool Is(byte[] a,byte[] b) => a!=null && b!=null && a.AsSpan().SequenceEqual(b);
const string Record="villagersample:simulation", Content="villagersample:checkpoint";
string Generation(string world,byte[] mark) => Path.Combine(Folder(world),JsonDocument.Parse(mark).RootElement.GetProperty("Digest").GetString()+".sim");
Environment.SetEnvironmentVariable("VSLIVE_TEST_WORLD","vs-live-test-hooks");

foreach (bool modsFirst in new[]{true,false})
{
    string world=Id(), order=Id(), how=modsFirst ? "mods end first" : "world saves first";
    var game=new Game(world);
    var mod=game.Open();
    using var smith=await SpecialistTests.Hire("smith",order,90,world);
    await smith.Settle(await smith.NextSmith(order,"gather"),true,4);
    game.Save();
    var autosave=game.Data[Record];
    var saved=new Dictionary<string,byte[]>(game.Data);
    Check(Is(autosave,Pointer(world)),"autosave has the current record");

    // A job finishes as the player quits. Its result is still on the way when the game shuts down.
    var gather=await smith.NextSmith(order,"gather");
    var landing=smith.Settle(gather,true,4);
    game.Quit(mod,modsFirst);
    await landing;
    Check(!Is(game.Data[Record],autosave) && Is(game.Data[Record],Pointer(world)),"quit records the last result, "+how);
    Check(Society.ResidentClock.Engine==null,"quit leaves no engine, "+how);

    // Open it again. The world and its villagers agree.
    var kept=game.Data[Record];
    var next=new Game(world) { Data=game.Data };
    var reopened=next.Open();
    Check(Is(Pointer(world),kept),"reopening keeps the last result, "+how);

    // Open the autosave instead. The job is undone.
    next.Quit(reopened,modsFirst);
    Check(!File.Exists(Generation(world,autosave)),"the autosave's checkpoint was replaced, "+how);
    var old=new Game(world) { Data=saved };
    var older=old.Open();
    Check(Is(Pointer(world),autosave) && old.Told.Count==0,"reopening the autosave goes back, "+how);
    old.Quit(older,modsFirst);
}

{
    // An older save has only the record. Refused, rebuilt, repaired. The world never moves on without its villagers' record.
    string world=Id(), order=Id();
    var game=new Game(world);
    var mod=game.Open();
    using var smith=await SpecialistTests.Hire("smith",order,90,world);
    await smith.Settle(await smith.NextSmith(order,"gather"),true,4);
    game.Save();
    var saved=game.Data[Record];
    string file=Generation(world,saved);
    File.Copy(file,file+".away");
    var gather=await smith.NextSmith(order,"gather");
    await smith.Settle(gather,true,4);
    game.Quit(mod,true);

    var later=Pointer(world);
    var again=new Game(world) { Data=new() { [Record]=saved } };
    var first=again.Open();
    again.Join();
    Check(again.Told.Count==1 && again.Told[0].Contains("missing"),"joining player is told once");
    again.Save();
    Check(Is(again.Data[Record],saved) && Is(Pointer(world),later),"a refused world keeps its record and files");

    var second=again.Rebuild(first);
    Check(again.Told.Count==2 && again.Told[1].Contains("missing"),"a rebuild keeps the refusal and says so");
    again.Save();
    Check(Is(again.Data[Record],saved),"a rebuild does not let a later state in");
    // A rebuilt mod is a second copy of the code in the same process, with its own statics.
    var copy=new System.Runtime.Loader.AssemblyLoadContext("rebuilt").LoadFromAssemblyPath(typeof(Village).Assembly.Location);
    var known=copy.GetType("VillageSample.Society").GetNestedType("ResidentClock",BindingFlags.NonPublic)
        .GetMethod("Problem",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{world});
    Check(copy!=typeof(Village).Assembly && known is string why && why.Contains("missing"),"a separate copy of the code knows of the refusal");

    File.Move(file+".away",file);
    using var back=new Society.Actions(world,smith.Survey.Grant.Terms.Person,order) { Survey=smith.Survey };
    Check((await back.NextSmith(order,"gather")).Offer.Verb=="gather","the next decision restores the save by itself");
    again.Save();
    Check(!Is(again.Data[Record],saved) && Is(again.Data[Record],Pointer(world)),"saving resumes after the repair");

    var third=again.Rebuild(second);
    Check(again.Handlers==3 && again.Told.Count==2,"a rebuild leaves one set of hooks");
    again.Quit(third,true);
}

foreach (string harm in new[]{"damaged","deleted","folder"})
{
    // The checkpoint is lost while the world is open. The save keeps the good one it has.
    string world=Id(), order=Id();
    var game=new Game(world);
    var mod=game.Open();
    using var smith=await SpecialistTests.Hire("smith",order,90,world);
    await smith.Settle(await smith.NextSmith(order,"gather"),true,4);
    game.Save();
    var good=new Dictionary<string,byte[]>(game.Data);
    await Society.ResidentClock.Release();
    string file=Generation(world,good[Record]);
    if (harm=="damaged") File.WriteAllText(file,"damaged");
    else if (harm=="deleted") File.Delete(file);
    else Directory.Delete(Folder(world),true);
    game.Save();
    game.Quit(mod,true);
    Check(Is(game.Data[Record],good[Record]) && Is(game.Data[Content],good[Content]),"a save keeps its good checkpoint, "+harm);
    var next=new Game(world) { Data=game.Data };
    var reopened=next.Open();
    using var back=new Society.Actions(world,smith.Survey.Grant.Terms.Person,order) { Survey=smith.Survey };
    Check(next.Told.Count==0 && (await back.NextSmith(order,"gather")).Offer.Verb=="gather","and opens from it, "+harm);
    next.Quit(reopened,true);
}

{
    // The village code stays out of ordinary worlds.
    var game=new Game(Id(),"My survival world");
    var mod=game.Open();
    game.Join();
    game.Save();
    game.Quit(mod,true);
    Check(game.Data.Count==0 && game.Told.Count==0,"ordinary worlds are untouched");
}

sealed class Game
{
    readonly Dictionary<string,List<Delegate>> events=new();
    readonly ICoreServerAPI api;
    EnumServerRunPhase phase=EnumServerRunPhase.LoadGamePre;
    internal Dictionary<string,byte[]> Data=new();
    internal readonly List<string> Told=new();
    internal int Handlers => new[]{"SaveGameLoaded","GameWorldSave","PlayerNowPlaying"}.Sum(n=>events.GetValueOrDefault(n)?.Count ?? 0);

    internal Game(string world,string name="vs-live-test-hooks") => api=Stand.For<ICoreServerAPI>((method,args)=>method.Name switch
    {
        "get_SavegameIdentifier" => world,
        "get_WorldName" => name,
        "GetData" when method.DeclaringType==typeof(ISaveGame) && !method.IsGenericMethod => Data.GetValueOrDefault((string)args[0]),
        "StoreData" when method.DeclaringType==typeof(ISaveGame) => Data[(string)args[0]]=(byte[])args[1],
        "get_CurrentRunPhase" => phase,
        "get_IsShuttingDown" => phase>=EnumServerRunPhase.Shutdown,
        "BroadcastMessageToAllGroups" => Tell(args[0]),
        "SendMessage" => Tell(args[2]),
        "get_Side" => EnumAppSide.Server,
        var n when n.StartsWith("add_") => Hook(n[4..],h=>h.Add((Delegate)args[0])),
        var n when n.StartsWith("remove_") => Hook(n[7..],h=>h.Remove((Delegate)args[0])),
        _ => Stand.Unset
    });
    object Tell(object text) { Told.Add((string)text); return null; }
    object Hook(string name,Action<List<Delegate>> change)
    {
        if (!events.TryGetValue(name,out var list)) events[name]=list=new();
        change(list);
        return null;
    }
    void Raise(string name,params object[] args) { foreach (var h in events.GetValueOrDefault(name)?.ToArray() ?? []) h.DynamicInvoke(args); }

    internal Village Open()
    {
        var mod=new Village();
        mod.StartServerSide(api);
        phase=EnumServerRunPhase.LoadGame;
        Raise("SaveGameLoaded");
        phase=EnumServerRunPhase.RunGame;
        return mod;
    }
    internal void Join() => Raise("PlayerNowPlaying",new object[]{null});
    internal void Save() => Raise("GameWorldSave");
    internal Village Rebuild(Village old)
    {
        old.Dispose();
        var mod=new Village();
        mod.StartServerSide(api);
        return mod;
    }
    internal void Quit(Village mod,bool modsFirst)
    {
        phase=EnumServerRunPhase.Shutdown;
        if (modsFirst) mod.Dispose();
        Save();
        if (!modsFirst) mod.Dispose();
        mod.Dispose();
    }
}

// Answers what a test sets and returns further stand-ins for everything else.
public class Stand : DispatchProxy
{
    public static readonly object Unset=new();
    System.Func<MethodInfo,object[],object> answer;
    readonly Dictionary<Type,object> made=new();
    public static T For<T>(System.Func<MethodInfo,object[],object> answer) where T : class
    {
        var made=Create<T,Stand>();
        ((Stand)(object)made).answer=answer;
        return made;
    }
    protected override object Invoke(MethodInfo method,object[] args)
    {
        var set=answer(method,args);
        if (!ReferenceEquals(set,Unset)) return set;
        var type=method.ReturnType;
        if (type==typeof(void)) return null;
        if (type.IsValueType) return Activator.CreateInstance(type);
        if (made.TryGetValue(type,out var known)) return known;
        if (type.IsInterface && !type.IsGenericType)
            return made[type]=typeof(Stand).GetMethod(nameof(For)).MakeGenericMethod(type).Invoke(null,new object[]{answer});
        if (type==typeof(CommandArgumentParsers)) return made[type]=new CommandArgumentParsers(For<ICoreServerAPI>(answer));
        return null;
    }
}
