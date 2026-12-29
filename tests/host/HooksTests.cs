using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.API.Common.Entities;
using Vintagestory.Common;
using Vintagestory.Server;
using VillageSample;

// #147. The game's own order matters: on quit it disposes mods first and saves the world after.
// This drives the real mod class through that order with a stand-in server.
void Check(bool ok,string what) { if (!ok) throw new Exception(what); Console.WriteLine("PASS "+what); }
// #722. Duckcrest, section 32. The mine heads south, the wall is one block east.
{
    var shaft=new Shaft(new Cell(0,0,0),0,1,7,16);
    var wall=Plan.Read("""{"name":"wall","signs":{"D":"wall"},"levels":[[".D"]],"ground":["#."],"exit":[0,0,0],"way":"here"}""");
    bool Over(Plan plan) => Membership.WallWork(plan,plan.Space.ToArray()).Any(shaft.Below);
    Check(wall.Space.Any(shaft.Below) && !Over(wall),"a wall can start beside a shaft at its walking entrance");
    foreach (string role in new[] {"wall","earth","dig"})
        Check(Over(wall.With(new[] {new Piece(shaft.Mouth,role)})),role+" at the mine mouth stays blocked");
    Check(Over(wall.With(new[] {new Piece(shaft.At(4) with {Y=2},"wall")})) &&
          !Over(wall.With(new[] {new Piece(shaft.At(4) with {Y=3},"wall")})),"a wall still needs four solid blocks above the tunnel");
}
Check(Resident.AtRim(.535,0,-.071) && Resident.AtRim(-.071,0,-.535),"a short step from the firepit rim can reach a neighbouring centre");
Check(!Resident.AtRim(1,0,0) && !Resident.AtRim(.535,.125,0) && !Resident.AtRim(.55,0,.55),"no rim step from the middle, across a height change or diagonally");
{
    var usual = typeof(Resident).GetMethod("Usual", BindingFlags.Static | BindingFlags.NonPublic);
    Check((bool)usual.Invoke(null, new object[] { "The small house still needs 6 logs" }), "#535 builder missing-materials message is usual");
    Check(!(bool)usual.Invoke(null, new object[] { "Unexpected building step" }), "#535 unexpected builder fault still warns");
}
string Id() => Guid.NewGuid().ToString("N");
string Folder(string world) => Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"),"residents",
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(world)))[..24]);
byte[] Pointer(string world) => File.ReadAllBytes(Path.Combine(Folder(world),"latest.json"));
{
    // #269. A server finds out at the start whether the simulation runs.
    string home=Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"), bad=Path.Combine(Path.GetTempPath(),"village-"+Guid.NewGuid().ToString("N"));
    Check(await Society.Try()==null && Society.Trouble==null,"a simulation that runs is no news");
    Environment.SetEnvironmentVariable("VILLAGE_SOCIETY_HOME",bad);
    Check((await Society.Try()).Contains("missing"),"one that is not there is told");
    Directory.CreateDirectory(Path.Combine(bad,"engine"));
    File.WriteAllText(Path.Combine(bad,"engine","SocietySim.Cli.exe"),"no program");
    Check(await Society.Try() is { Length: >0 } && Society.Trouble!=null,"and one that the computer does not start: "+Society.Trouble);
    Directory.Delete(bad,true);
    Environment.SetEnvironmentVariable("VILLAGE_SOCIETY_HOME",home);
    Check(await Society.Try()==null && Society.Trouble==null,"until it runs again");
}
bool Is(byte[] a,byte[] b) => a!=null && b!=null && a.AsSpan().SequenceEqual(b);
const string Record="kinandcraft:simulation", Content="kinandcraft:checkpoint";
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
    // A trial never touches another world.
    var game=new Game(Id(),"My survival world");
    var mod=game.Open();
    game.Join();
    game.Save();
    game.Quit(mod,true);
    Check(game.Data.Count==0 && game.Told.Count==0,"a trial leaves other worlds alone");
}

// #254. From here on as somebody plays it: no trial, and a world with a name of its own.
Environment.SetEnvironmentVariable("VSLIVE_TEST_WORLD",null);
{
    string world=Id(), order=Id();
    var game=new Game(world,"My survival world");
    var mod=game.Open();
    game.Join();
    game.Save();
    game.Quit(mod,true);
    Check(game.Data.Count==0 && game.Told.Count==0 && !Directory.Exists(Folder(world)),"a world without a village stays as it is");

    // Villagers live there, and the save remembers them.
    var next=new Game(world,"My survival world") { Data=new(game.Data) };
    var lived=next.Open();
    using var smith=await SpecialistTests.Hire("smith",order,90,world);
    await smith.Settle(await smith.NextSmith(order,"gather"),true,4);
    next.Quit(lived,true);
    Check(Is(next.Data[Record],Pointer(world)),"an ordinary world keeps its villagers");

    // Back to the copy from before the village. Nobody remembers what never happened there.
    var later=Pointer(world);
    var before=new Game(world,"My survival world");
    var back=before.Open();
    Check(!Is(Pointer(world),later) && before.Told.Count==0,"an older copy without a village has no villagers");
    before.Quit(back,true);
    var again=new Game(world,"My survival world") { Data=next.Data };
    var there=again.Open();
    Check(Is(Pointer(world),later) && again.Told.Count==0,"and the newer one still has them");
    again.Quit(there,true);
}

