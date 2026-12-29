using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace VillageSample
{
    // #546. The page with everybody's day: one row for each person, one field for each hour. A click or a drag paints.
    internal sealed class DayPage
    {
        internal const int Wide=660;
        internal const int Head=54, Foot=22, Row=25, Names=150, Cell=21; // The brushes and the hours are above the rows.
        readonly ICoreClientAPI api; readonly Action again; readonly Func<IEnumerable<Resident>> people;
        internal TimeFor Brush=TimeFor.Work;
        internal long Chosen; internal int First;
        string drawn, typed=""; float wait;
        // What was sent and has not come back yet, so that the colour does not jump.
        readonly Dictionary<long,(string Day,long Until)> sent=new();

        internal DayPage(ICoreClientAPI api,Action again,Func<IEnumerable<Resident>> people) { this.api=api; this.again=again; this.people=people; }
        internal static string Say(string key,params object[] with) => Lang.Get("kinandcraft:day-"+key,with);
        MapChannel Channel => MapChannel.On(api.World.Player.Entity);
        internal bool May => Channel.Affairs?.May(Right.Days)==true;
        internal Resident[] People => people().Where(r=>Duties.Training(r.Read("trade"))!=null).ToArray();
        internal Resident One => People.FirstOrDefault(r=>r.EntityId==Chosen);
        internal int Rows => Math.Clamp((int)(api.Render.FrameHeight/RuntimeEnv.GUIScale-(May ? 470 : 330))/Row,4,16);

        internal void Open() { First=0; sent.Clear(); Channel.Decide(api,new AffairsAsk(),true); }

        internal string Of(Resident who)
        {
            string now=who.Day?.Text;
            if (sent.TryGetValue(who.EntityId,out var mine))
            {
                if (api.ElapsedMilliseconds<mine.Until && mine.Day!=(now ?? "")) return mine.Day=="" ? Timetable.Of(who.OwnHours).Text : mine.Day;
                sent.Remove(who.EntityId);
            }
            return now ?? Timetable.Of(who.OwnHours).Text;
        }
        internal static string Doing(Resident who) => who.Read("activity") is { Length: >0 } doing ? doing : "…";
        // Somebody whose day says something else for this hour (#546).
        internal static bool Strays(Resident who) => who.Day?.Strays(who.World.Calendar.TotalHours,who.World.Calendar.HoursPerDay,who.Read("activity"),who.Read("job") is not ("" or "done"))==true;
        internal bool Own(Resident who) => sent.TryGetValue(who.EntityId,out var mine) ? mine.Day=="" : who.Day==null;

        internal void Give(Resident who,string day)
        {
            string text=day=="" ? "" : Timetable.Read(day)?.Text;
            if (text==null || !May) return;
            sent[who.EntityId]=(text,api.ElapsedMilliseconds+3000);
            who.AskDay(api,text);
        }

        SavedDays Saved => Channel.Affairs?.Days ?? SavedDays.None;
        string Shown() => May+"|"+Chosen+"|"+string.Join(",",People.Select(r=>r.EntityId))+"|"+Saved.New+"|"+string.Join(",",Saved.All.Select(d=>d.Name+d.Day))+"|"+Channel.Affairs?.Problem;
        internal bool Changed(GuiComposer composer,float dt)
        {
            if ((wait+=dt)<1) return false;
            wait=0;
            Channel.Decide(api,new AffairsAsk());
            return Shown()!=drawn && composer?.GetElement("dayname") is not GuiElementTextInput { HasFocus: true }; // Nobody loses the word that they are typing.
        }
        internal void Composed(GuiComposer composer) { if (composer.GetElement("dayname") is GuiElementTextInput field) field.SetValue(typed); }
        bool Do(string what,string value) { Channel.Decide(api,new AffairsAsk(Channel.Affairs?.Id,what,value)); wait=.8f; return true; }

        // How they know a day: by the name that they gave it, as one of the ready-made ones, or by when its night is.
        string Name(string day) => Saved.All.FirstOrDefault(d=>d.Day==day)?.Name ?? (Timetable.Ready.FirstOrDefault(r=>r.Day==day).Code is { } code ? Say("is-"+code) :
            Timetable.Read(day)?.Rest is { } night ? Say("night",(int)night.Bedtime%24,(int)(night.Bedtime+night.Length)%24) : "");

        // Returns how high it became.
        internal double Compose(GuiComposer to,ElementBounds under)
        {
            var composer=to;
            var all=People;
            if (One==null) Chosen=all.FirstOrDefault()?.EntityId ?? 0;
            drawn=Shown();
            var small=ChronicleBook.Letter(true); var bold=ChronicleBook.Letter(false,true);
            double y=8;
            ElementBounds At(double x,double wide,double high) => ElementBounds.Fixed(x,y,wide,high).FixedUnder(under);
            void Text(string text,CairoFont font)
            {
                double high=api.Gui.Text.GetMultilineTextHeight(font,text,GuiElement.scaled(Wide))/RuntimeEnv.GUIScale+4;
                to.AddStaticText(text,font,At(0,Wide,high)); y+=high;
            }
            if (all.Length==0) { Text(Say("nobody"),small); return y+20; }
            Text(Say(May ? "about" : "look"),small);
            y+=4;
            int rows=Math.Min(all.Length,Rows);
            First=Math.Clamp(First,0,all.Length-rows);
            double high=Head+rows*Row+Foot;
            to.AddInteractiveElement(new HoursBoard(api,At(0,Wide,high),this,rows),"hours");
            y+=high+8;
            if (!May) return y;
            Text(Say("ready",One.GetName()),bold);
            double x=0;
            void Press(string key,string label,double wide,Action does)
            {
                if (x+wide>Wide) { x=0; y+=29; }
                to.AddSmallButton(label,()=>{ does(); return true; },At(x,wide,25),EnumButtonStyle.Small,"day-"+key);
                x+=wide+6;
            }
            void Button(string key,double wide,Action does) => Press(key,Say(key),wide,does);
            foreach (var (code,day) in Timetable.Ready) Button("is-"+code,104,()=>{ if (One is { } who) Give(who,day); });
            Button("own",160,()=>{ if (One is { } who) Give(who,""); });
            Button("all",250,()=>{ if (One is { } who) { string day=Own(who) ? "" : Of(who); foreach (var r in People) Give(r,day); } });
            y+=35;
            if (Channel.Affairs?.Problem is { } no) Text(no,small);
            Text(Say("saved"),bold);
            x=0;
            foreach (var d in Saved.All) Press("saved-"+d.Name,d.Name,104,()=>{ if (One is { } who) { Give(who,d.Day); typed=d.Name; Composed(composer); } });
            if (x>0) y+=31;
            to.AddTextInput(At(0,170,27),t=>typed=t,ChronicleBook.Letter(),"dayname");
            to.GetTextInput("dayname").SetMaxLength(SavedDays.Long);
            x=178;
            Press("keep",Say("keep",One.GetName()),260,()=>{ if (One is { } who) Do("keepday",Of(who)+typed); });
            if (Saved.All.Length>0) Button("drop",150,()=>Do("dropday",typed));
            y+=33; x=0;
            Text(Saved.New is { } first ? Say("new-is",Name(first)) : Say("new-none"),small);
            Press("new",Say("new",One.GetName()),260,()=>{ if (One is { } who) Do("newday",Own(who) ? "" : Of(who)); });
            return y+31;
        }
    }

    // The table itself, with the four brushes above it.
    internal sealed class HoursBoard : GuiElement
    {
        // Rest is dark, work warm, free time green, and what is left open is almost the colour of the paper.
        static readonly int[] Colours={0xd9c497,0xb9743a,0x7d9450,0x46506e};
        const int Ink=0x36291f, Paper=0xfaf0d7, Rust=0x8e3f2a;
        readonly DayPage page; readonly int rows;
        LoadedTexture picture; string drawn=""; float wait;
        Resident painting; char[] day; int from=-1; // The row and the day that somebody drags over.

        internal HoursBoard(ICoreClientAPI api,ElementBounds bounds,DayPage page,int rows) : base(api,bounds) { this.page=page; this.rows=rows; picture=new(api); }
        public override void ComposeElements(Context ctx,ImageSurface surface) { Bounds.CalcWorldBounds(); drawn=""; }

        Resident[] Listed => page.People.Skip(page.First).Take(rows).ToArray();
        string Day(Resident who) => who==painting && day!=null ? new string(day) : page.Of(who);
        double Hour => api.World.Calendar is { } c ? c.HourOfDay*24/c.HoursPerDay : 0;

        public override void RenderInteractiveElements(float dt)
        {
            string now=$"{page.Brush}{page.Chosen}{page.May}{(int)(Hour*4)}|"+string.Join("|",Listed.Select(r=>r.GetName()+Day(r)+page.Own(r)+DayPage.Strays(r)))+(page.One is { } one ? DayPage.Doing(one) : "");
            if ((wait-=dt)<0 && now!=drawn)
            {
                (drawn,wait)=(now,.03f);
                int wide=(int)Bounds.InnerWidth, high=(int)Bounds.InnerHeight;
                using var paper=new ImageSurface(Format.Argb32,wide,high);
                using var pen=new Context(paper);
                pen.Scale(wide/Bounds.fixedWidth,high/Bounds.fixedHeight);
                Draw(pen);
                generateTexture(paper,ref picture);
            }
            if (picture.TextureId>0) api.Render.Render2DTexturePremultipliedAlpha(picture.TextureId,Bounds);
        }

        static void Colour(Context pen,int rgb,double alpha=1) => pen.SetSourceRGBA((rgb>>16)/255d,(rgb>>8&255)/255d,(rgb&255)/255d,alpha);
        static void Box(Context pen,double x,double y,double w,double h,int rgb,double alpha=1) { Colour(pen,rgb,alpha); pen.Rectangle(x,y,w,h); pen.Fill(); }
        static void Text(Context pen,string text,double x,double y,double size,int rgb,double wide,bool bold=false,bool middle=false)
        {
            pen.SelectFontFace(GuiStyle.StandardFontName,FontSlant.Normal,bold ? FontWeight.Bold : FontWeight.Normal);
            pen.SetFontSize(size);
            while (text.Length>1 && pen.TextExtents(text).XAdvance>wide) text=text.TrimEnd('…')[..^1]+"…";
            Colour(pen,rgb);
            pen.MoveTo(middle ? x+(wide-pen.TextExtents(text).XAdvance)/2 : x,y);
            pen.ShowText(text);
        }

        const int Pot=112; // How wide a brush is.
        void Draw(Context pen)
        {
            for (int n=0;n<4;n++)
            {
                var what=(TimeFor)Order[n];
                double x=n*(Pot+6);
                bool on=page.May && what==page.Brush;
                Box(pen,x,0,Pot,24,on ? Rust : Ink,on ? 1 : .35); Box(pen,x+2,2,Pot-4,20,Paper,on ? .95 : .7);
                Box(pen,x+5,5,14,14,Colours[(int)what]);
                Text(pen,DayPage.Say("for-"+what.ToString().ToLowerInvariant()),x+25,16.5,13,Ink,Pot-30,on);
            }
            for (int h=0;h<Timetable.Hours;h+=3) Text(pen,h+":00",DayPage.Names+h*DayPage.Cell,DayPage.Head-7,11,Ink,3*DayPage.Cell);
            var listed=Listed;
            for (int r=0;r<listed.Length;r++)
            {
                double y=DayPage.Head+r*DayPage.Row; var who=listed[r]; string its=Day(who);
                if (who.EntityId==page.Chosen) Box(pen,0,y,DayPage.Names-4,DayPage.Row-3,Rust,.16);
                Text(pen,who.GetName(),5,y+15.5,13,Ink,DayPage.Names-24,who.EntityId==page.Chosen);
                if (DayPage.Strays(who)) Text(pen,"!",DayPage.Names-16,y+16.5,16,Rust,12,true,true);
                for (int h=0;h<Timetable.Hours;h++)
                {
                    int what=Timetable.Letters.IndexOf(its[h]);
                    double x=DayPage.Names+h*DayPage.Cell;
                    Box(pen,x,y,DayPage.Cell-1,DayPage.Row-3,Colours[what],page.Own(who) && who!=painting ? .55 : 1); // How they live by themselves is paler.
                    if (h%6==0) Box(pen,x-1,y-1,1,DayPage.Row,Ink,.5);
                }
            }
            if (page.One is { } one) // What they do now, and whether that is what the hour is for.
                Text(pen,DayPage.Say(DayPage.Strays(one) ? "strays" : "now",one.GetName(),DayPage.Doing(one)),5,DayPage.Head+listed.Length*DayPage.Row+13,12.5,DayPage.Strays(one) ? Rust : Ink,DayPage.Wide-10);
            double at=DayPage.Names+Hour*DayPage.Cell;
            Box(pen,at-1,DayPage.Head-3,2,listed.Length*DayPage.Row,Rust);
        }
        static readonly int[] Order={(int)TimeFor.Work,(int)TimeFor.Leisure,(int)TimeFor.Sleep,(int)TimeFor.Anything};

        (double X,double Y) In(MouseEvent args) => ((args.X-Bounds.absX)*Bounds.fixedWidth/Bounds.InnerWidth,(args.Y-Bounds.absY)*Bounds.fixedHeight/Bounds.InnerHeight);

        public override void OnMouseDownOnElement(ICoreClientAPI api,MouseEvent args)
        {
            var (x,y)=In(args);
            args.Handled=true;
            if (y<24) { int n=(int)(x/(Pot+6)); if (page.May && n is >=0 and <4) page.Brush=(TimeFor)Order[n]; return; }
            int row=(int)Math.Floor((y-DayPage.Head)/DayPage.Row); var listed=Listed;
            if (row<0 || row>=listed.Length) return;
            page.Chosen=listed[row].EntityId;
            if (!page.May || x<DayPage.Names) return;
            painting=listed[row]; day=page.Of(painting).ToCharArray();
            from=Math.Clamp((int)((x-DayPage.Names)/DayPage.Cell),0,Timetable.Hours-1);
            day[from]=Timetable.Letters[(int)page.Brush];
        }

        // Every field between the two, also when the mouse is faster than the picture.
        public override void OnMouseMove(ICoreClientAPI api,MouseEvent args)
        {
            if (day==null) return;
            int to=Math.Clamp((int)((In(args).X-DayPage.Names)/DayPage.Cell),0,Timetable.Hours-1);
            for (int h=Math.Min(from,to);h<=Math.Max(from,to);h++) day[h]=Timetable.Letters[(int)page.Brush];
            from=to;
            args.Handled=true;
        }

        public override void OnMouseUp(ICoreClientAPI api,MouseEvent args)
        {
            if (day==null) return;
            string done=new(day); var who=painting;
            (painting,day,from)=(null,null,-1);
            if (Timetable.Read(done)==null) { api.TriggerIngameError(this,"nosleep",DayPage.Say("nosleep",who.GetName(),Timetable.Shortest)); return; }
            page.Give(who,done);
        }

        public override void OnMouseWheel(ICoreClientAPI api,MouseWheelEventArgs args)
        {
            if (!IsPositionInside(api.Input.MouseX,api.Input.MouseY)) return;
            page.First=Math.Clamp(page.First-Math.Sign(args.deltaPrecise),0,Math.Max(0,page.People.Length-rows));
            args.SetHandled();
        }

        public override void Dispose() { base.Dispose(); picture?.Dispose(); }
    }
}
