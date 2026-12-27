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
        const int Row=30, Button=150, Listed=10;
        internal const int Wide=660;
        readonly ICoreClientAPI api; readonly Action again;
        string drawn, chosen="", title, about, begin=""; int first; float wait; bool others, mods; // Whether it shows the villages that they know, or the mods.

        internal AffairsPage(ICoreClientAPI api,Action again) { this.api=api; this.again=again; }
        MapChannel Channel => MapChannel.On(api.World.Player.Entity);
        AffairsReply Reply => Channel.Affairs;
        static string Say(string key,params object[] with) => Lang.Get("villagersample:affairs-"+key,with);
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
            var small=CairoFont.WhiteDetailText(); var normal=CairoFont.WhiteSmallText(); var bold=normal.Clone().WithWeight(Cairo.FontWeight.Bold);
            double y=14;
            ElementBounds At(double x,double wide,double high,double down=0) => ElementBounds.Fixed(x,y+down,wide,high).FixedUnder(under);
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
                to.AddTextInput(At(0,260,28),typed,normal,key);
                to.GetTextInput(key).SetMaxLength(30);
                to.AddSmallButton(button,done,At(274,Button+40,28),EnumButtonStyle.Small,key+"-do");
                y+=38;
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
                Text(reply.Village,bold);
                if (reply.Chief) Named("name",text=>title=text,Say("name-do"),()=>Do("name",title ?? reply.Village)); else y+=6;
                Text(Say("comers",reply.Village),bold);
                double top=y;
                Text(reply.News ?? "",small,reply.Comes ? Wide-Button-16 : Wide);
                if (reply.Comes) to.AddSmallButton(Say(reply.Open ? "close" : "open"),()=>Do(reply.Open ? "close" : "open"),ElementBounds.Fixed(Wide-Button,top-4,Button,26).FixedUnder(under),EnumButtonStyle.Small,"comers");
                y=Math.Max(y,top+28)+10;

                Text(Say("keeps"),bold);
                Text(Say("keeps-about"),small); y+=4;
                var trades=reply.Keeps.Keys.OrderBy(t=>Duties.Role(t) ?? t,StringComparer.CurrentCulture).ToArray();
                const int columns=2;
                for (int n=0;n<trades.Length;n++)
                {
                    string trade=trades[n]; int now=reply.Keeps[trade];
                    double x=n%columns*(Wide/columns), down=n/columns*Row;
                    int step=now>=32 ? 16 : now>=8 ? 4 : 1, less=now>32 ? 16 : now>8 ? 4 : 1;
                    to.AddStaticText(Say("goods-"+trade),small,At(x,190,22,down+5));
                    to.AddSmallButton("-",()=>Do("keep",trade,Math.Max(0,now-less)),At(x+192,26,24,down),EnumButtonStyle.Small,"less-"+trade);
                    to.AddStaticText(now==0 ? Say("none") : now.ToString(),small.Clone().WithOrientation(EnumTextOrientation.Center),At(x+220,42,22,down+5));
                    to.AddSmallButton("+",()=>Do("keep",trade,Math.Min(StockLevel.Most,now+step)),At(x+264,26,24,down),EnumButtonStyle.Small,"more-"+trade);
                }
                y+=(trades.Length+columns-1)/columns*Row+10;

                Text(Say("helpers"),bold);
                Text(reply.Helpers.Length==0 ? Say("helpers-none") : string.Join(", ",reply.Helpers)+".",small);
                if (reply.Chief)
                {
                    var all=reply.Players.Concat(reply.Helpers).ToArray();
                    if (all.Length==0) Text(Say("alone"),small);
                    else
                    {
                        if (!all.Contains(chosen)) chosen=all[0];
                        bool helps=reply.Helpers.Contains(chosen);
                        y+=4;
                        to.AddDropDown(all,all,Array.IndexOf(all,chosen),(name,_)=>{ chosen=name; again(); },At(0,260,28),normal,"player");
                        to.AddSmallButton(Say(helps ? "unhelp" : "help"),()=>Do(helps ? "unhelp" : "help",chosen),At(274,Button+40,28),EnumButtonStyle.Small,"helper");
                        y+=34;
                    }
                }
                y+=10;
            }

            return y;

            // One row for each mod: what it is called, how things are with it, what it brings, and its switch.
            void Linked()
            {
                const int each=5;
                Text(Say("mods"),bold);
                Text(Say(reply.Admin ? "mods-about" : "mods-look"),small); y+=8;
                var all=reply.Mods ?? Array.Empty<LinkedMod>();
                if (all.Length==0) Text(Say("mods-none"),small);
                first=Math.Clamp(first,0,Math.Max(0,all.Length-1)/each*each);
                foreach (var m in all.Skip(first).Take(each))
                {
                    double top=y; string state=Switches.State(m);
                    double[] colour=state switch { "on" or "always" => GuiStyle.SuccessTextColor, "gone" => GuiStyle.DisabledTextColor, "goes" or "comes" => GuiStyle.WarningTextColor, _ => GuiStyle.DialogDefaultTextColor };
                    to.AddStaticText(m.Version==null ? m.Name : m.Name+" "+m.Version,state=="gone" ? normal.Clone().WithColor(GuiStyle.DisabledTextColor) : normal,At(0,300,24));
                    to.AddStaticText(Say("mod-"+state,m.Needs ?? ""),small.Clone().WithColor(colour),At(304,Wide-304-Button-10,24,4));
                    if (reply.Admin && m.Here && m.Follows) to.AddSmallButton(Say(m.Wanted ? "mod-switch-off" : "mod-switch-on"),()=>Do("switch",m.Id,m.Wanted ? 0 : 1),At(Wide-Button,Button,24),EnumButtonStyle.Small,"switch-"+m.Id);
                    y=top+26;
                    if (!string.IsNullOrEmpty(m.About)) Text(m.About,small);
                    if (m.Trades.Length>0) Text(Say("mod-trades",string.Join(", ",m.Trades.Select(t=>Duties.Role(t) ?? t).Distinct())),small);
                    if (m.Goods.Length>0) Text(Say("mod-goods",string.Join(", ",m.Goods.Select(Called))),small);
                    if (m.Fault!=null) Text(Say("mod-fault",m.Fault),small.Clone().WithColor(GuiStyle.ErrorTextColor));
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
                Text(Say("places"),bold);
                if (reply.Places.Length==0) Text(Say(reply.Note!=null ? "places-"+reply.Note : "places-unknown"),small);
                first=Math.Clamp(first,0,Math.Max(0,reply.Places.Length-1)/Listed*Listed);
                foreach (var place in reply.Places.Skip(first).Take(Listed))
                {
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