{
    // Switched off by the owner of the server.
    string world=Id();
    var game=new Game(world,"My survival world") { Off=true };
    var mod=game.Open();
    game.Join();
    game.Save();
    Check(!Settings.Here(null) && Villages.Of(game.Api)?.Founded.Any()!=true,"nobody lives in a world where they are switched off");
    game.Quit(mod,true);
    Check(game.Data.Count==0,"and nothing is written there");
}

{
    // #256. The rights of a founder who is away: their own, and never more.
    // The game's own classes, without a running server behind them.
    object Bare(Type type,params (string Field,object Value)[] set)
    {
        var made=System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        foreach (var (name,value) in set)
        {
            FieldInfo field=null;
            for (var t=type;field==null && t!=null;t=t.BaseType) field=t.GetFields(BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.DeclaredOnly).FirstOrDefault(f=>f.Name==name || f.Name==$"<{name}>k__BackingField");
            (field ?? throw new Exception("no "+name)).SetValue(made,value ?? Activator.CreateInstance(field.FieldType)); // Nothing given is an empty one.
        }
        return made;
    }
    var crew=new PlayerRole { Code="crew", PrivilegeLevel=1, Privileges=new() { Privilege.useblock, Privilege.buildblocks, Privilege.useblockseverywhere } };
    var data=new ServerPlayerData { PlayerUID="founder", RoleCode="crew", LastKnownPlayername="Founder" };
    data.PlayerGroupMemberShips[7]=new() { GroupUid=7 };
    var console=Bare(typeof(ServerMain).GetField("ServerConsoleClient",BindingFlags.Instance|BindingFlags.NonPublic).FieldType,("worlddata",ServerWorldPlayerData.CreateNew("console","console")));
    var server=(ServerMain)Bare(typeof(ServerMain),("PlayersByUid",null),("Clients",null),("ServerConsoleClient",console),
        ("Config",Bare(typeof(ServerConfig),("DefaultRole",crew),("Roles",new List<PlayerRole> { crew }),("RolesByCode",new Dictionary<string,PlayerRole> { ["crew"]=crew }))));
    server.PlayerDataManager=(PlayerDataManager)Bare(typeof(PlayerDataManager),("server",server),("PlayerDataByUid",new Dictionary<string,ServerPlayerData> { ["founder"]=data }));
    typeof(ServerMain).GetField("api",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(server,Bare(typeof(ServerCoreAPI),("server",server)));
    IWorldAccessor world=server;
    Check(Founder.Of(world,"stranger",0)==null && Founder.Of(world,"",0)==null,"nobody stands in for somebody unknown");
    Founder.Make(world,"founder","Founder",0); // Says why, when it cannot be done.
    var away=Founder.Of(world,"founder",0);
    Check(away?.PlayerUID=="founder" && away.Entity.Alive && away.WorldData.CurrentGameMode==EnumGameMode.Survival && away.Groups.Single().GroupUid==7 && away.Role==crew,"a founder who is away still has their own rights");
    Check(away.HasPrivilege(Privilege.buildblocks) && !away.HasPrivilege(Privilege.controlserver),"with the privileges of their role");
    var claim=new LandClaim { OwnedByPlayerUid="founder" };
    Check(claim.TestPlayerAccess(away,EnumBlockAccessFlags.BuildOrBreak)==EnumPlayerAccessResult.OkOwner,"on their own claim");
    claim.OwnedByPlayerUid="somebody else";
    Check(claim.TestPlayerAccess(away,EnumBlockAccessFlags.BuildOrBreak)==EnumPlayerAccessResult.Denied,"not on the claim of somebody else");
    ((IServerPlayerData)data).DeniedPrivileges.Add(Privilege.buildblocks);
    Check(!away.HasPrivilege(Privilege.buildblocks),"and a denial counts at once");
    Check(!Founder.Here(away) && server.PlayersByUid.Count==0,"and the game does not take them for somebody who plays");
    // #267, #272. An admin who builds in creative mode, somewhere else.
    var admin=(ServerPlayer)Founder.Make(world,"founder","Founder",0);
    ((ServerWorldPlayerData)admin.WorldData).GameMode=EnumGameMode.Creative;
    admin.Entity.Pos.SetPos(900,3,900);
    server.PlayersByUid["founder"]=admin;
    var worker=new Resident { World=world };
    worker.Pos.SetPos(10.5,3,20.5);
    var beside=Founder.Beside(worker,"founder");
    Check(ReferenceEquals(beside,away) && beside.WorldData.CurrentGameMode==EnumGameMode.Survival,"villagers never act with what their founder may do in creative mode");
    Check(beside.Entity.Pos.X==10.5 && beside.Entity.Pos.Z==20.5 && admin.Entity.Pos.X==900,"and whoever stands in for them is where the villager works");
    Check(beside.Entity.World==world && beside.Entity.Api==world.Api,"in the same world, which recipes ask for");
}

sealed class Game
{
    internal bool Off; // The settings file says so.
    internal ICoreServerAPI Api => api;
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
        "LoadModConfig" when Off => new Settings { Enabled=false },
        "GetOrCreateDataPath" => Path.GetTempPath(),
        "GetMany" when method.DeclaringType==typeof(IAssetManager) => new List<IAsset>(),
        "get_Mods" when method.DeclaringType==typeof(IModLoader) => Array.Empty<Mod>(),
        "get_EntityTypes" => new List<EntityProperties>(), // Nobody hunts anybody here.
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
