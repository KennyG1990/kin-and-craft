using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace VillageSample
{
    internal sealed partial class ChronicleBook : IDisposable
    {
        readonly ICoreClientAPI capi;
        readonly Func<bool> TryClose;
        GuiComposer SingleComposer;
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

        readonly ChronicleOverlay markers;
        bool breakdown;
        internal ChronicleBook(ICoreClientAPI api,Func<bool> close)
        {
            capi=api;
            TryClose=close;
            markers=new ChronicleOverlay(api);
        }

        internal GuiComposer Compose(GuiComposer made,ElementBounds tabs)
        {
            Leave();
            almanacDay=null;
            page=tab=leaf=focus=0;
            notice="Opening the village records…";
            asked=capi.ElapsedMilliseconds;
            retried=false;
            double scale=Math.Max(.01,RuntimeEnv.GUIScale);
            double zoom=Math.Clamp(Math.Min((capi.Render.FrameWidth/scale-54)/W,(capi.Render.FrameHeight/scale-116)/H),.1,1);
            paper=ElementBounds.Fixed(0,10,W*zoom,H*zoom).FixedUnder(tabs);
            SingleComposer=made.AddStaticCustomDraw(paper,Draw).EndChildElements().Compose();
            if (capi.World?.Player?.Entity is { } player)
            {
                channel=ChronicleChannel.On(player);
                Request();
            }
            return SingleComposer;
        }
        void Request()
        {
            if (channel==null) return;
            var current=channel;
            current.Ask(capi,(snapshot,message)=>{
                if (!ReferenceEquals(channel,current) || SingleComposer==null) return;
                asked=0;
                if (snapshot==null) markers.Hide();
                else if (markers.Active) markers.Show(snapshot);
                view=snapshot;
                notice=message;
                Change(0);
                if (snapshot!=null) channel?.Read(capi);
            });
        }
        internal void Leave()
        {
            channel?.Cancel();
            channel=null;
            view=null;
            targets.Clear();
            asked=0;
            SingleComposer=null;
            paper=null;
        }
        public void Dispose() { Leave(); markers.Dispose(); }
        internal void Update()
        {
            if (SingleComposer==null || channel==null) { asked=0; return; }
            if (asked!=0 && !retried && capi.ElapsedMilliseconds-asked>1500)
            {
                retried=true;
                Request();
            }
            if (asked!=0 && capi.ElapsedMilliseconds-asked>5000)
            {
                asked=0;
                notice="No answer yet. Close the book and try again.";
                SingleComposer?.ReCompose();
            }
        }
        void Change(int chapter,int index=0,int person=0,bool keepDate=false)
        {
            if (!keepDate) almanacDay=null;
            if (tab!=chapter || chapter!=2) breakdown=false;
            tab=chapter;
            page=index;
            focus=person;
            leaf=0;
            SingleComposer?.ReCompose();
        }
        void Turn(int step)
        {
            if (pages>1) Change(tab,(page+step+pages)%pages,keepDate:true);
        }
        internal void OnKeyDown(KeyEvent args)
        {
            if (SingleComposer==null) return;
            int number=args.KeyCode-(int)GlKeys.Number1;
            if (tab==0 && almanacDay.HasValue && (args.KeyCode==(int)GlKeys.Left || args.KeyCode==(int)GlKeys.Right))
                FlipMonth(args.KeyCode==(int)GlKeys.Left ? -1 : 1);
            else if (number>=0 && number<6) Change(number);
            else if (args.KeyCode==(int)GlKeys.Left) Change((tab+5)%6);
            else if (args.KeyCode==(int)GlKeys.Right) Change((tab+1)%6);
            else if (args.KeyCode==(int)GlKeys.PageUp) Turn(-1);
            else if (args.KeyCode==(int)GlKeys.PageDown) Turn(1);
            else return;
            args.Handled=true;
        }
        internal void OnMouseDown(MouseEvent args)
        {
            if (SingleComposer==null || paper==null || paper.InnerWidth<=0 || paper.InnerHeight<=0) return;
            double x=(args.X-paper.renderX)*W/paper.InnerWidth;
            double y=(args.Y-paper.renderY)*H/paper.InnerHeight;
            var hit=targets.LastOrDefault(t=>x>=t.X && x<t.X+t.W && y>=t.Y && y<t.Y+t.H);
            if (hit.Go==null) return;
            args.Handled=true;
            hit.Go();
        }
        ChroniclePerson Who(int id) => view.People.First(p=>p.Ref==id);
        ChroniclePerson[] FamilyIndex() => view.People.OrderByDescending(p=>view.Links.Any(l=>l.From==p.Ref))
            .ThenByDescending(p=>p.Present).ThenBy(p=>p.Name).ToArray();
        static string Trade(string duty) => duty switch
        {
            null or "" => "No trade recorded", "home" => "At home",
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
