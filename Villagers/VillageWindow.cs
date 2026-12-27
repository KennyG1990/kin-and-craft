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
        readonly BuildingPage buildings;
        readonly AffairsPage affairs;
        int page;
        ElementBounds clip;
        float check;

        internal VillageWindow(ICoreClientAPI api, Action<Resident> about) : base(api)
        {
            this.about = about;
            void Again() => api.Event.EnqueueMainThreadTask(() => { if (IsOpened()) Compose(); }, "village-page");
            buildings = new(api, Again);
            affairs = new(api, Again);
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
            page = which;
            if (!IsOpened()) TryOpen(); else { Opened(); Compose(); }
        }

        void Opened() { if (page == 1) buildings.Open(); else if (page > 1) affairs.Open(page); }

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
            base.OnGuiClosed();
        }

        public override void OnKeyDown(KeyEvent args)
        {
            base.OnKeyDown(args);
            if (page == 1 && args.KeyCode == (int)GlKeys.Enter) buildings.KeepName();
        }

        void Turn(int to)
        {
            buildings.KeepName();
            page = to;
            Opened();
            capi.Event.EnqueueMainThreadTask(() => { if (IsOpened()) Compose(); }, "village-page");
        }

        void Compose()
        {
            if (page == 1) ComposeBuildings(); else if (page > 1) ComposeAffairs(); else ComposePeople();
        }

        GuiComposer Begin(ElementBounds background, ElementBounds tabs)
        {
            background.BothSizing = ElementSizing.FitToChildren;
            var font = CairoFont.WhiteSmallText();
            var made = capi.Gui.CreateCompo("village-people", ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle)).AddShadedDialogBG(background)
                .AddDialogTitleBar(Lang.Get("kinandcraft:village-title"), () => TryClose())
                .BeginChildElements(background)
                .AddHorizontalTabs(new GuiTab[] { new() { Name = Lang.Get("kinandcraft:map-tab-people"), DataInt = 0 }, new() { Name = Lang.Get("kinandcraft:map-tab-buildings"), DataInt = 1 },
                    new() { Name = Lang.Get("kinandcraft:map-tab-affairs"), DataInt = 2 }, new() { Name = Lang.Get("kinandcraft:map-tab-places"), DataInt = 3 },
                    new() { Name = Lang.Get("kinandcraft:map-tab-mods"), DataInt = 4 } },
                    tabs, Turn, font, font.Clone().WithColor(GuiStyle.ActiveButtonTextColor), "tabs");
            made.GetHorizontalTabs("tabs").activeElement = page;
            return made;
        }

        void ComposeBuildings()
        {
            var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            var tabs = ElementBounds.Fixed(0, 26, BuildingPage.Wide, 28);
            var made = Begin(background, tabs);
            buildings.Compose(made, tabs);
            var close = ElementBounds.Fixed(EnumDialogArea.RightFixed, 0, 30 + BuildingPage.High, 0, 0).WithFixedPadding(20, 4).FixedUnder(tabs);
            var guide = ElementBounds.Fixed(0, 30 + BuildingPage.High, 0, 0).WithFixedPadding(20, 4).FixedUnder(tabs);
            SingleComposer = made.AddSmallButton(Lang.Get("kinandcraft:map-guide"), () => TryClose() && Handbook.Open(capi, Handbook.Rooms), guide, EnumButtonStyle.Normal, "guide")
                .AddSmallButton(Lang.Get("general-close"), TryClose, close).EndChildElements().Compose();
            buildings.Composed(SingleComposer);
        }

        void ComposeAffairs()
        {
            var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            var tabs = ElementBounds.Fixed(0, 26, AffairsPage.Wide, 28);
            var made = Begin(background, tabs);
            double high = affairs.Compose(made, tabs);
            var close = ElementBounds.Fixed(EnumDialogArea.RightFixed, 0, high + 12, 0, 0).WithFixedPadding(20, 4).FixedUnder(tabs);
            if (page == 2)
            {
                var guide = ElementBounds.Fixed(0, high + 12, 0, 0).WithFixedPadding(20, 4).FixedUnder(tabs);
                made.AddSmallButton(Lang.Get("kinandcraft:map-start-guide"), () => TryClose() && Handbook.Open(capi, Handbook.First), guide, EnumButtonStyle.Normal, "guide");
            }
            SingleComposer = made.AddSmallButton(Lang.Get("general-close"), TryClose, close).EndChildElements().Compose();
            affairs.Composed(SingleComposer);
        }

        void ComposePeople()
        {
            var rows = People().Select(r => (IFlatListItem)new Row(r)).ToList();
            string goal = wants = Goal();
            int top = goal == "" ? 64 : 100;
            var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            var tabs = ElementBounds.Fixed(0, 26, Wide, 28);
            var list = ElementBounds.Fixed(0, top, Wide, High);
            clip = list.ForkBoundingParent();
            var inset = list.FlatCopy().FixedGrow(6).WithFixedOffset(-3, -3);
            var scroll = inset.CopyOffsetedSibling(3 + Wide + 7).WithFixedWidth(20);
            var close = ElementBounds.Fixed(EnumDialogArea.RightFixed, 0, 0, 0, 0).WithFixedPadding(20, 4).FixedUnder(clip, 18);
            var count = ElementBounds.Fixed(0, 0, 400, 25).FixedUnder(clip, 21);
            SingleComposer = Begin(background, tabs)
                .AddDynamicText(goal, CairoFont.WhiteSmallText(), ElementBounds.Fixed(2, 66, Wide, 25), "goal")
                .BeginClip(clip).AddInset(inset, 3)
                .AddInteractiveElement(new GuiElementFlatList(capi, list, n => about(((Row)rows[n]).Person), rows) { unscaledCellHeight = Cell }, "people")
                .EndClip().AddVerticalScrollbar(Scroll, scroll, "scrollbar")
                .AddStaticText(rows.Count == 0 ? Lang.Get("kinandcraft:village-empty") : Lang.Get("kinandcraft:village-count", rows.Count),
                    CairoFont.WhiteDetailText(), count)
                .AddSmallButton(Lang.Get("general-close"), TryClose, close)
                .EndChildElements().Compose();
            SingleComposer.GetScrollbar("scrollbar").SetHeights(High, (float)List.insideBounds.fixedHeight);
        }

        // #279. What the village works toward, as its people say it.
        string wants;
        string Goal() => People().Select(r => Membership.Say(r.Read("goal"))).FirstOrDefault(g => g != "") ?? "";

        GuiElementFlatList List => (GuiElementFlatList)SingleComposer.GetElement("people");

        void Scroll(float to)
        {
            List.insideBounds.fixedY = 3 - to;
            List.insideBounds.CalcWorldBounds();
        }

        // Somebody new, or somebody who left.
        public override void OnFinalizeFrame(float dt)
        {
            base.OnFinalizeFrame(dt);
            if (!IsOpened()) return;
            if (page > 1)
            {
                if (affairs.Changed(SingleComposer, dt)) capi.Event.EnqueueMainThreadTask(() => { if (IsOpened() && page > 1) Compose(); }, "village-changed");
                return;
            }
            if ((check += dt) < 1 && !(page == 1 && buildings.News)) return;
            check = 0;
            if (page == 1)
            {
                if (buildings.Changed(SingleComposer)) capi.Event.EnqueueMainThreadTask(() => { if (IsOpened()) Compose(); }, "village-changed");
                return;
            }
            if (wants != Goal() || !List.Elements.Cast<Row>().Select(r => r.Person).SequenceEqual(People()))
                capi.Event.EnqueueMainThreadTask(() => { if (IsOpened()) Compose(); }, "village-changed");
        }

        public override void Dispose()
        {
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
                    (Face, CairoFont.WhiteSmallText(), () => person.GetName() + "\n" + person.Read("trade")),
                    (Doing, CairoFont.WhiteDetailText(), () => person.Read("activity")),
                    (Traits, CairoFont.WhiteDetailText(), person.TraitNames)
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
