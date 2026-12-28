using System;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VillageSample
{
    // #467. The page for what a player decides about their village, for the villages that they know, and for the mods that work with villagers (#558).
    internal sealed class AffairsPage
    {
        const int Row=28, Button=150;
        int Listed => Math.Clamp((int)(api.Render.FrameHeight/RuntimeEnv.GUIScale-278)/Row,4,10);
        internal string Heading => mods ? Say("mods") : others ? Say("places") :
            Reply?.Village ?? Lang.Get("kinandcraft:map-tab-affairs");
        internal const int Wide=660;
        readonly ICoreClientAPI api; readonly Action again;
        string drawn, chosen="", title, about, begin=""; int first; float wait; bool others, mods; // Whether it shows the villages that they know, or the mods.

        internal AffairsPage(ICoreClientAPI api,Action again) { this.api=api; this.again=again; }
        MapChannel Channel => MapChannel.On(api.World.Player.Entity);
        AffairsReply Reply => Channel.Affairs;
        static string Say(string key,params object[] with) => Lang.Get("kinandcraft:affairs-"+key,with);
        static string Capital(string text) => string.IsNullOrEmpty(text) ? text : char.ToUpper(text[0])+text[1..];

        internal void Open(int page) { others=page==3; mods=page==4; first=0; title=null; Channel.Decide(api,new AffairsAsk(),true); }
        // Where they walk changes how far away everything is. That alone is no reason to draw it all again each second.
        string Shown() => Reply is not { } r ? "" : mods ? r.Problem+r.Admin+first+JsonSerializer.Serialize(r.Mods) : !others ? JsonSerializer.Serialize(r with {Places=Array.Empty<AffairsPlace>(),Asked=null}) : r.Problem+r.Note+string.Join("|",r.Places.Skip(first).Take(Listed).Select(p=>p.Id+p.X+p.People+Far(p)));
        internal bool Changed(GuiComposer composer,float dt)
        {
            if ((wait+=dt)>=2) { wait=0; Channel.Decide(api,new AffairsAsk()); }
            // Not while somebody types or picks.
            return Shown()!=drawn && composer?.GetElement("player") is not GuiElementDropDown { listMenu.IsOpened: true } &&
                !new[] {"name","begin"}.Any(k=>composer?.GetElement(k) is GuiElementTextInput { HasFocus: true });
        }

        bool Do(string what,string value=null,int count=0) { Channel.Decide(api,new AffairsAsk(Reply?.Id,what,value,count)); return true; }

        // How far it is and in which direction, as somebody would tell it.
        string Far(AffairsPlace p)
        {
            var me=api.World.Player.Entity.Pos;
            if (me.Dimension!=p.Dimension) return Say("elsewhere");
            double x=p.X+.5-me.X, z=p.Z+.5-me.Z, far=Math.Sqrt(x*x+z*z);
            if (far<32) return Say("here");
            string[] sides={"east","southeast","south","southwest","west","northwest","north","northeast"};
            return Say("far",Math.Round(far/10)*10,Say(sides[((int)Math.Round(Math.Atan2(z,x)/(Math.PI/4))+8)%8]));
        }

        // Returns how high it became.
        internal double Compose(GuiComposer to,ElementBounds under)
        {
            drawn=Shown();
            var small=ChronicleBook.Letter(true); var normal=ChronicleBook.Letter(); var bold=ChronicleBook.Letter(false,true);
            var field=CairoFont.WhiteSmallText();
            double y=8, margin=0;
            ElementBounds At(double x,double wide,double high,double down=0) => ElementBounds.Fixed(margin+x,y+down,wide,high).FixedUnder(under);
            void Text(string text,CairoFont font,double wide=Wide)
            {
                double high=api.Gui.Text.GetMultilineTextHeight(font,text,GuiElement.scaled(wide))/RuntimeEnv.GUIScale+4;
                to.AddStaticText(text,font,At(0,wide,high)); y+=high;
            }
            if (Reply is not { } reply) { Text(Say("look"),normal); return y+20; }
            if (reply.Problem is { } no) { Text(no is "gone" or "nomap" or "marked" ? Say("no-"+no) : no,normal); y+=8; }

            if (mods) { Linked(); return y; }
            if (others) { Known(); return y; }
            if (reply.Id!=about) // What somebody typed for one village is not meant for the next one.
            {
                if (reply.Mine) begin="";
                (title,about)=(null,reply.Id);
            }
            // A name, and what happens with it.
            void Named(string key,Action<string> typed,string button,ActionConsumable done)
            {
                y+=4;
                int span=key=="name" ? 177 : 260;
                to.AddTextInput(At(0,span,28),typed,ChronicleBook.Letter(),key);
                to.GetTextInput(key).SetMaxLength(30);
                to.AddSmallButton(button,done,At(span+8,key=="name" ? 144 : Button+40,28),EnumButtonStyle.Small,key+"-do");
                y+=34;
            }
            if (reply.Founds)
            {
                Text(Say("found"),bold);
                Text(Say("found-about"),small);
                Named("begin",text=>begin=text,Say("found-do"),()=>Do("found",begin));
            }
            if (reply.Village==null) { if (!reply.Founds) Text(Say("nobody"),normal); }
            else if (!reply.Mine) Text(Say(reply.Camp ? "owncamp" : "others",reply.Village),normal);
            else
            {
                const int left=330, right=306;
                double start=y;
                if (reply.Chief)
                {
                    Text(Lang.Get("kinandcraft:map-name"),bold,left);
                    Named("name",text=>title=text,Say("name-do"),()=>Do("name",title ?? reply.Village));
                    y+=5;
                }
                Text(Say("comers",reply.Village),bold,left);
                Text(reply.News ?? "",small,left);
                if (reply.Comes)
                {
                    to.AddSmallButton(Say(reply.Open ? "close" : "open"),()=>Do(reply.Open ? "close" : "open"),
                        At(0,Button,26),EnumButtonStyle.Small,"comers");
                    y+=32;
                }
                y+=6;
                Text(Say("helpers"),bold,left);
                Text(reply.Helpers.Length==0 ? Say("helpers-none") : string.Join(", ",reply.Helpers)+".",small,left);
                if (reply.Chief)
                {
                    var all=reply.Players.Concat(reply.Helpers).ToArray();
                    if (all.Length==0) Text(Say("alone"),small,left);
                    else
                    {
                        if (!all.Contains(chosen)) chosen=all[0];
                        bool helps=reply.Helpers.Contains(chosen);
                        y+=4;
                        ChronicleBook.Backdrop(to,At(0,156,28));
                        to.AddDropDown(all,all,Array.IndexOf(all,chosen),(name,_)=>{ chosen=name; again(); },At(0,156,28),field,"player");
                        to.AddSmallButton(Say(helps ? "unhelp" : "help"),()=>Do(helps ? "unhelp" : "help",chosen),At(162,left-162,28),EnumButtonStyle.Small,"helper");
                        y+=34;
                    }
                }
                double bottom=y;
                margin=Wide-right;
                y=start;
                Text(Say("keeps"),bold,right);
                Text(Say("keeps-about"),small,right);
                y+=4;
                var trades=reply.Keeps.Keys.OrderBy(t=>Duties.Role(t) ?? t,StringComparer.CurrentCulture).ToArray();
                int each=Math.Clamp((int)(api.Render.FrameHeight/RuntimeEnv.GUIScale-284)/Row,5,10);
                first=Math.Clamp(first,0,Math.Max(0,trades.Length-1)/each*each);
                int line=0;
                foreach (string trade in trades.Skip(first).Take(each))
                {
                    int now=reply.Keeps[trade];
                    if (line++%2==0) ChronicleBook.Rule(to,At(0,right,Row-1),true);
                    int step=now>=32 ? 16 : now>=8 ? 4 : 1, less=now>32 ? 16 : now>8 ? 4 : 1;
                    to.AddStaticText(Say("goods-"+trade),small,At(5,183,22,5));
                    to.AddSmallButton("-",()=>Do("keep",trade,Math.Max(0,now-less)),At(194,26,24,1),EnumButtonStyle.Small,"less-"+trade);
                    to.AddStaticText(now==0 ? Say("none") : now.ToString(),small.Clone().WithOrientation(EnumTextOrientation.Center),At(221,50,22,5));
                    to.AddSmallButton("+",()=>Do("keep",trade,Math.Min(StockLevel.Most,now+step)),At(272,26,24,1),EnumButtonStyle.Small,"more-"+trade);
                    y+=Row;
                }
                if (trades.Length>each) Turns(trades.Length,each);
                margin=0;
                y=Math.Max(y,bottom)+6;
                ChronicleBook.Rule(to,ElementBounds.Fixed(341,start,1,y-start-5).FixedUnder(under));
            }

            return y;

            // One row for each mod: what it is called, how things are with it, what it brings, and its switch.
            void Linked()
            {
                int each=Math.Clamp((int)(api.Render.FrameHeight/RuntimeEnv.GUIScale-336)/108,1,5);
                Text(Say(reply.Admin ? "mods-about" : "mods-look"),small); y+=8;
                var all=reply.Mods ?? Array.Empty<LinkedMod>();
                if (all.Length==0) Text(Say("mods-none"),small);
                first=Math.Clamp(first,0,Math.Max(0,all.Length-1)/each*each);
                foreach (var m in all.Skip(first).Take(each))
                {
                    ChronicleBook.Rule(to,At(0,Wide,1,-3));
                    double top=y; string state=Switches.State(m);
                    double[] colour=state switch { "on" or "always" => ChronicleBook.Pigment(0x354e26), "gone" => ChronicleBook.Pigment(0x785a49), "goes" or "comes" => ChronicleBook.Pigment(0x894717), _ => ChronicleBook.Pigment(0x423120) };
                    to.AddStaticText(m.Version==null ? m.Name : m.Name+" "+m.Version,state=="gone" ? normal.Clone().WithColor(ChronicleBook.Pigment(0x785a49)) : normal,At(0,Wide-Button-10,24));
                    if (reply.Admin && m.Here && (m.Follows || !m.Wanted)) to.AddSmallButton(Say(m.Wanted ? "mod-switch-off" : "mod-switch-on"),()=>Do("switch",m.Id,m.Wanted ? 0 : 1),At(Wide-Button,Button,24),EnumButtonStyle.Small,"switch-"+m.Id);
                    y=top+26;
                    Text(Say("mod-"+state,m.Needs ?? ""),small.Clone().WithColor(colour));
                    if (!string.IsNullOrEmpty(m.About)) Text(m.About,small);
                    if (m.Trades.Length>0) Text(Say("mod-trades",string.Join(", ",m.Trades.Select(t=>Duties.Role(t) ?? t).Distinct())),small);
                    if (m.Goods.Length>0) Text(Say("mod-goods",string.Join(", ",m.Goods.Select(Called))),small);
                    if (m.Fault!=null) Text(Say("mod-fault",m.Fault),small.Clone().WithColor(ChronicleBook.Pigment(0x922f25)));
                    y+=10;
                }
                if (all.Length>each) Turns(all.Length,each);
            }
            // Its name in the language of the player. A mod that is not there has only its code.
            string Called(string code)
            {
                var at=new AssetLocation(code);
                CollectibleObject thing=(CollectibleObject)api.World.GetItem(at) ?? api.World.GetBlock(at);
                return thing==null || thing.IsMissing ? code : new ItemStack(thing).GetName();
            }
            void Turns(int count,int each)
            {
                to.AddSmallButton("<",()=>{ first-=each; again(); return true; },At(0,40,24),EnumButtonStyle.Small,"before");
                to.AddSmallButton(">",()=>{ if (first+each<count) first+=each; again(); return true; },At(50,40,24),EnumButtonStyle.Small,"after");
                y+=30;
            }

            void Known()
            {
                if (reply.Places.Length==0) Text(Say(reply.Note!=null ? "places-"+reply.Note : "places-unknown"),small);
                first=Math.Clamp(first,0,Math.Max(0,reply.Places.Length-1)/Listed*Listed);
                foreach (var place in reply.Places.Skip(first).Take(Listed))
                {
                    ChronicleBook.Rule(to,At(0,Wide,1,Row-1));
                    to.AddStaticText(place.Name ?? Say("camp"),place.Mine ? small.Clone().WithWeight(Cairo.FontWeight.Bold) : small,At(0,190,22,5));
                    to.AddStaticText(place.Name==null ? Say("unseen") : Say("people",place.People),small,At(194,120,22,5));
                    to.AddStaticText(Far(place),small,At(318,180,22,5));
                    to.AddSmallButton(Say("mark"),()=>Do("mark",place.X+","+place.Z),At(Wide-Button,Button,24),EnumButtonStyle.Small,"mark-"+place.X+","+place.Z);
                    y+=Row;
                }
                if (reply.Places.Length>Listed) Turns(reply.Places.Length,Listed);
                if (reply.Note!=null && reply.Places.Length>0) Text(Say("places-more-"+reply.Note),small);
            }
        }

        // Values can only be put in when everything has its place.
        internal void Composed(GuiComposer composer)
        {
            if (composer.GetElement("begin") is GuiElementTextInput one) one.SetValue(begin);
            if (composer.GetElement("name") is GuiElementTextInput two) two.SetValue(title ?? Reply?.Village ?? "");
        }
    }
}
