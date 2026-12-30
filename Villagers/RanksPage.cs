using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace VillageSample
{
    // #548, #549. Ranks on the left, and on the right what the chosen rank or person may do, one tick for each right.
    // What whoever looks may not change has no switch, only a word. The server asks again for every click.
    internal sealed class RanksPage
    {
        const int Left=206, Gap=20, Row=27;
        static readonly (string Name,Right[] Rights)[] Groups=
        {
            ("people",new[] {Right.See,Right.Days,Right.Places,Right.Hire,Right.Dismiss}), ("work",new[] {Right.Orders,Right.Stock,Right.PutIn,Right.TakeOut}),
            ("build",new[] {Right.Build,Right.Names,Right.Land}), ("guard",new[] {Right.Gates,Right.Wolves}), ("community",new[] {Right.Rename,Right.Ranks,Right.Ticks})
        };
        static readonly int[] Colours={0xb9743a,0x7d9450,0x4f7f8f,0x8e3f2a,0x46506e,0xc9a24a,0x7a5a86,0x5a3924};
        readonly ICoreClientAPI api; readonly Action again; readonly Func<string,string,int,bool> act;
        string rank=Charter.Helper, person, typed=""; int first; bool changes;
        internal bool Shows;
        internal bool Reads => Shows && changes;
        internal string State => $"{Shows}{rank}{person}{first}{changes}";

        internal RanksPage(ICoreClientAPI api,Action again,Func<string,string,int,bool> act) { this.api=api; this.again=again; this.act=act; }
        internal static string Say(string key,params object[] with) => Lang.Get("kinandcraft:ranks-"+key,with);
        internal static string Name(Rank r) => r.Name!="" ? r.Name : Say("is-"+r.Id);
        internal void Open() { Shows=changes=false; person=null; first=0; typed=""; }
        internal void Composed(GuiComposer to,AffairsReply reply)
        {
            if (!Shows || reply?.Ranks is not { } its) return;
            if (to.GetElement("rankname") is GuiElementTextInput field) field.SetValue(typed);
            foreach (var right in Charter.Asked) if (to.GetElement("may-"+right) is GuiElementSwitch tick) tick.SetValue(On(its,right));
        }
        bool On(RanksReply its,Right right) => person!=null ? its.Now.May(person,right,its.Owner) : its.Now.Ranks.FirstOrDefault(r=>r.Id==rank)?.Has(right)==true;

        internal double Compose(GuiComposer to,ElementBounds under,AffairsReply reply,double y)
        {
            var its=reply.Ranks; var ranks=its.Now.Ranks;
            var small=ChronicleBook.Letter(true); var bold=ChronicleBook.Letter(false,true); var faint=small.Clone().WithColor(ChronicleBook.Pigment(0x785a49));
            double margin=0;
            ElementBounds At(double x,double wide,double high,double down=0) => ElementBounds.Fixed(margin+x,y+down,wide,high).FixedUnder(under);
            void Text(string text,CairoFont font,double wide)
            {
                double high=api.Gui.Text.GetMultilineTextHeight(font,text,GuiElement.scaled(wide))/RuntimeEnv.GUIScale+4;
                to.AddStaticText(text,font,At(0,wide,high)); y+=high;
            }
            void Button(string key,string label,double x,double wide,Action does,double down=0) => to.AddSmallButton(label,()=>{ does(); return true; },At(x,wide,24,down),EnumButtonStyle.Small,"ranks-"+key);
            bool May(Right right) => (its.May>>(int)right&1)!=0;
            string Called(string uid) => uid==its.Owner ? its.Names.GetValueOrDefault(uid,"?")+" ("+Say("is-owner")+")" : its.Names.GetValueOrDefault(uid,"?");
            if (ranks.All(r=>r.Id!=rank)) rank=ranks[^1].Id;
            if (person!=null && its.Now.Person(person)==null) person=null;

            Button("back",Say("back"),AffairsPage.Wide-170,170,()=>{ Shows=false; again(); });
            if (its.Height<0) Button("changes",Say(changes ? "list" : "changes"),AffairsPage.Wide-350,170,()=>{ changes=!changes; if (changes) act("changes",null,0); again(); });
            Text(Say("title",reply.Village),bold,300);
            y+=8;
            if (changes) return Changes();

            double top=y;
            // The ranks, the highest first.
            Text(Say("ranks"),bold,Left);
            foreach (var r in ranks)
            {
                if (person==null && r.Id==rank) ChronicleBook.Rule(to,At(0,Left,Row-2),true);
                int rgb=r.Colour;
                to.AddStaticCustomDraw(At(4,13,13,6),(ctx,_,b)=>{ ctx.SetSourceRGB((rgb>>16&255)/255d,(rgb>>8&255)/255d,(rgb&255)/255d); ctx.Rectangle(b.drawX,b.drawY,b.InnerWidth,b.InnerHeight); ctx.Fill(); });
                Button("rank-"+r.Id,Name(r),24,Left-24,()=>{ (rank,person,typed)=(r.Id,null,Name(r)); again(); });
                y+=Row;
            }
            int height=Array.FindIndex(ranks,r=>r.Id==rank); var shown=ranks[height];
            if (May(Right.Ticks))
            {
                y+=4;
                to.AddTextInput(At(0,Left,27),t=>typed=t,ChronicleBook.Letter(),"rankname");
                to.GetTextInput("rankname").SetMaxLength(Charter.Long);
                y+=31;
                Button("add",Say("add"),0,100,()=>act("addrank",typed,Colours[ranks.Length%Colours.Length]));
                bool mine=height>its.Height && person==null;
                if (mine)
                {
                    Button("name",Say("name"),106,100,()=>act("callrank",rank+"|"+typed,shown.Colour));
                    y+=Row;
                    Button("colour",Say("colour"),0,100,()=>act("callrank",rank+"|"+shown.Name,Colours[(Array.IndexOf(Colours,shown.Colour)+1)%Colours.Length]));
                    if (rank!=Charter.Guest)
                    {
                        Button("up","▲",106,30,()=>act("moverank",rank,-1)); Button("down","▼",140,30,()=>act("moverank",rank,1));
                        y+=Row;
                        Button("drop",Say("drop"),0,Left,()=>act("droprank",rank,0));
                    }
                }
                y+=Row;
            }
            y+=6;
            // Everybody with a rank, and who could get one.
            Text(Say("people"),bold,Left);
            Text(Called(its.Owner),small,Left);
            const int each=6;
            var all=its.Now.Everybody.OrderBy(p=>its.Now.Height(p.Uid,its.Owner)).ThenBy(p=>p.Name,StringComparer.CurrentCulture).ToArray();
            first=Math.Clamp(first,0,Math.Max(0,all.Length-1)/each*each);
            foreach (var p in all.Skip(first).Take(each))
            {
                if (p.Uid==person) ChronicleBook.Rule(to,At(0,Left,Row-2),true);
                Button("person-"+p.Uid,$"{p.Name} · {Name(its.Now.Of(p.Uid))}{(p.More!=0 || p.Less!=0 ? " *" : "")}",0,Left,()=>{ person=p.Uid; again(); });
                y+=Row;
            }
            if (all.Length>each) { Button("before","<",0,40,()=>{ first-=each; again(); }); Button("after",">",46,40,()=>{ if (first+each<all.Length) first+=each; again(); }); y+=Row; }
            double bottom=y;

            // What the chosen one may do.
            margin=Left+Gap; y=top;
            double right=AffairsPage.Wide-margin;
            ChronicleBook.Rule(to,ElementBounds.Fixed(Left+Gap/2,top,1,10).FixedUnder(under));
            bool below=person!=null ? May(Right.Ranks) && its.Now.Height(person,its.Owner)>its.Height : May(Right.Ticks) && height>its.Height;
            Text(person!=null ? Say("may-person",its.Names.GetValueOrDefault(person,"?")) : Say("may-rank",Name(shown)),bold,right);
            if (person!=null)
            {
                if (its.Help?.FirstOrDefault(d=>d.Uid==person) is { } did) Text(Say("deeds",did.Days,did.Loads,did.Beaten),small,right);
                Text(Say("person-about"),faint,right);
                if (below)
                {
                    // Every rank that whoever looks can give.
                    var give=ranks.Where((_,n)=>n>its.Height).ToArray();
                    ChronicleBook.Backdrop(to,At(0,190,27));
                    string whom=person;
                    to.AddDropDown(give.Select(r=>r.Id).ToArray(),give.Select(Name).ToArray(),Math.Max(0,Array.FindIndex(give,r=>r.Id==its.Now.Of(whom).Id)),(id,_)=>act("rank",whom+"|"+id,0),At(0,190,27),CairoFont.WhiteSmallText(),"giverank");
                    y+=33;
                }
            }
            else if (!below) Text(Say(height<=its.Height ? "above" : "look"),faint,right);
            foreach (var (name,rights) in Groups)
            {
                y+=3;
                Text(Say("group-"+name),small.Clone().WithWeight(Cairo.FontWeight.Bold),right);
                int n=0;
                foreach (var one in rights)
                {
                    double x=n%2*(right/2);
                    bool on=On(its,one), change=below && (on || May(one)) && (person!=null || rank!=Charter.Guest || one is not (Right.Ranks or Right.Ticks)); // Nobody gives what they do not have.
                    bool own=person!=null && its.Now.Person(person) is { } p && ((p.More|p.Less)>>(int)one&1)!=0;
                    if (change) to.AddSwitch(yes=>{ if (person!=null) act("single",person+"|"+one,yes ? 1 : 0); else act("tick",rank+"|"+one,yes ? 1 : 0); },At(x,18,18,2),"may-"+one,18,3);
                    else to.AddStaticText(on ? "✓" : "–",faint,At(x+4,18,20,3));
                    to.AddStaticText(Say("may-"+one.ToString().ToLowerInvariant())+(own ? " *" : ""),change ? small : faint,At(x+25,right/2-28,20,3));
                    if (++n%2==0 || n==rights.Length) y+=Row-3;
                }
            }
            if (person==null && rank!=Charter.Guest && May(Right.Ranks) && height>its.Height)
            {
                y+=8;
                if (its.Here.Length==0) Text(Say("nobody-here"),faint,right);
                else
                {
                    Text(Say("give",Name(shown)),small,right);
                    ChronicleBook.Backdrop(to,At(0,190,27));
                    string chosen=its.Here[0];
                    to.AddDropDown(its.Here,its.Here.Select(u=>its.Names.GetValueOrDefault(u,"?")).ToArray(),0,(id,_)=>chosen=id,At(0,190,27),CairoFont.WhiteSmallText(),"newperson");
                    Button("give",Say("give-do"),198,110,()=>act("rank",chosen+"|"+rank,0),1);
                    y+=33;
                }
            }
            // Who has earned the next rank. It is only a word: nothing happens until somebody gives it.
            foreach (var d in (its.Help ?? Array.Empty<DeedsLine>()).Where(d=>d.Earned!=null && ranks.Any(r=>r.Id==d.Earned) && Array.FindIndex(ranks,r=>r.Id==d.Earned)>its.Height).Take(3))
            {
                y+=6;
                Text(Say("earned",d.Name,Say("deeds",d.Days,d.Loads,d.Beaten),Name(ranks.First(r=>r.Id==d.Earned))),small,right);
                Button("earned-"+d.Uid,Say("earned-do",d.Name),0,220,()=>act("rank",d.Uid+"|"+d.Earned,0));
                y+=Row;
            }
            return Math.Max(y,bottom)+6;

            // The last changes, the newest first.
            double Changes()
            {
                if (its.Now.Changes is not { Length: >0 }) Text(Say("no-changes"),small,AffairsPage.Wide);
                double days=api.World.Calendar.HoursPerDay;
                foreach (var c in its.Now.Log.Reverse().Take(16))
                {
                    string what=Enum.TryParse<Right>(c.To,out var of) ? Say("may-"+of.ToString().ToLowerInvariant()) : its.Now.Ranks.FirstOrDefault(r=>r.Id==c.To) is { } r ? Name(r) : c.To;
                    string whom=ranks.FirstOrDefault(k=>k.Id==c.Whom) is { } old ? Name(old) : c.Whom;
                    Text(Say("ago",Math.Max(0,Math.Floor((api.World.Calendar.TotalHours-c.Hour)/days)))+"  "+Say("did-"+c.What,Called(c.By),whom,what),small,AffairsPage.Wide);
                }
                return y;
            }
        }
    }
}
