using System;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VillageSample
{
    // #195. The outline of a house follows where the player looks, until they put it there or give it up.
    // The server decides whether it fits and draws the outline. The text looks like the game's own hints.
    internal sealed class HousePlacer : HudElement
    {
        const float Reach = 20;
        static HousePlacer now;
        readonly Resident person;
        readonly PactChannel channel;
        readonly string plan, name;
        string spot, asked, answered, request, doing, problem;
        bool put;
        long sent, looked, rested;

        HousePlacer(ICoreClientAPI api, Resident person, PactChannel channel, string plan, string name) : base(api)
        {
            this.person = person;
            this.channel = channel;
            this.plan = plan;
            this.name = name;
        }

        internal static void Begin(ICoreClientAPI api, Resident person, PactChannel channel, string plan, string name)
        {
            now?.TryClose();
            now = new HousePlacer(api, person, channel, plan, name);
            now.Compose();
            now.TryOpen();
            now.Tell(Lang.Get("kinandcraft:place-show", person.GetName()), true);
        }

        public override bool Focusable => false;
        public override bool UnregisterOnClose => true;

        void Compose()
        {
            var dialog = new ElementBounds { Alignment = EnumDialogArea.CenterBottom, BothSizing = ElementSizing.Fixed, fixedWidth = 700, fixedHeight = 5 };
            CairoFont Font(double[] color) => CairoFont.WhiteSmallText().WithColor(color).WithStroke(new double[] { 0, 0, 0, 1 }, 2)
                .WithOrientation(EnumTextOrientation.Center);
            SingleComposer = capi.Gui.CreateCompo("kinandcraft:place", dialog.FlatCopy()).BeginChildElements(dialog)
                .AddTranspHoverText("", Font(GuiStyle.DialogDefaultTextColor), 700, ElementBounds.Fixed(0, -245, 700, 30), "good")
                .AddTranspHoverText("", Font(GuiStyle.ErrorTextColor), 700, ElementBounds.Fixed(0, -245, 700, 30), "bad")
                .AddTranspHoverText("", Font(GuiStyle.DialogDefaultTextColor), 700, ElementBounds.Fixed(0, -190, 700, 30), "keys")
                .EndChildElements().Compose();
            foreach (string key in new[] { "good", "bad", "keys" })
            {
                var text = SingleComposer.GetHoverText(key);
                text.SetFollowMouse(false);
                text.SetAutoWidth(false);
                text.SetAutoDisplay(false);
            }
            Show("keys", Lang.Get("kinandcraft:place-keys"));
        }

        void Show(string key, string text)
        {
            var line = SingleComposer.GetHoverText(key);
            line.SetNewText(text);
            line.SetVisible(text != "");
        }

        void Tell(string text, bool good)
        {
            Show("good", good ? text : "");
            Show("bad", good ? "" : text);
        }

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            capi.Event.MouseDown += Clicked;
            capi.Event.KeyDown += Pressed;
        }

        public override void OnGuiClosed()
        {
            capi.Event.MouseDown -= Clicked;
            capi.Event.KeyDown -= Pressed;
            if (doing != "build") channel.Send(capi, "noplace", null);
            if (now == this) now = null;
            base.OnGuiClosed();
        }

        // A click or a key is meant for a window while one is open.
        bool Busy => capi.Gui.OpenedGuis.Any(g => g.DialogType == EnumDialogType.Dialog);

        void Clicked(MouseEvent e)
        {
            if (e.Button != EnumMouseButton.Right || Busy) return;
            // Talking to somebody ends it, before the talk begins.
            if (capi.World.Player.CurrentEntitySelection?.Entity is Resident) { TryClose(); return; }
            e.Handled = true;
            put = spot != null;
        }

        void Pressed(KeyEvent e)
        {
            if (e.KeyCode != (int)GlKeys.Escape || Busy) return;
            e.Handled = true;
            TryClose();
        }

        // Not in the middle of drawing.
        void Stop() => capi.Event.EnqueueMainThreadTask(() => TryClose(), "villager-placed");

        public override void OnFinalizeFrame(float dt)
        {
            base.OnFinalizeFrame(dt);
            if (!IsOpened()) return;
            var self = capi.World.Player.Entity;
            if (!self.Alive || !person.Alive || !ReferenceEquals(capi.World.GetEntityById(person.EntityId), person)) { Stop(); return; }
            long time = Environment.TickCount64;
            Listen(time);
            if (request != null) return;
            // After a click the place stays as it is, until it is clear whether the house fits.
            if (put && spot != null && answered == spot)
            {
                put = false;
                if (problem == null) { Ask("build", time); return; }
                capi.Gui.PlaySound("menubutton_wood");
            }
            if (!put && time >= looked)
            {
                looked = time + 50;
                string seen = Look() ?? spot;
                if (seen != spot) rested = time + 120;
                spot = seen;
            }
            // Checking a place takes the server about 40 ms, so not while the view sweeps over the ground.
            // The outline goes out after two minutes.
            if (spot != null && time >= rested && (spot != asked || time - sent > 60000)) Ask("place", time);
        }

        void Ask(string action, long time)
        {
            doing = action;
            asked = spot;
            sent = time;
            request = channel.Send(capi, action, spot);
            if (request == null) Stop();
        }

        void Listen(long time)
        {
            if (request == null) return;
            if (channel.Reply is not { } reply || reply.Request != request)
            {
                // An order that was given counts, also when the server is busy for a while.
                if (time - sent < (doing == "build" ? 60000 : 10000)) return;
                put = false;
                answered = null;
                problem = null;
                request = asked = null;
                doing = "";
                Tell(Lang.Get("kinandcraft:place-show", person.GetName()), true);
                return;
            }
            request = null;
            if (reply.State == "checking")
            {
                if (answered != null || problem != null)
                {
                    problem = null;
                    Tell(Lang.Get("kinandcraft:place-show", person.GetName()), true);
                }
                answered = null;
                asked = null;
                rested = time + 100;
                return;
            }
            if (reply.State is "fits" or "hindered")
            {
                answered = reply.Ticket;
                problem = reply.State == "fits" ? null : reply.Message;
                Tell(problem ?? Lang.Get("kinandcraft:place-fits", name), problem == null);
                return;
            }
            // They begin, or this builder cannot do it any more.
            if (reply.State != "done") doing = "";
            if (reply.Message != "") capi.ShowChatMessage($"{person.GetName()}: {reply.Message}");
            Stop();
        }

        // The place that the player looks at, in the words of the server. Null in the sky.
        string Look()
        {
            var self = capi.World.Player.Entity;
            BlockSelection seen = null;
            EntitySelection nobody = null;
            capi.World.RayTraceForSelection(self.Pos.XYZ.Add(self.LocalEyePos), self.Pos.Pitch, self.Pos.Yaw, Reach, ref seen, ref nobody, null, _ => false);
            if (seen?.Position == null) return null;
            var at = Membership.DoorAt(capi.World.BlockAccessor, seen.Position);
            return $"{plan} {at.X} {at.Y} {at.Z} {Membership.Facing(self.Pos, at)}";
        }
    }
}
