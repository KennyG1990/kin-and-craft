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
                    var book=api.Gui.OpenedGuis.FirstOrDefault(g=>g.ToggleKeyCombinationCode=="kinandcraft-chronicle");
                    if (book==null) return TextCommandResult.Success("Closed.");
                    object Field(string key)=>book.GetType().GetField(key,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(book);
                    string op=(string)args[0];
                    if (op=="click")
                    {
                        var bounds=(ElementBounds)Field("paper");
                        int x=(int)(bounds.renderX+(int)args[1]*bounds.InnerWidth/780);
                        int y=(int)(bounds.renderY+(int)args[2]*bounds.InnerHeight/460);
                        var ev=new MouseEvent(x,y,EnumMouseButton.Left,0);
                        book.OnMouseDown(ev);
                        book.OnMouseUp(new MouseEvent(x,y,EnumMouseButton.Left,0));
                        if (!ev.Handled) return TextCommandResult.Error("Missed the book.");
                    }
                    else if (Enum.TryParse<GlKeys>(op,out var key)) book.OnKeyDown(new KeyEvent {KeyCode=(int)key});
                    var view=Field("view");
                    object Read(object item,string name)=>item.GetType().GetProperty(name).GetValue(item);
                    int Count(string name)=>view==null ? -1 : ((Array)Read(view,name)).Length;
                    int Matching(string name,string field,object test)=>view==null ? -1 :
                        ((Array)Read(view,name)).Cast<object>().Count(e=>Equals(Read(e,field),test));
                    long day=Field("almanacDay") is long selected ? selected : -1L;
                    int dated=day<0 || view==null ? 0 : ((Array)Read(view,"Lines")).Cast<object>()
                        .Count(e=>(long)Math.Floor((double)Read(e,"Hour")/(double)Read(view,"Day"))==day);
                    return TextCommandResult.Success($"Chronicle tab {Field("tab")} page {Field("page")} selected {Field("focus")} people {Count("People")} links {Count("Links")} lines {Count("Lines")} present {Matching("People","Present",true)} deaths {Matching("Lines","Kind","death")} births {Matching("Lines","Kind","birth")} date {day} dated {dated}");
                });
        }
    }
}
