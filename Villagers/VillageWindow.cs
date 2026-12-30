using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #173. Everybody who lives in the village, in a list like the one of the handbook. A click shows more about them.
    // #217. The second page shows the buildings. #467. The third one is for what the player decides about the village, and the fourth one lists the villages that they know.
    // #558. The fifth one shows the mods that work with the villagers.
    internal sealed class VillageWindow : GuiDialog
    {
        internal const string Key = "village", Colours = "village-rooms";
        const int Wide = 660, High = 432, Cell = 67;
        readonly Action<Resident> about;
        const int ChroniclePage = 5, DaysPage = 6, LandsPage = 7;
        readonly ChronicleBook chronicle;
        readonly BuildingPage buildings;
        readonly AffairsPage affairs;
        readonly DayPage days;
        readonly LandPage lands;
        int page;
        ElementBounds clip;
        float check;

        internal VillageWindow(ICoreClientAPI api, Action<Resident> about) : base(api)
        {
            this.about = about;
            chronicle = new(api, TryClose);
            void Again() => api.Event.EnqueueMainThreadTask(() => { if (IsOpened()) Compose(); }, "village-page");
            buildings = new(api, Again);
            affairs = new(api, Again);
            days = new(api, Again, People);
            lands = new(api, Again, id => { page = 1; Opened(); buildings.Show(id); Again(); });
            Register(Key, GlKeys.K, false);
            Register(Colours, GlKeys.K, true);
            api.Input.SetHotKeyHandler(Key, _ => { Toggle(); return true; });
            api.Input.SetHotKeyHandler(Colours, _ => { buildings.ToggleAll(); return true; });
        }

        void Register(string code, GlKeys key, bool shift)
        {
            if (capi.Input.GetHotKeyByCode(code) != null) return;
            bool taken = capi.Input.HotKeys.Values.Any(k => k.CurrentMapping is { } m && m.KeyCode == (int)key && !m.Ctrl && !m.Alt && m.Shift == shift);
            capi.Input.RegisterHotKey(code, Lang.Get("kinandcraft:" + code + "-key"), taken ? GlKeys.Unknown : key, HotkeyType.GUIOrOtherControls, false, false, shift);
        }

        // For trials and for the button in other windows.
        internal void Show(int which)
        {
            if (page == ChroniclePage) chronicle.Leave();
            page = which;
            if (!IsOpened()) TryOpen(); else { Opened(); Compose(); }
        }

        void Opened() { if (page == 1) buildings.Open(); else if (page == DaysPage) days.Open(); else if (page == LandsPage) lands.Open(); else if (page > 1 && page != ChroniclePage) affairs.Open(page); }

        public override string ToggleKeyCombinationCode => Key;

        // The villagers in view who have a home here. The game sends the others only when the player comes closer. Of two
        // villages in view it is the one whose people are closer.
        IEnumerable<Resident> People()
        {
            var all = capi.World.LoadedEntities.Values.OfType<Resident>().Where(r => r.Alive && r.Read("home") != "").ToArray();
            string village = all.MinBy(r => r.Pos.SquareDistanceTo(capi.World.Player.Entity.Pos))?.Read("village");
            return all.Where(r => r.Read("village") == village).OrderBy(r => r.GetName(), StringComparer.CurrentCulture).ThenBy(r => r.EntityId);
        }

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            Opened();
            Compose();
        }

        public override void OnGuiClosed()
        {
            buildings.KeepName();
            lands.KeepName();
            chronicle.Leave();
            if (page == ChroniclePage) page = 0;
            base.OnGuiClosed();
        }

        public override void OnKeyDown(KeyEvent args)
        {
            if (page == ChroniclePage) chronicle.OnKeyDown(args);
            if (!args.Handled) base.OnKeyDown(args);
            if (page == 1 && args.KeyCode == (int)GlKeys.Enter) buildings.KeepName();
            if (page == LandsPage && args.KeyCode == (int)GlKeys.Enter) lands.Later();
        }

        public override void OnMouseDown(MouseEvent args)
        {
            if (page == ChroniclePage) chronicle.OnMouseDown(args);
            if (!args.Handled) base.OnMouseDown(args);
        }

        void Turn(int to)
        {
            buildings.KeepName();
            lands.KeepName();
            if (page == ChroniclePage) chronicle.Leave();
            page = to;
            Opened();
            capi.Event.EnqueueMainThreadTask(() => { if (IsOpened()) Compose(); }, "village-page");
        }

        void Compose()
        {
            if (page == ChroniclePage)
            {
                var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
                var tabs = ElementBounds.Fixed(0, 26, Wide, 28);
                SingleComposer = chronicle.Compose(Begin(background, tabs), tabs);
            }
            else if (page == 1) ComposeBuildings(); else if (page == DaysPage) ComposeDays(); else if (page == LandsPage) ComposeLand(); else if (page > 1) ComposeAffairs(); else ComposePeople();
        }

        GuiComposer Begin(ElementBounds background, ElementBounds tabs)
        {
            background.BothSizing = ElementSizing.FitToChildren;
            var font = CairoFont.WhiteSmallText();
            GuiTab[] tabbed;
            var made = capi.Gui.CreateCompo("village-people", ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle)).AddShadedDialogBG(background)
                .AddDialogTitleBar(Lang.Get("kinandcraft:village-title"), () => TryClose())
                .BeginChildElements(background)
                .AddHorizontalTabs(tabbed = new GuiTab[] { new() { Name = Lang.Get("kinandcraft:map-tab-people"), DataInt = 0 }, new() { Name = Lang.Get("kinandcraft:map-tab-land"), DataInt = LandsPage },
                    new() { Name = Lang.Get("kinandcraft:map-tab-buildings"), DataInt = 1 },
                    new() { Name = Lang.Get("kinandcraft:map-tab-affairs"), DataInt = 2 }, new() { Name = Lang.Get("kinandcraft:map-tab-places"), DataInt = 3 },
                    new() { Name = Lang.Get("kinandcraft:map-tab-mods"), DataInt = 4 }, new() { Name = Lang.Get("kinandcraft:map-tab-chronicle"), DataInt = ChroniclePage },
                    new() { Name = Lang.Get("kinandcraft:map-tab-days"), DataInt = DaysPage } },
                    tabs, Turn, font, font.Clone().WithColor(GuiStyle.ActiveButtonTextColor), "tabs");
            made.GetHorizontalTabs("tabs").activeElement = Array.FindIndex(tabbed, t => t.DataInt == page);
            return made;
        }

        void ComposeBuildings()
        {
            var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            var tabs = ElementBounds.Fixed(0, 26, buildings.Wide, 28);
            var made = Begin(background, tabs);
            var sheet = chronicle.Bind(made, tabs, 1, buildings.Wide, Lang.Get("kinandcraft:map-tab-buildings"), out var body);
            sheet.fixedHeight = 56 + buildings.High;
            buildings.Compose(made, body);
            var close = ElementBounds.Fixed(EnumDialogArea.RightFixed, 0, 10, 0, 0).WithFixedPadding(20, 4).FixedUnder(sheet);
            var guide = ElementBounds.Fixed(0, 10, 0, 0).WithFixedPadding(20, 4).FixedUnder(sheet);
            SingleComposer = made.AddSmallButton(Lang.Get("kinandcraft:map-guide"), () => TryClose() && Handbook.Open(capi, Handbook.Rooms), guide, EnumButtonStyle.Normal, "guide")
                .AddSmallButton(Lang.Get("general-close"), TryClose, close).EndChildElements().Compose();
            buildings.Composed(SingleComposer);
        }

        void ComposeLand() // The map of the land, with the zones of the player.
        {
            var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            var tabs = ElementBounds.Fixed(0, 26, lands.Wide, 28);
            var made = Begin(background, tabs);
            var sheet = chronicle.Bind(made, tabs, LandsPage, lands.Wide, lands.View.Name is { } name ? Lang.Get("kinandcraft:land-of", name) : Lang.Get("kinandcraft:map-tab-land"), out var body);
            sheet.fixedHeight = 56 + lands.High + 20;
            lands.Compose(made, body);
            var close = ElementBounds.Fixed(EnumDialogArea.RightFixed, 0, 10, 0, 0).WithFixedPadding(20, 4).FixedUnder(sheet);
            var whole = ElementBounds.Fixed(0, 10, 0, 0).WithFixedPadding(20, 4).FixedUnder(sheet);
            SingleComposer = made.AddSmallButton(Lang.Get("kinandcraft:land-whole"), () => { lands.Whole(); return true; }, whole, EnumButtonStyle.Normal, "whole")
                .AddSmallButton(Lang.Get("general-close"), TryClose, close).EndChildElements().Compose();
            lands.Composed(SingleComposer);
        }

        void ComposeDays() // #546
        {
            var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            var tabs = ElementBounds.Fixed(0, 26, DayPage.Wide, 28);
            var made = Begin(background, tabs);
            var sheet = chronicle.Bind(made, tabs, DaysPage, DayPage.Wide, Lang.Get("kinandcraft:map-tab-days"), out var body);
            sheet.fixedHeight = 56 + Math.Max(156, days.Compose(made, body));
            var close = ElementBounds.Fixed(EnumDialogArea.RightFixed, 0, 10, 0, 0).WithFixedPadding(20, 4).FixedUnder(sheet);
            SingleComposer = made.AddSmallButton(Lang.Get("general-close"), TryClose, close).EndChildElements().Compose();
            days.Composed(SingleComposer);
        }

        void ComposeAffairs()
        {
            var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            var tabs = ElementBounds.Fixed(0, 26, AffairsPage.Wide, 28);
            var made = Begin(background, tabs);
            var sheet = chronicle.Bind(made, tabs, page, AffairsPage.Wide, affairs.Heading, out var body);
            double used = affairs.Compose(made, body);
            sheet.fixedHeight = 56 + Math.Max(156, used);
            if (page >= 3 && used <= 98) chronicle.Tailpiece(made, body, page, AffairsPage.Wide);
            var close = ElementBounds.Fixed(EnumDialogArea.RightFixed, 0, 10, 0, 0).WithFixedPadding(20, 4).FixedUnder(sheet);
            if (page == 2)
            {
                var guide = ElementBounds.Fixed(0, 10, 0, 0).WithFixedPadding(20, 4).FixedUnder(sheet);
                made.AddSmallButton(Lang.Get("kinandcraft:map-start-guide"), () => TryClose() && Handbook.Open(capi, Handbook.First), guide, EnumButtonStyle.Normal, "guide");
            }
            SingleComposer = made.AddSmallButton(Lang.Get("general-close"), TryClose, close).EndChildElements().Compose();
            affairs.Composed(SingleComposer);
        }

        void ComposePeople()
        {
            var rows = People().Select(r => (IFlatListItem)new Row(r)).ToList();
            string goal = wants = Goal();
            int top = goal == "" ? 137 : 163;
            // Match the flat list's five-unit spacing. Start on whole rows, and
            // keep fixed rules off the text when the list is free to scroll.
            const int spacing = 5, pitch = Cell + spacing;
            int room = (int)(capi.Render.FrameHeight / RuntimeEnv.GUIScale) - top - 96;
            int visible = Math.Clamp(room / pitch, 2, Math.Min(High / pitch, Math.Max(3, rows.Count)));
            int height = visible * pitch + spacing;
            var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            var tabs = ElementBounds.Fixed(0, 26, Wide, 28);
            var made = Begin(background, tabs);
            var sheet = chronicle.Bind(made, tabs, 0, Wide + 30, Lang.Get("kinandcraft:map-tab-people"), out var body);
            sheet.fixedHeight = top + height - 60 + 11;
            var list = ElementBounds.Fixed(0, top, Wide, height);
            clip = list.ForkBoundingParent();
            var inset = list.FlatCopy().FixedGrow(6).WithFixedOffset(-3, -3);
            var scroll = inset.CopyOffsetedSibling(3 + Wide + 7).WithFixedWidth(20);
            var close = ElementBounds.Fixed(EnumDialogArea.RightFixed, 0, 0, 0, 0).WithFixedPadding(20, 4).FixedUnder(clip, 18);
            var count = ElementBounds.Fixed(0, 0, 400, 25).FixedUnder(clip, 21);
            for (int row = 0; row <= (rows.Count > visible ? 0 : visible); row++)
                ChronicleBook.Rule(made, ElementBounds.Fixed(0, top + row * pitch, Wide, 1));
            var heading = ChronicleBook.Letter(true, true);
            SingleComposer = made
                .AddStaticText(Lang.Get("kinandcraft:people-name"), heading, ElementBounds.Fixed(6, 110, 195, 22))
                .AddStaticText(Lang.Get("kinandcraft:people-doing"), heading, ElementBounds.Fixed(215, 110, 235, 22))
                .AddStaticText(Lang.Get("kinandcraft:people-traits"), heading, ElementBounds.Fixed(465, 110, 183, 22))
                .AddDynamicText(goal, ChronicleBook.Letter(true), ElementBounds.Fixed(4, 136, Wide, 25), "goal")
                .BeginClip(clip)
                .AddInteractiveElement(new GuiElementFlatList(capi, list, n => about(((Row)rows[n]).Person), rows) { unscaledCellHeight = Cell, unscaledCellSpacing = spacing }, "people")
                .EndClip().AddVerticalScrollbar(Scroll, scroll, "scrollbar")
                .AddStaticText(rows.Count == 0 ? Lang.Get("kinandcraft:village-empty") : Lang.Get("kinandcraft:village-count", rows.Count),
                    CairoFont.WhiteDetailText(), count)
                .AddSmallButton(Lang.Get("general-close"), TryClose, close)
                .EndChildElements().Compose();
            SingleComposer.GetScrollbar("scrollbar").SetHeights(height, (float)List.insideBounds.fixedHeight);
        }

        // #279. What the village works toward, as its people say it.
        string wants;
        string Goal() => People().Select(r => Membership.Say(r.Read("goal"))).FirstOrDefault(g => g != "") ?? "";

        GuiElementFlatList List => SingleComposer?.GetElement("people") as GuiElementFlatList;

        void Scroll(float to)
        {
            if (List == null) return;
            List.insideBounds.fixedY = 3 - to;
            List.insideBounds.CalcWorldBounds();
        }

        // Somebody new, or somebody who left.
        public override void OnFinalizeFrame(float dt)
        {
            base.OnFinalizeFrame(dt);
            if (!IsOpened()) return;
            if (page == ChroniclePage) { chronicle.Update(); return; }
            if (page == DaysPage)
            {
                if (days.Changed(SingleComposer, dt)) capi.Event.EnqueueMainThreadTask(() => { if (IsOpened() && page == DaysPage) Compose(); }, "village-changed");
                return;
            }
            if (page == LandsPage)
            {
                if (lands.Changed(SingleComposer, dt)) capi.Event.EnqueueMainThreadTask(() => { if (IsOpened() && page == LandsPage) Compose(); }, "village-changed");
                return;
            }
            if (page is > 1 and < ChroniclePage)
            {
                if (affairs.Changed(SingleComposer, dt)) capi.Event.EnqueueMainThreadTask(() => { if (IsOpened() && page is > 1 and < ChroniclePage) Compose(); }, "village-changed");
                return;
            }
            if ((check += dt) < 1 && !(page == 1 && buildings.News)) return;
            check = 0;
            if (page == 1)
            {
                if (buildings.Changed(SingleComposer)) capi.Event.EnqueueMainThreadTask(() => { if (IsOpened() && page == 1) Compose(); }, "village-changed");
                return;
            }
            if (List != null && (wants != Goal() || !List.Elements.Cast<Row>().Select(r => r.Person).SequenceEqual(People())))
                capi.Event.EnqueueMainThreadTask(() => { if (IsOpened() && page == 0) Compose(); }, "village-changed");
        }

        public override void Dispose()
        {
            chronicle.Dispose();
            buildings.Dispose();
            base.Dispose();
        }

        // One villager: portrait, name and trade, what they do now, and their traits.
        sealed class Row : IFlatListItem
        {
            const int Face = 58, Doing = 215, Traits = 465;
            internal readonly Resident Person;
            readonly (int X, CairoFont Font, Func<string> Text)[] columns;
            readonly LoadedTexture[] drawn;
            readonly string[] shown;
            readonly ElementBounds frame = ElementBounds.FixedSize(Face - 8, Cell - 6);

            internal Row(Resident person)
            {
                Person = person;
                columns = new (int, CairoFont, Func<string>)[]
                {
                    (Face, ChronicleBook.Letter(false, true), () => person.GetName() + "\n" + person.Read("trade")),
                    (Doing, ChronicleBook.Letter(true), () => person.Read("activity")),
                    (Traits, ChronicleBook.Letter(true), person.TraitNames)
                };
                drawn = new LoadedTexture[columns.Length];
                shown = new string[columns.Length];
                frame.ParentBounds = ElementBounds.Empty;
            }

            public bool Visible => true;

            public void RenderListEntryTo(ICoreClientAPI capi, float dt, double x, double y, double width, double height)
            {
                double top = y - GuiElement.scaled(5);
                for (int n = 0; n < columns.Length; n++)
                {
                    var (at, font, text) = columns[n];
                    string now = text() ?? "";
                    if (now != shown[n])
                    {
                        int wide = (n + 1 < columns.Length ? columns[n + 1].X : Wide) - at - 12;
                        drawn[n]?.Dispose();
                        drawn[n] = now == "" ? null : capi.Gui.TextTexture.GenTextTexture(now, font, (int)GuiElement.scaled(wide), (int)GuiElement.scaled(Cell - 8),
                            null, EnumTextOrientation.Left);
                        shown[n] = now;
                    }
                    if (drawn[n] != null) capi.Render.Render2DTexturePremultipliedAlpha(drawn[n].TextureId, x + GuiElement.scaled(at), top + GuiElement.scaled(4), drawn[n].Width, drawn[n].Height);
                }
                if (!Person.Drawable) return;
                frame.fixedX = x / RuntimeEnv.GUIScale + 4;
                frame.fixedY = top / RuntimeEnv.GUIScale;
                frame.CalcWorldBounds();
                capi.Render.PushScissor(frame, true);
                capi.Render.RenderEntityToGui(dt, Person, x - GuiElement.scaled(22), top + GuiElement.scaled(4), GuiElement.scaled(100), VillagerWindow.Front, (float)GuiElement.scaled(58), -1);
                capi.Render.PopScissor();
            }

            public void Dispose()
            {
                foreach (var texture in drawn) texture?.Dispose();
            }
        }
    }
}
