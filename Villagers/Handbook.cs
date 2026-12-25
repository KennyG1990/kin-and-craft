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
        internal const string First="villagersample-first", Board="villagersample-board", People="villagersample-people", Camps="villagersample-camps", Animals="villagersample-animals", Families="villagersample-families", Rooms="villagersample-rooms", Houses="villagersample-houses", Ways="villagersample-paths", Danger="villagersample-danger", Others="villagersample-server", Needs="villagersample-roomneeds";
        readonly ICoreClientAPI api; readonly ModSystemSurvivalHandbook book;

        internal Handbook(ICoreClientAPI api)
        {
            this.api=api;
            book=api.ModLoader.GetModSystem<ModSystemSurvivalHandbook>();
            if (book!=null) book.OnInitCustomPages+=Add;
        }

        void Add(List<GuiHandbookPage> pages)
        {
            var kinds=new RoomKinds(api.Assets.Get("villagersample:config/villagerrooms.json").ToText());
            Page(First,Lang.Get("villagersample:guide-first"));
            Page(Board,Lang.Get("villagersample:guide-board"));
            Page(People,Lang.Get("villagersample:guide-people"));
            Page(Camps,Lang.Get("villagersample:guide-camps"));
            Page(Families,Lang.Get("villagersample:guide-families"));
            Page(Rooms,Lang.Get("villagersample:guide-rooms"));
            Page(Houses,Lang.Get("villagersample:guide-houses"));
            Page(Ways,Lang.Get("villagersample:guide-paths"));
            Page(Animals,Lang.Get("villagersample:guide-animals"));
            Page(Danger,Lang.Get("villagersample:guide-danger"));
            Page(Others,Lang.Get("villagersample:guide-server"));
            Page(Needs,RoomGuide.Text(kinds,(key,with)=>Lang.Get("villagersample:"+key,with)));
            void Page(string code,string text)
            {
                var page=new GuiHandbookTextPage {pageCode=code,Title=Lang.Get("villagersample:"+code+"-title"),Text=text};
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
