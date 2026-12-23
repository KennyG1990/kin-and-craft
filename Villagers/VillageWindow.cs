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
    internal sealed class VillageWindow : GuiDialog
    {
        internal const string Key = "village";
        const int Wide = 660, High = 432, Cell = 67;
        readonly Action<Resident> about;
        ElementBounds clip;
        float check;

        internal VillageWindow(ICoreClientAPI api, Action<Resident> about) : base(api)
        {
            this.about = about;
            if (api.Input.GetHotKeyByCode(Key) == null)
            {
                bool taken = api.Input.HotKeys.Values.Any(k => k.CurrentMapping is { } m &&
                    m.KeyCode == (int)GlKeys.K && !m.Ctrl && !m.Alt && !m.Shift);
                api.Input.RegisterHotKey(Key, Lang.Get("villagersample:village-key"), taken ? GlKeys.Unknown : GlKeys.K, HotkeyType.GUIOrOtherControls);
            }
            api.Input.SetHotKeyHandler(Key, _ => { Toggle(); return true; });
        }

        public override string ToggleKeyCombinationCode => Key;

        // The villagers in view who have a home here. The game sends the others only when the player comes closer.
        IEnumerable<Resident> People() => capi.World.LoadedEntities.Values.OfType<Resident>()
            .Where(r => r.Alive && r.Read("home") != "").OrderBy(r => r.GetName(), StringComparer.CurrentCulture).ThenBy(r => r.EntityId);

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            Compose();
        }

        void Compose()
        {
            var rows = People().Select(r => (IFlatListItem)new Row(r)).ToList();
            var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            background.BothSizing = ElementSizing.FitToChildren;
            var dialog = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            var list = ElementBounds.Fixed(0, 30, Wide, High);
            clip = list.ForkBoundingParent();
            var inset = list.FlatCopy().FixedGrow(6).WithFixedOffset(-3, -3);
            var scroll = inset.CopyOffsetedSibling(3 + Wide + 7).WithFixedWidth(20);
            var close = ElementBounds.Fixed(EnumDialogArea.RightFixed, 0, 0, 0, 0).WithFixedPadding(20, 4).FixedUnder(clip, 18);
            var count = ElementBounds.Fixed(0, 0, 400, 25).FixedUnder(clip, 21);
            SingleComposer = capi.Gui.CreateCompo("village-people", dialog).AddShadedDialogBG(background)
                .AddDialogTitleBar(Lang.Get("villagersample:village-title"), () => TryClose())
                .BeginChildElements(background)
                .BeginClip(clip).AddInset(inset, 3)
                .AddInteractiveElement(new GuiElementFlatList(capi, list, n => about(((Row)rows[n]).Person), rows) { unscaledCellHeight = Cell }, "people")
                .EndClip().AddVerticalScrollbar(Scroll, scroll, "scrollbar")
                .AddStaticText(rows.Count == 0 ? Lang.Get("villagersample:village-empty") : Lang.Get("villagersample:village-count", rows.Count),
                    CairoFont.WhiteDetailText(), count)
                .AddSmallButton(Lang.Get("general-close"), TryClose, close)
                .EndChildElements().Compose();
            SingleComposer.GetScrollbar("scrollbar").SetHeights(High, (float)List.insideBounds.fixedHeight);
        }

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
            if (!IsOpened() || (check += dt) < 1) return;
            check = 0;
            if (!List.Elements.Cast<Row>().Select(r => r.Person).SequenceEqual(People()))
                capi.Event.EnqueueMainThreadTask(() => { if (IsOpened()) Compose(); }, "village-changed");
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
