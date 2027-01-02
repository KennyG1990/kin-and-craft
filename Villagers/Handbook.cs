using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #221. Pages in the handbook of the game, among its guides.
    internal sealed class Handbook
    {
        internal const string Lands="kinandcraft-land", Keeps="kinandcraft-storage", First="kinandcraft-first", Board="kinandcraft-board", People="kinandcraft-people", Camps="kinandcraft-camps", Animals="kinandcraft-animals", Fields="kinandcraft-farming", Gate="kinandcraft-drawgate", Pond="kinandcraft-fishpond", Families="kinandcraft-families", Rooms="kinandcraft-rooms", Houses="kinandcraft-houses", Ways="kinandcraft-paths", Danger="kinandcraft-danger", Others="kinandcraft-server", Say="kinandcraft-ranks", Day="kinandcraft-days", Needs="kinandcraft-roomneeds";
        readonly ICoreClientAPI api; readonly ModSystemSurvivalHandbook book;

        internal Handbook(ICoreClientAPI api)
        {
            this.api=api;
            book=api.ModLoader.GetModSystem<ModSystemSurvivalHandbook>();
            if (book!=null) book.OnInitCustomPages+=Add;
        }

        void Add(List<GuiHandbookPage> pages)
        {
            var kinds=new RoomKinds(api.Assets.Get("kinandcraft:config/villagerrooms.json").ToText());
            Page(First,Lang.Get("kinandcraft:guide-first"));
            Page(Board,Lang.Get("kinandcraft:guide-board"));
            Page(People,Lang.Get("kinandcraft:guide-people"));
            Page(Camps,Lang.Get("kinandcraft:guide-camps"));
            Page(Families,Lang.Get("kinandcraft:guide-families"));
            Page(Rooms,Lang.Get("kinandcraft:guide-rooms"));
            Page(Houses,Lang.Get("kinandcraft:guide-houses"));
            Page(Ways,Lang.Get("kinandcraft:guide-paths"));
            Page(Animals,Lang.Get("kinandcraft:guide-animals"));
            Page(Fields,Lang.Get("kinandcraft:guide-farming"));
            Page(Danger,Lang.Get("kinandcraft:guide-danger"));
            Page(Gate,Lang.Get("kinandcraft:guide-drawgate"));
            Page(Pond,Lang.Get("kinandcraft:guide-fishpond"));
            Page(Others,Lang.Get("kinandcraft:guide-server"));
            Page(Say,Lang.Get("kinandcraft:guide-ranks"));
            Page(Day,Lang.Get("kinandcraft:guide-days"));
            Page(Lands,Lang.Get("kinandcraft:guide-land"));
            Page(Keeps,Lang.Get("kinandcraft:guide-storage"));
            Page(Needs,RoomGuide.Text(kinds,(key,with)=>Lang.Get("kinandcraft:"+key,with)));
            void Page(string code,string text)
            {
                var page=new GuiHandbookTextPage {pageCode=code,Title=Lang.Get("kinandcraft:"+code+"-title"),Text=text};
                page.Init(api);
                pages.Add(page);
            }
        }

        // What a click on a link in the handbook does.
        internal static bool Open(ICoreClientAPI api,string page)
        {
            if (!api.LinkProtocols.TryGetValue("handbook",out var open)) return false;
            open(new LinkTextComponent("handbook://"+page));
            return true;
        }

        internal void Leave() { if (book!=null) book.OnInitCustomPages-=Add; }
    }
}
