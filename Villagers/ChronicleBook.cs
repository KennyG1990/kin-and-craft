using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace VillageSample
{
    internal sealed partial class ChronicleBook : GuiDialog
    {
        const string Key="kinandcraft-chronicle";
        const int W=780,H=460;
        static readonly string[] Chapters={"History","Families","Census","Memorials"};
        ChronicleChannel channel;
        ChronicleView view;
        string notice;
        int tab, page, pages, focus, leaf;
        long asked;
        bool retried;
        ElementBounds paper;
        readonly List<(double X,double Y,double W,double H,Action Go)> targets=new();

        internal ChronicleBook(ICoreClientAPI api) : base(api)
        {
            if (api.Input.GetHotKeyByCode(Key)==null)
            {
                bool taken=api.Input.HotKeys.Values.Any(k=>k.CurrentMapping is { } m &&
                    m.KeyCode==(int)GlKeys.J && m.Ctrl && !m.Shift && !m.Alt);
                api.Input.RegisterHotKey(Key,"Village Chronicle",taken ? GlKeys.Unknown : GlKeys.J,
                    HotkeyType.GUIOrOtherControls,false,true);
            }
            api.Input.SetHotKeyHandler(Key,_=>{
                api.Event.EnqueueMainThreadTask(Toggle,"toggle-chronicle");
                return true;
            });
            api.ChatCommands.Create("chronicle").WithDescription("Read the Village Chronicle.")
                .HandleWith(_=>{
                    api.Event.EnqueueMainThreadTask(()=>TryOpen(),"open-chronicle");
                    return Vintagestory.API.Common.TextCommandResult.Success();
                });
        }
        public override string ToggleKeyCombinationCode => Key;

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            almanacDay=null;
            page=tab=leaf=focus=0;
            notice="Opening the village records…";
            asked=capi.ElapsedMilliseconds;
            retried=false;
            double zoom=Math.Min(1,Math.Min((capi.Render.FrameWidth-20.0)/W,(capi.Render.FrameHeight-20.0)/H)/RuntimeEnv.GUIScale);
            paper=ElementBounds.Fixed(0,0,W*zoom,H*zoom);
            SingleComposer=capi.Gui.CreateCompo(Key,ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle))
                .AddStaticCustomDraw(paper,Draw).Compose();
            channel=ChronicleChannel.On(capi.World.Player.Entity);
            Request();
        }
        void Request()
        {
            channel.Ask(capi,(snapshot,message)=>{
                if (!IsOpened()) return;
                asked=0;
                view=snapshot;
                notice=message;
                Change(0);
            });
        }
        public override void OnGuiClosed()
        {
            channel?.Cancel();
            channel=null;
            view=null;
            targets.Clear();
            base.OnGuiClosed();
        }
        public override void OnRenderGUI(float dt)
        {
            if (asked!=0 && !retried && capi.ElapsedMilliseconds-asked>1500)
            {
                retried=true;
                Request();
            }
            if (asked!=0 && capi.ElapsedMilliseconds-asked>5000)
            {
                asked=0;
                notice="No answer yet. Close the book and try again.";
                SingleComposer.ReCompose();
            }
            base.OnRenderGUI(dt);
        }
        void Change(int chapter,int index=0,int person=0,bool keepDate=false)
        {
            if (!keepDate) almanacDay=null;
            tab=chapter;
            page=index;
            focus=person;
            leaf=0;
            SingleComposer.ReCompose();
        }
        void Turn(int step)
        {
            if (pages>1) Change(tab,(page+step+pages)%pages,keepDate:true);
        }
        public override void OnKeyDown(KeyEvent args)
        {
            int number=args.KeyCode-(int)GlKeys.Number1;
            if (tab==0 && almanacDay.HasValue && (args.KeyCode==(int)GlKeys.Left || args.KeyCode==(int)GlKeys.Right))
                FlipMonth(args.KeyCode==(int)GlKeys.Left ? -1 : 1);
            else if (number>=0 && number<4) Change(number);
            else if (args.KeyCode==(int)GlKeys.Left) Change((tab+3)%4);
            else if (args.KeyCode==(int)GlKeys.Right) Change((tab+1)%4);
            else if (args.KeyCode==(int)GlKeys.PageUp) Turn(-1);
            else if (args.KeyCode==(int)GlKeys.PageDown) Turn(1);
            else { base.OnKeyDown(args); return; }
            args.Handled=true;
        }
        public override void OnMouseDown(MouseEvent args)
        {
            double x=(args.X-paper.renderX)*W/paper.InnerWidth;
            double y=(args.Y-paper.renderY)*H/paper.InnerHeight;
            var hit=targets.LastOrDefault(t=>x>=t.X && x<t.X+t.W && y>=t.Y && y<t.Y+t.H);
            if (hit.Go==null) { base.OnMouseDown(args); return; }
            args.Handled=true;
            hit.Go();
        }
        ChroniclePerson Who(int id) => view.People.First(p=>p.Ref==id);
        ChroniclePerson[] FamilyIndex() => view.People.OrderByDescending(p=>view.Links.Any(l=>l.From==p.Ref))
            .ThenByDescending(p=>p.Present).ThenBy(p=>p.Name).ToArray();
        static string Trade(string duty) => duty switch
        {
            "" => "No trade recorded", "home" => "At home",
            _ => System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(Duties.Role(duty) ?? duty)
        };
        string Date(double hour) => $"Day {Math.Floor(hour/view.Day)+1:0}";
        static string Stage(ChroniclePerson p) => p.Stage switch
        {
            Family.Baby => "Baby", Family.Small => "Young child", Family.Older => "Older child",
            _ => Trade(p.Role)
        };
    }
}
