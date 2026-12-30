using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VillageSample
{
    // #286. The hiring board: who the village looks for, and for the founder a new notice. Everything is picked from lists.
    internal sealed class BoardWindow : GuiDialog
    {
        const int Wide=640, Label=190, Row=36, Button=130;
        readonly CairoFont small=CairoFont.WhiteDetailText(), normal=CairoFont.WhiteSmallText();
        Site at; Crowd crowd; TraitList traits; float check; string drawn;
        // What is picked now. It stays while the window is drawn again.
        string trade="", sex=""; string[] must=Array.Empty<string>(), never=Array.Empty<string>(); int count=1;
        bool writing;           // Many notices and a new one do not fit on a small screen together.
        float sent, waited;     // For how many seconds they still wait for an answer to a new notice, and how long they waited for any.
        const int Together=3;

        internal BoardWindow(ICoreClientAPI api) : base(api) { }
        public override string ToggleKeyCombinationCode => null;
        MapChannel Channel => MapChannel.On(capi.World.Player.Entity);
        BoardReply Reply => Channel.Board;

        internal void Open(Site at)
        {
            if (IsOpened()) return;
            this.at=at;
            traits=Resident.Traits(capi); crowd??=new(traits);
            Fresh();
            Channel.Read(capi,new(at),true);
            Compose(); TryOpen();
        }

        void Fresh() => (trade,sex,must,never,count,writing,sent,waited)=("","",Array.Empty<string>(),Array.Empty<string>(),1,false,0,0);
        static string Say(string key,params object[] with) => Lang.Get("kinandcraft:board-"+key,with);
        static string Trait(string code) => Lang.Get("kinandcraft:trait-"+code);
        static string Capital(string text) => text=="" ? text : char.ToUpper(text[0])+text[1..];

        internal static string Text(Posting p) => string.Join(", ",new[] {p.Duty=="" ? Say("anybody") : Capital(Duties.Role(p.Duty) ?? p.Duty)}
            .Concat(p.Sex=="" ? Array.Empty<string>() : new[] {Say(p.Sex)}).Concat(p.Must.Select(Small)).Concat(p.Never.Select(t=>Say("not",Small(t)))))+"."+(p.Count>1 ? " "+Say("people",p.Count) : "");
        static string Small(string trait) => Trait(trait) is { Length: >0 } text ? char.ToLower(text[0])+text[1..] : trait;

        // A notice may be read at night. Nobody sets out until daylight.
        internal static double UntilTravel(double now,double day,double delay)
        {
            if (!(day>0) || now<0 || delay<0 || !double.IsFinite(day) || !double.IsFinite(now+delay))
                return delay;
            var ready=now+delay;
            if (Arrivals.Light(ready,day)) return delay;
            double dawn=day*.25, hour=ready%day;
            return delay+(hour<dawn ? dawn-hour : day-hour+dawn);
        }
        string When(double hours)
        {
            double day=capi.World.Calendar.HoursPerDay;
            hours=UntilTravel(capi.World.Calendar.TotalHours,day,hours);
            return hours<=.5 ? Say("soon") : hours<=1.5 ? Say("hour") : hours<1.5*day ? Say("hours",Math.Round(hours)) : Say("days",Math.Round(hours/day));
        }
        string When(BoardNote note) => note.Who!=null ? Say("here",note.Who) : When(Math.Max(0,note.Notice.Ready-capi.World.Calendar.TotalHours));
        Posting Picked => new("",trade,sex,must,never,count);

        void Compose()
        {
            string now=Shown();
            if (sent>0 && now!=drawn && Reply?.Problem is not ("unclear" or "nobody" or "many")) Fresh(); // It is up.
            drawn=now; sent=0;
            var background=ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            background.BothSizing=ElementSizing.FitToChildren;
            var c=capi.Gui.CreateCompo("hiringboard",ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle)).AddShadedDialogBG(background)
                .AddDialogTitleBar(Reply?.Village is { } village ? Say("title",village) : Say("name"),()=>TryClose()).BeginChildElements(background);
            double y=34;
            void Line(string text,CairoFont font,double from=0,double wide=Wide,string key=null)
            {
                double high=capi.Gui.Text.GetMultilineTextHeight(font,text,GuiElement.scaled(wide))/RuntimeEnv.GUIScale+4;
                if (key==null) c.AddStaticText(text,font,ElementBounds.Fixed(from,y,wide,high)); else c.AddDynamicText(text,font,ElementBounds.Fixed(from,y,wide,high),key);
                y+=high;
            }
            if (Reply is not { } reply) Line(Say(waited>5 ? "rest" : "look"),normal);
            else
            {
                if (reply.Problem!=null) { Line(Say("no-"+reply.Problem),normal); y+=8; }
                if (reply.Village!=null && reply.Notes.Length==0) Line(Say("empty"),normal);
                bool form=reply.Mine && reply.Notes.Length<Posting.Most;
                if (reply.Notes.Length<=Together || !form) writing=false;
                foreach (var note in writing ? Array.Empty<BoardNote>() : reply.Notes)
                {
                    double top=y;
                    Line(Text(note.Notice),normal,0,Wide-Button-14);
                    Line(When(note),small,0,Wide-Button-14,"arrival-"+note.Notice.Id);
                    if (reply.Mine) c.AddSmallButton(Say("down"),()=>{ Channel.Read(capi,new(at,Down:note.Notice.Id)); return true; },ElementBounds.Fixed(Wide-Button,top,Button,24),EnumButtonStyle.Small,"down"+Array.IndexOf(reply.Notes,note));
                    y=Math.Max(y,top+30)+8;
                }
                if (form && reply.Notes.Length>Together)
                {
                    c.AddSmallButton(Say(writing ? "all" : "another"),()=>{ writing=!writing; capi.Event.EnqueueMainThreadTask(()=>{ if (IsOpened()) Compose(); },"hiringboard"); return true; },
                        ElementBounds.Fixed(0,y+4,Label+60,28),EnumButtonStyle.Small,"another");
                    y+=40;
                }
                if (form && (writing || reply.Notes.Length<=Together))
                {
                    y+=10; Line(Say("new"),normal.Clone().WithWeight(Cairo.FontWeight.Bold)); y+=4;
                    void Pick(string key,string[] values,string[] names,int now,Action<string> chosen)
                    {
                        c.AddStaticText(Say(key),small,ElementBounds.Fixed(0,y+6,Label,22));
                        var place=ElementBounds.Fixed(Label,y,Wide-Label,28);
                        if (chosen!=null) c.AddDropDown(values,names,now,(value,_)=>{ chosen(value); Weigh(); },place,normal,key);
                        else c.AddMultiSelectDropDown(values,names,-1,(_,_)=>Weigh(),place,key);
                        y+=Row;
                    }
                    var trades=(reply.Trades ?? Arrivals.Trades).Where(t=>Duties.Role(t)!=null).Prepend("").ToArray();
                    Pick("trade",trades,trades.Select(t=>t=="" ? Say("any") : Capital(Duties.Role(t))).ToArray(),Array.IndexOf(trades,trade),v=>trade=v);
                    var sexes=Posting.Sexes.Prepend("").ToArray();
                    Pick("sex",sexes,sexes.Select(s=>s=="" ? Say("either") : Capital(Say(s))).ToArray(),Array.IndexOf(sexes,sex),v=>sex=v);
                    var all=Posting.All(traits);
                    Pick("must",all,all.Select(Trait).ToArray(),-1,null);
                    Pick("never",all,all.Select(Trait).ToArray(),-1,null);
                    var many=Enumerable.Range(1,Posting.People).Select(n=>n.ToString()).ToArray();
                    Pick("count",many,many,count-1,v=>count=int.Parse(v));
                    c.AddDynamicText("",small,ElementBounds.Fixed(0,y+6,Wide-Button-14,40),"when");
                    c.AddSmallButton(Say("up"),()=>
                    {
                        // Only once, however often somebody clicks.
                        if (Wrong==null && sent<=0) { sent=5; Channel.Read(capi,new(at,Picked)); Weigh(); }
                        return true;
                    },ElementBounds.Fixed(Wide-Button,y,Button,28),EnumButtonStyle.Normal,"up");
                    y+=48;
                }
            }
            c.AddSmallButton(Lang.Get("general-close"),TryClose,ElementBounds.Fixed(EnumDialogArea.RightFixed,0,y+8,0,0).WithFixedPadding(20,4));
            SingleComposer=c.EndChildElements().Compose();
            SingleComposer.GetDropDown("must")?.SetSelectedValue(must);
            SingleComposer.GetDropDown("never")?.SetSelectedValue(never);
            Weigh();
        }

        // Why this cannot be asked for, or null.
        string Wrong => must.Length>TraitList.Most || never.Length>TraitList.Most ? "four" : must.Intersect(never).Any() || double.IsInfinity(crowd.Hours(Picked)) ? "nobody" : null;

        // Says how long it takes to find somebody like that.
        void Weigh()
        {
            if (SingleComposer?.GetDropDown("must") is not { } like) return;
            // The mouse wheel can pick the same one twice.
            must=like.SelectedValues.Distinct().ToArray(); never=SingleComposer.GetDropDown("never").SelectedValues.Distinct().ToArray();
            SingleComposer.GetDynamicText("when").SetNewText(Wrong is { } no ? Say("no-"+no) : When(crowd.Hours(Picked)));
            SingleComposer.GetButton("up").Enabled=Wrong==null && sent<=0;
        }

        string Shown() => Reply is { } r ? string.Join("|",r.Notes.Select(n=>n.Notice.Id+n.Notice.Count+":"+n.Who).Prepend(r.Village+r.Mine+r.Problem)) : waited>5 ? "rest" : "";
        // Update the times without rebuilding the form or touching an outstanding request.
        void RefreshTimes()
        {
            if (Reply is not { } reply || SingleComposer==null || Shown()!=drawn) return;
            if (!writing)
                foreach (var note in reply.Notes)
                    SingleComposer.GetDynamicText("arrival-"+note.Notice.Id)?.SetNewText(When(note));
            if (SingleComposer.GetDropDown("must")!=null)
                SingleComposer.GetDynamicText("when")?.SetNewText(Wrong is { } no ? Say("no-"+no) : When(crowd.Hours(Picked)));
        }

        bool Picking => new[] {"trade","sex","must","never","count"}.Any(k=>SingleComposer?.GetElement(k) is GuiElementDropDown { listMenu.IsOpened: true });

        public override void OnFinalizeFrame(float dt)
        {
            base.OnFinalizeFrame(dt);
            if (!IsOpened()) return;
            var me=capi.World.Player.Entity.Pos;
            if (me.Dimension!=at.Dimension || me.SquareDistanceTo(at.X+.5,at.Y,at.Z+.5)>100) { TryClose(); return; }
            if (Reply==null) waited+=dt;
            if (sent>0 && (sent-=dt)<=0) Weigh(); // No answer. They can try again.
            if ((check+=dt)>2) { check=0; RefreshTimes(); Channel.Read(capi,new(at)); }
            if (Shown()!=drawn && !Picking) capi.Event.EnqueueMainThreadTask(()=>{ if (IsOpened()) Compose(); },"hiringboard");
        }
    }
}
