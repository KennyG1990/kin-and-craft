using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #172. Opens with a right click. Made of the same parts, sizes and fonts as the game's windows for traders and characters.
    internal sealed partial class VillagerWindow : GuiDialog
    {
        const int Wide = 600, High = 440, Portrait = 180;
        static readonly string[] TabNames = { "Talk", "Person", "Abilities", "Memories", "Needs" };
        const int Self = 1, Abilities = 2, Needs = 4;
        static VillagerWindow open;

        readonly Resident person;
        readonly Action<Resident> freely;
        readonly List<(string Who, string Line)> said = new();
        ElementBounds clip, picture;
        readonly bool far; // Opened from the list of the village, where nobody has to stand close.
        int tab;
        internal const float Front = -1.27f; // The same view as in the player's own window.
        float turn, check;
        string shown;

        VillagerWindow(ICoreClientAPI api, Resident person, Action<Resident> freely, bool far) : base(api)
        {
            this.far = far;
            tab = far ? 1 : 0;
            this.person = person;
            this.freely = freely;
            said.Add((person.GetName(), person.Greeting()));
            if (person.Applies() is { } applies) said.Add((person.GetName(), applies));
            if (!far) channel = person.GetBehavior<PactChannel>();
            Send("replies");
        }

        internal static void Show(ICoreClientAPI api, Resident person, Action<Resident> freely, bool far = false)
        {
            if (open?.IsOpened() == true)
            {
                if (ReferenceEquals(open.person, person) && open.far == far) return;
                open.TryClose();
            }
            open = new VillagerWindow(api, person, freely, far);
            open.Compose();
            open.TryOpen();
        }

        public override string ToggleKeyCombinationCode => null;
        public override bool UnregisterOnClose => true;
        double Now => capi.World.Calendar.TotalHours;
        double Day => capi.World.Calendar.HoursPerDay;

        void Compose()
        {
            var page = person.Page();
            shown = Shown(page);
            var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            background.BothSizing = ElementSizing.FitToChildren;
            var dialog = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.RightMiddle)
                .WithFixedAlignmentOffset(-GuiStyle.DialogToScreenPadding, 0);
            // Talking takes both of them in the same place.
            var tabs = TabNames.Select((name, i) => new GuiTab { Name = Lang.Get("kinandcraft:tab-" + name.ToLowerInvariant()), DataInt = i })
                .Where(t => !far || t.DataInt > 0).ToArray();
            var font = CairoFont.WhiteSmallText();

            var text = ElementBounds.Fixed(0, 30, Wide, High);
            clip = text.ForkBoundingParent();
            var inset = text.FlatCopy().FixedGrow(3).WithFixedOffset(-2, -2);
            var scroll = inset.CopyOffsetedSibling(3 + text.fixedWidth + 7).WithFixedWidth(20);
            var left = ElementBounds.Fixed(EnumDialogArea.LeftFixed, 0, 0, 0, 0).WithFixedPadding(8, 5);
            var right = ElementBounds.Fixed(EnumDialogArea.RightFixed, 0, 0, 0, 0).WithFixedPadding(8, 5);

            var c = capi.Gui.CreateCompo("villager", dialog).AddShadedDialogBG(background)
                .AddDialogTitleBar(page.Name + ", " + page.Trade.ToLowerInvariant(), () => TryClose())
                .AddHorizontalTabs(tabs, ElementBounds.Fixed(0, -24, 520, 25), Turn, CairoFont.WhiteDetailText(),
                    CairoFont.WhiteDetailText().WithColor(GuiStyle.ActiveButtonTextColor), "tabs")
                .BeginChildElements(background);
            c.GetHorizontalTabs("tabs").activeElement = Array.FindIndex(tabs, t => t.DataInt == tab);
            picture = null;
            if (tab is Self or Abilities)
            {
                picture = ElementBounds.Fixed(0, 30, Portrait, High);
                c.AddInset(picture, 0);
                if (tab == Self) c.AddRichtext(VtmlUtil.Richtextify(capi, About(page), font), ElementBounds.Fixed(Portrait + 20, 34, Wide - Portrait + 10, High), "text");
                else Able(c, font);
                clip = null;
            }
            else
            {
                c.BeginClip(clip).AddInset(inset, 3)
                    .AddRichtext(tab == 0 ? Talk(page, font) : VtmlUtil.Richtextify(capi, tab == Needs ? NeedsText(page) : Remembered(page), font),
                        text.FlatCopy().WithFixedPadding(5).WithFixedSize(Wide - 10, High - 10), "text")
                    .EndClip().AddVerticalScrollbar(Scroll, scroll, "scrollbar");
            }
            var under = clip ?? picture;
            c.AddSmallButton(Lang.Get("Goodbye!"), () => { TryClose(); return true; }, left.FixedUnder(under, 20));
            if (tab == Self && person.Read("patron") == Resident.Mark(capi.World.Player.PlayerUID, person.Read("identity")))
            {
                var later = right.FixedUnder(under, 20);
                c.AddSmallButton(Lang.Get("kinandcraft:bed-later"), () => Shift(.5), later);
                c.AddSmallButton(Lang.Get("kinandcraft:bed-earlier"), () => Shift(-.5), later.FlatCopy().WithFixedAlignmentOffset(-170, 0));
            }
            SingleComposer = c.EndChildElements().Compose();
            Size();
        }

        void Turn(int to) { tab = to; stays = Environment.TickCount64 + 6000; Compose(); }

        // The new time shows as soon as the server has it.
        bool Shift(double hours)
        {
            person.AskBedtime(capi, hours);
            check = .7f;
            return true;
        }

        // As in a talk with a trader: what was said, and under it the numbered replies.
        RichTextComponentBase[] Talk(VillagerPage page, CairoFont font)
        {
            var parts = new List<RichTextComponentBase>();
            foreach (var (who, line) in said)
                parts.AddRange(VtmlUtil.Richtextify(capi, $"<strong>{Plain(who)}:</strong> {Plain(line)}\n\n", font));
            if (request != null && doing != "replies")
                parts.AddRange(VtmlUtil.Richtextify(capi, "<i>" + Plain(Lang.Get("kinandcraft:say-thinking", person.GetName())) + "</i>\n\n", font));
            int number = 1;
            var choices = Choices().ToArray();
            string now = string.Join("\n", choices.Select(c => c.Text));
            if (now != listed) (listed, changed) = (now, Environment.TickCount64);
            foreach (var (text, act) in choices)
            {
                parts.Add(new LinkTextComponent(capi, number++ + ". " + text, font, _ => Choose(act)));
                parts.Add(new RichTextComponent(capi, "\n", font));
            }
            return parts.ToArray();
        }

        // To one of the other windows, once this one is gone.
        bool Leave(Action<Resident> to)
        {
            capi.Event.EnqueueMainThreadTask(() => { TryClose(); to(person); }, "villager-next");
            return true;
        }

        string About(VillagerPage page)
        {
            var lines = new List<string> { $"<font size=\"24\"><strong>{Plain(page.Name)}</strong></font>", Plain(page.Trade) + (page.Standing == "" ? "" : " · " + Plain(page.Standing)), "" };
            foreach (var (name, text, _) in page.Traits) lines.Add($"<strong>{Plain(name)}</strong>\n{Plain(text)}\n");
            lines.Add(Lang.Get("kinandcraft:person-doing", Plain(page.Doing)));
            lines.Add(Lang.Get("kinandcraft:person-bed", page.Home == "" ? Lang.Get("kinandcraft:person-none") : page.Home));
            lines.Add(Lang.Get("kinandcraft:person-workplace", page.Workplace == "" ? Lang.Get("kinandcraft:person-none") : page.Workplace));
            lines.Add(Lang.Get("kinandcraft:person-sleep", VillagerPage.Clock(page.Rest.Bedtime), VillagerPage.Clock(page.Rest.Bedtime + page.Rest.Length)));
            if (person is Child child) lines.Add(Lang.Get("kinandcraft:person-needs", child.Needs.All.Select(n => (object)(int)Math.Round(n.Level)).ToArray()));
            if (page.Story != "") lines.Add("\n<i>" + Plain(page.Story) + "</i>");
            return string.Join("\n", lines);
        }

        // #280. The character sheet: how far they got, how they learn, every gift, and what they like and believe in.
        void Able(GuiComposer c, CairoFont font)
        {
            var sheet = person.Sheet;
            double y = 34; const int from = Portrait + 20, wide = Wide - Portrait + 10, half = 150;
            void Lines(string text, double x, double width) => c.AddRichtext(VtmlUtil.Richtextify(capi, text, font), ElementBounds.Fixed(x, y, width, High));
            static string Say(string key) => Plain(Lang.Get("kinandcraft:" + key));
            static string Trait(string code) => $"<strong>{Say("trait-" + code)}</strong>\n{Say("trait-" + code + "-text")}\n";
            Lines(Trait("hand-" + Sheet.Hands[sheet.Hand]) + "\n" + Trait("wits-" + Sheet.Heads[sheet.Wits]), from, wide);
            y += 100;
            // Two columns, so that the eye finds the best and the worst at once.
            Lines(string.Join("\n", Sheet.Fields.Select(f => Say("field-" + f))), from, half);
            Lines(string.Join("\n", Sheet.Fields.Select(f => $"<font color=\"{Shades[sheet.Gift(f)]}\">{Say("gift-" + sheet.Gift(f))}</font>" +
                (f == sheet.Likes ? ", " + Say("gift-likes") : f == sheet.Hates ? ", " + Say("gift-hates") : ""))), from + half, wide - half);
            y += 18.5 * Sheet.Fields.Length + 16;
            Lines(Trait("faith-" + sheet.Faith), from, wide);
        }
        static readonly string[] Shades = { "#B0564A", "#C09070", "#CFC8BC", "#A9C08A", "#7FCF6B" };

        string Remembered(VillagerPage page)
        {
            var all = page.Memories(Now, Day).ToArray();
            return all.Length == 0 ? Lang.Get("kinandcraft:memories-none") :
                string.Join("\n\n", all.Select(m => $"<font color=\"#C1A77C\">{Plain(m.When)}</font>\n{Plain(m.Text)}"));
        }

        string NeedsText(VillagerPage page) => TradeNeeds.FormatVtml(
            TradeNeeds.Parse(page.Needs) ?? TradeNeeds.Catalog(page.Trade, page.Home, page.Workplace));

        static string Plain(string text) => (text ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        void Size()
        {
            if (SingleComposer.GetScrollbar("scrollbar") is not { } bar) return;
            var text = SingleComposer.GetRichtext("text");
            text.CalcHeightAndPositions();
            bar.Bounds.CalcWorldBounds();
            bar.SetHeights((float)clip.fixedHeight, (float)text.Bounds.fixedHeight + 10);
            if (tab == 0) bar.ScrollToBottom();
        }

        void Scroll(float to)
        {
            var bounds = SingleComposer.GetRichtext("text").Bounds;
            bounds.fixedY = 5 - to;
            bounds.CalcWorldBounds();
        }

        // Replies can be chosen with 1 to 9, as in the game's own talks, and the tenth with 0.
        public override void OnKeyDown(KeyEvent args)
        {
            int number = args.KeyCode == (int)GlKeys.Number0 ? 9 : args.KeyCode - (int)GlKeys.Number1;
            if (tab == 0 && number is >= 0 and < 10 && Press(number))
            {
                args.Handled = true;
                return;
            }
            base.OnKeyDown(args);
        }

        public override void OnRenderGUI(float dt)
        {
            base.OnRenderGUI(dt);
            if (picture == null || !person.Drawable) return;
            turn += dt / 3;
            capi.Render.GlPushMatrix();
            if (focused) capi.Render.GlTranslate(0, 0, 150);
            capi.Render.GlRotate(-14, 1, 0, 0);
            var light = new Matrixf().Identity().RotateXDeg(-14).TransformVector(new Vec4f(-1, -1, 0, 0).NormalizeXYZ());
            var shader = capi.Render.CurrentActiveShader;
            shader.Uniform("lightPosition", light.X, light.Y, light.Z);
            double pad = GuiElement.scaled(GuiElementItemSlotGridBase.unscaledSlotPadding);
            capi.Render.PushScissor(picture);
            capi.Render.RenderEntityToGui(dt, person, picture.renderX + pad - GuiElement.scaled(48), picture.renderY + pad - GuiElement.scaled(-20),
                GuiElement.scaled(250), Front + (float)Math.Sin(turn) * .4f, (float)GuiElement.scaled(140), -1);
            capi.Render.PopScissor();
            capi.Render.GlPopMatrix();
            shader.Uniform("lightPosition", .7071068f, -.7071068f, 0);
        }

        public override void OnFinalizeFrame(float dt)
        {
            base.OnFinalizeFrame(dt);
            if (!IsOpened()) return;
            var self = capi.World.Player.Entity;
            if (!person.Alive || !ReferenceEquals(capi.World.GetEntityById(person.EntityId), person) ||
                !far && (self.Pos.Dimension != person.Pos.Dimension || self.Pos.SquareDistanceTo(person.Pos) > 36 && Environment.TickCount64 > stays))
            {
                capi.Event.EnqueueMainThreadTask(() => TryClose(), "villager-away");
                return;
            }
            Listen();
            // New work or another bed shows up without opening the window again.
            if ((check += dt) < 1 || tab == 0) return;
            check = 0;
            if (Shown(person.Page()) != shown) capi.Event.EnqueueMainThreadTask(() => { if (IsOpened()) Compose(); }, "villager-changed");
        }

        string Shown(VillagerPage page) => tab == Self ? About(page) : tab == Abilities ? person.Read("sheet") : tab == Needs ? page.Needs : page.Work.Length.ToString();
    }
}
