using System;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace ChronicleTrial
{
    // Stable VS Live exposes the registered hotkey, but not individual keys and clicks.
    // Exercise the same GuiDialog handlers as the player. No game-state setters.
    public class Probe : ModSystem
    {
        public override void StartClientSide(ICoreClientAPI api)
        {
            var parsers=api.ChatCommands.Parsers;
            api.ChatCommands.Create("testchronicle").WithDescription("Read the active book or use a book control.")
                .WithArgs(parsers.Word("operation"),parsers.OptionalInt("x",-1),parsers.OptionalInt("y",-1))
                .HandleWith(args=>{
                    // The native first-run hint captures K before hotkey dispatch. VS Live
                    // sends down and up together, so hold it here only in a disposable trial.
                    if ((string)args[0]=="intro" && api.Gui.OpenedGuis.All(g=>g.ToggleKeyCombinationCode!="village"))
                    {
                        var world=api.World;
                        var down=world.GetType().GetMethod("OnKeyDown",new[]{typeof(KeyEvent)});
                        var up=world.GetType().GetMethod("OnKeyUp",new[]{typeof(KeyEvent)});
                        if (down==null || up==null) return TextCommandResult.Error("No client keyboard.");
                        object[] Key()=>new object[]{new KeyEvent {KeyCode=(int)GlKeys.K}};
                        api.Event.RegisterCallback(_=>up.Invoke(world,Key()),1750);
                        down.Invoke(world,Key());
                        return TextCommandResult.Success("Holding K.");
                    }
                    var window=api.Gui.OpenedGuis.SingleOrDefault(g=>g.ToggleKeyCombinationCode=="village");
                    if (window==null)
                    {
                        var active=api.Gui.OpenedGuis.Where(g=>g.Focused || g.CaptureAllInputs() || g.ShouldReceiveKeyboardEvents())
                            .Select(g=>g.GetType().Name);
                        return TextCommandResult.Success("Closed. Input dialogs "+string.Join(", ",active));
                    }
                    var tabs=(GuiElementHorizontalTabs)window.SingleComposer.GetElement("tabs");
                    if ((string)args[0]=="section")
                    {
                        int to=(int)args[1];
                        if (to>=0 && to<=5) tabs.SetValue(to);
                        var rect=window.SingleComposer.Bounds;
                        int width=(int)Math.Ceiling(rect.OuterWidth), height=(int)Math.Ceiling(rect.OuterHeight);
                        bool fits=width<=api.Render.FrameWidth && height<=api.Render.FrameHeight;
                        return TextCommandResult.Success($"Chronicle tab {tabs.activeElement} width {width} height {height} fits {(fits ? 1 : 0)}");
                    }
                    if (tabs.activeElement!=5) return TextCommandResult.Error("Not the Chronicle page.");
                    var book=window.GetType().GetField("chronicle",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(window);
                    object Field(string key)=>book.GetType().GetField(key,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(book);
                    string op=(string)args[0];
                    if (op=="click")
                    {
                        var bounds=(ElementBounds)Field("paper");
                        int x=(int)(bounds.renderX+(int)args[1]*bounds.InnerWidth/780);
                        int y=(int)(bounds.renderY+(int)args[2]*bounds.InnerHeight/460);
                        var ev=new MouseEvent(x,y,EnumMouseButton.Left,0);
                        window.OnMouseDown(ev);
                        window.OnMouseUp(new MouseEvent(x,y,EnumMouseButton.Left,0));
                        if (!ev.Handled) return TextCommandResult.Error("Missed the book.");
                    }
                    else if (Enum.TryParse<GlKeys>(op,out var key)) window.OnKeyDown(new KeyEvent {KeyCode=(int)key});
                    var view=Field("view");
                    object Read(object item,string name)=>item.GetType().GetProperty(name).GetValue(item);
                    int Count(string name)=>view==null ? -1 : ((Array)Read(view,name)).Length;
                    int Matching(string name,string field,object test)=>view==null ? -1 :
                        ((Array)Read(view,name)).Cast<object>().Count(e=>Equals(Read(e,field),test));
                    if (op=="kin")
                    {
                        // No writes to game records. Exercise the same two-hop relationship reader
                        // with an explicit three-generation graph and a separate foster edge.
                        var type=book.GetType().Assembly.GetType("VillageSample.ChronicleLink");
                        object Edge(int from,int to,string how)=>Activator.CreateInstance(type,from,to,how);
                        var graph=Array.CreateInstance(type,5);
                        int pos=0;
                        foreach (var e in new[]{Edge(1,2,"Mother"),Edge(2,3,"Father"),Edge(3,2,"Child"),
                            Edge(2,1,"Child"),Edge(1,4,"Taken in by")}) graph.SetValue(e,pos++);
                        var kin=book.GetType().GetMethod("Kin",BindingFlags.NonPublic|BindingFlags.Static);
                        bool Has(int from,int to,string role)=>((Array)kin.Invoke(null,new object[]{graph,from}))
                            .Cast<object>().Any(e=>(int)Read(e,"To")==to && (string)Read(e,"Relation")==role);
                        if (!Has(1,3,"Grandparent") || !Has(3,1,"Grandchild") || !Has(1,4,"Taken in by") ||
                            Has(1,4,"Mother") || Has(1,1,"Grandparent")) return TextCommandResult.Error("kin failure");
                    }
                    if (op=="inspect" && view!=null)
                    {
                        var sites=((Array)Read(view,"Sites")).Cast<object>().ToArray();
                        var overlay=Field("markers");
                        object Overlay(string name)=>overlay.GetType().GetProperty(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(overlay);
                        int count=sites.Sum(s=>((Array)Read(s,"Cells")).Length);
                        return TextCommandResult.Success($"Chronicle tab {Field("tab")} projects {sites.Length} doors {sites.Count(s=>(bool)Read(s,"Entrance"))} missing {count} flags {Overlay("Flags")} blocks {Overlay("Blocks")} previous {Read(view,"Previous")} entered {Read(view,"Entered")} left {Read(view,"Left")} fresh {Matching("Lines","Fresh",true)} builds {Matching("Lines","Kind","build")} sightings {Matching("Lines","Kind","sighting")} commissions {Matching("Lines","Kind","commission")} seal {Read(view,"Seal")} homes {((Array)Read(view,"People")).Cast<object>().Select(p=>(int)Read(p,"Home")).Where(h=>h>0).Distinct().Count()}");
                    }
                    long day=Field("almanacDay") is long selected ? selected : -1L;
                    int dated=day<0 || view==null ? 0 : ((Array)Read(view,"Lines")).Cast<object>()
                        .Count(e=>(long)Math.Floor((double)Read(e,"Hour")/(double)Read(view,"Day"))==day);
                    return TextCommandResult.Success($"Chronicle tab {Field("tab")} page {Field("page")} selected {Field("focus")} people {Count("People")} links {Count("Links")} lines {Count("Lines")} present {Matching("People","Present",true)} deaths {Matching("Lines","Kind","death")} births {Matching("Lines","Kind","birth")} date {day} dated {dated}");
                });
        }
    }
}
