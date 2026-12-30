using System;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace VillageTestSite
{
    // What the mouse does in the window of a villager.
    static class Clicks
    {
        // The mouse goes down and up on the middle of the reply, so it also has to be in view.
        internal static TextCommandResult Say(ICoreClientAPI api, string words)
        {
            var window = api.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name == "VillagerWindow");
            if (window == null) return TextCommandResult.Error("The window is closed.");
            var text = window.SingleComposer.GetRichtext("text");
            if (words == "")
                return TextCommandResult.Success("Said: " + string.Concat(text.Components.OfType<RichTextComponent>().Select(c =>
                    c is LinkTextComponent ? "[" + c.DisplayText + "]" : c.DisplayText)).Replace("\n", " "));
            if (text.Components.OfType<LinkTextComponent>().FirstOrDefault(c => c.DisplayText.Contains(words)) is not { } link)
                return TextCommandResult.Error("Nobody can say that now.");
            var line = link.BoundsPerLine[0];
            int x = (int)(text.Bounds.absX + line.X + line.Width / 2), y = (int)(text.Bounds.absY + line.Y + line.Height / 2);
            window.OnMouseDown(new MouseEvent(x, y, EnumMouseButton.Left, 0));
            var up = new MouseEvent(x, y, EnumMouseButton.Left, 0);
            window.OnMouseUp(up);
            return up.Handled ? TextCommandResult.Success("Clicked.") : TextCommandResult.Error("The click went nowhere.");
        }

        // #286. The hiring board. The mouse opens a list and clicks on a row of it, or presses a button.
        internal static TextCommandResult Board(ICoreClientAPI api, string what, int row)
        {
            const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var window = api.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name == "BoardWindow");
            if (what == "open")
            {
                var self = api.World.Player;
                BlockSelection view = null;
                EntitySelection someone = null;
                api.World.RayTraceForSelection(self.Entity.Pos.XYZ.Add(self.Entity.LocalEyePos), self.Entity.Pos.Pitch, self.Entity.Pos.Yaw, self.WorldData.PickingRange, ref view, ref someone);
                if (view == null) return TextCommandResult.Error("Nothing in view.");
                var block = api.World.BlockAccessor.GetBlock(view.Position);
                block.OnBlockInteractStart(api.World, self, view);
                return TextCommandResult.Success("Opened with " + block.Code + ", " + string.Join(" ", block.GetPlacedBlockInteractionHelp(api.World, view, self).Select(h => Vintagestory.API.Config.Lang.Get(h.ActionLangCode))) + ".");
            }
            if (window == null) return TextCommandResult.Error("The board is closed.");
            var shown = window.SingleComposer;
            string Lines() => string.Join(" / ", ((System.Collections.Generic.IEnumerable<GuiElement>)((System.Collections.IDictionary)typeof(GuiComposer).GetField("staticElements", inside).GetValue(shown)).Values.Cast<GuiElement>())
                .OfType<GuiElementStaticText>().Select(t => t.Text));
            if (what == "")
                return TextCommandResult.Success("Shown: " + Lines() + " // " + shown.GetDynamicText("when")?.GetText() + " // " + string.Join(" ", new[] { "trade", "sex", "must", "never", "count" }
                    .Select(k => shown.GetElement(k) as GuiElementDropDown).Where(d => d != null).Select(d => string.Join("+", d.SelectedValues))) + " // " + (shown.GetButton("up")?.Enabled == true ? "up" : ""));
            if (what == "close") return window.TryClose() ? TextCommandResult.Success("Clicked.") : TextCommandResult.Error("It stays open.");
            if (shown.GetElement(what) is not { } element) return TextCommandResult.Error("There is no " + what + ".");
            var game = api.Input.GetType().GetField("game", inside).GetValue(api.Input);
            void Click(double x, double y)
            {
                game.GetType().GetField("MouseCurrentX").SetValue(game, (int)x);
                game.GetType().GetField("MouseCurrentY").SetValue(game, (int)y);
                window.OnMouseDown(new MouseEvent((int)x, (int)y, EnumMouseButton.Left, 0));
                window.OnMouseUp(new MouseEvent((int)x, (int)y, EnumMouseButton.Left, 0));
            }
            double middle = element.Bounds.renderX + element.Bounds.InnerWidth / 2, high = element.Bounds.renderY + element.Bounds.InnerHeight / 2;
            Click(middle, high);
            if (element is not GuiElementDropDown list || row < 0) return TextCommandResult.Success("Clicked.");
            if (!list.listMenu.IsOpened) return TextCommandResult.Error("The list stays closed.");
            // A long list scrolls. The mouse goes on a row that is in view.
            typeof(GuiElementListMenu).GetMethod("EnsureItemVisible", inside).Invoke(list.listMenu, new object[] { row });
            double line = GuiElement.scaled((double)typeof(GuiElementListMenu).GetField("unscaledLineHeight", inside).GetValue(list.listMenu));
            double up = Convert.ToDouble(typeof(GuiElementListMenu).GetField("scrollOffY", inside).GetValue(list.listMenu));
            Click(list.listMenu.Bounds.renderX + GuiElement.scaled(30), list.listMenu.Bounds.renderY + list.listMenu.Bounds.InnerHeight + (row + .5) * line - up);
            return TextCommandResult.Success("Clicked. " + string.Join("+", list.SelectedValues));
        }

        // "on home" on the map of the land is the middle of the first house that stands, and "on plot" the middle of a plot beside the border that nobody has.
        static string LandAt(GuiElement map, string kind)
        {
            const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            object Of(object from, string name) => from.GetType().GetProperty(name, inside).GetValue(from);
            var view = Of(map, "View"); double wide = (double)Of(map, "W"), high = (double)Of(map, "H"); var own = Of(view, "Estate"); (double X, double Z)? at = null;
            if (kind == "plot")
            {
                var touches = own.GetType().GetMethod("Touches", inside); var has = own.GetType().GetMethods(inside).First(m => m.Name == "Has" && m.GetParameters().Length >= 2);
                var middle = Of(view, "Middle"); int px = (int)Of(middle, "X") >> 4, pz = (int)Of(middle, "Z") >> 4;
                foreach (var (x, z) in from r in Enumerable.Range(1, 12) from i in Enumerable.Range(-r, 2 * r + 1) from c in new[] { (px + i, pz - r), (px + i, pz + r), (px - r, pz + i), (px + r, pz + i) } select c)
                {
                    var center = new object[] { x * 16 + 8, z * 16 + 8 }.Concat(has.GetParameters().Skip(2).Select(p => p.DefaultValue)).ToArray();
                    if (!(bool)has.Invoke(own, center) && (bool)touches.Invoke(own, new object[] { (x, z) })) { at = (x * 16 + 8, z * 16 + 8); break; }
                }
            }
            else foreach (var place in (Array)Of(view, "Places"))
                if ((string)Of(place, "Plan") == kind && (string)Of(place, "State") == "stands")
                {
                    var rows = (int[])Of(place, "Rows"); var cells = Enumerable.Range(0, rows.Length / 3).SelectMany(n => Enumerable.Range(0, rows[3 * n + 2]).Select(i => (X: rows[3 * n] + i, Z: rows[3 * n + 1]))).ToArray();
                    double mx = cells.Average(c => c.X), mz = cells.Average(c => c.Z); var near = cells.OrderBy(c => Math.Abs(c.X - mx) + Math.Abs(c.Z - mz)).First(); at = (near.X + .5, near.Z + .5);
                    break;
                }
            if (at is not { } there) return null;
            var spot = ((double X, double Y))view.GetType().GetMethod("Paper", inside).Invoke(view, new object[] { there.X, there.Z, wide, high });
            double all = map.Bounds.fixedHeight;
            return FormattableString.Invariant($"at {spot.X / wide:0.0000} {spot.Y / all:0.0000}");
        }

        // #467. The third page of the window of the village. "open" is its key and its tab. Another word is a button, a list or a field, and
        // the text goes into the field letter by letter, as a keyboard sends it.
        internal static TextCommandResult Page(ICoreClientAPI api, string what, string text)
        {
            const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            GuiDialog Open() => api.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name == "VillageWindow");
            if (what is "open" or "places" or "mods" or "days" or "map")
            {
                if (Open() == null) api.Input.HotKeys["village"].Handler(null);
                Open().GetType().GetMethod("Show", inside).Invoke(Open(), new object[] { what == "places" ? 3 : what == "mods" ? 4 : what == "days" ? 6 : what == "map" ? 7 : 2 });
                return TextCommandResult.Success("Opened.");
            }
            if (Open() is not { } window) return TextCommandResult.Error("The window is closed.");
            if (what == "close") return window.TryClose() ? TextCommandResult.Success("Clicked.") : TextCommandResult.Error("It stays open.");
            var shown = window.SingleComposer;
            var texts = ((System.Collections.IDictionary)typeof(GuiComposer).GetField("staticElements", inside).GetValue(shown)).Values.OfType<GuiElementStaticText>().Select(t => t.Text);
            var keys = ((System.Collections.IDictionary)typeof(GuiComposer).GetField("interactiveElements", inside).GetValue(shown)).Keys.OfType<string>().Where(k => !k.StartsWith("element-"));
            if (what == "") return TextCommandResult.Success("Shown: " + string.Join(" / ", texts) + " // " + string.Join(" ", keys) + " // " +
                string.Join(" ", new[] { "begin", "name" }.Select(k => shown.GetElement(k)).OfType<GuiElementTextInput>().Select(i => "[" + i.GetText() + "]")));
            if (shown.GetElement(what) is not { } element) return TextCommandResult.Error("There is no " + what + ".");
            var game = api.Input.GetType().GetField("game", inside).GetValue(api.Input);
            if (what == "land" && text.StartsWith("on ")) { if (LandAt(element, text[3..]) is not { } spot) return TextCommandResult.Success("There is none."); text = spot; }
            // "right 0.3 0.7" is the other button, and "wheel 3 0.3 0.7" turns the wheel there.
            var button = text.StartsWith("right ") ? EnumMouseButton.Right : EnumMouseButton.Left; int turns = text.StartsWith("wheel ") ? int.Parse(text.Split(' ')[1]) : 0;
            if (button == EnumMouseButton.Right) text = "at " + text[6..];
            if (turns != 0) text = "at " + string.Join(' ', text.Split(' ').Skip(2));
            // With "at 0.3 0.7" the mouse goes to that part of it, and with a third number it is held and drawn over to there. (#546) With four it goes to another height as well.
            var part = text.StartsWith("at ") ? text[3..].Split(' ').Select(n => double.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray() : new[] { .5, .5 };
            double x = element.Bounds.renderX + element.Bounds.InnerWidth * part[0], y = element.Bounds.renderY + element.Bounds.InnerHeight * part[1];
            if (y < 0 || y > api.Render.FrameHeight) return TextCommandResult.Error(what + " is out of view.");
            game.GetType().GetField("MouseCurrentX").SetValue(game, (int)x);
            game.GetType().GetField("MouseCurrentY").SetValue(game, (int)y);
            if (turns != 0)
            {
                for (int n = 0; n < Math.Abs(turns); n++) window.OnMouseWheel(new MouseWheelEventArgs { delta = Math.Sign(turns), deltaPrecise = Math.Sign(turns) });
                return TextCommandResult.Success("Turned.");
            }
            window.OnMouseDown(new MouseEvent((int)x, (int)y, button, 0));
            if (part.Length > 3) y = element.Bounds.renderY + element.Bounds.InnerHeight * part[3];
            if (part.Length > 2) window.OnMouseMove(new MouseEvent((int)(x = element.Bounds.renderX + element.Bounds.InnerWidth * part[2]), (int)y, button, 0));
            if (part.Length > 2)
            {
                game.GetType().GetField("MouseCurrentX").SetValue(game, (int)x);
                game.GetType().GetField("MouseCurrentY").SetValue(game, (int)y);
            }
            window.OnMouseUp(new MouseEvent((int)x, (int)y, button, 0));
            if (element is GuiElementTextInput field && text != "")
            {
                for (int n = field.GetText().Length; n > 0; n--) window.OnKeyDown(new KeyEvent { KeyCode = (int)GlKeys.BackSpace });
                foreach (char letter in text) window.OnKeyPress(new KeyEvent { KeyChar = letter });
                return TextCommandResult.Success("Typed [" + field.GetText() + "]");
            }
            return TextCommandResult.Success("Clicked.");
        }

        // The events go to everybody who listens, as if the player had pressed the button.
        internal static TextCommandResult Place(ICoreClientAPI api, string press)
        {
            void Trigger(string name, object what) => api.Event.GetType().GetMethod(name).Invoke(api.Event, new[] { what });
            if (press == "right") Trigger("TriggerMouseDown", new MouseEvent(api.Render.FrameWidth / 2, api.Render.FrameHeight / 2, EnumMouseButton.Right, 0));
            if (press == "escape") Trigger("TriggerKeyDown", new KeyEvent { KeyCode = (int)GlKeys.Escape });
            if (press != "") return TextCommandResult.Success("Pressed.");
            if (api.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name == "HousePlacer") is not { } hint) return TextCommandResult.Success("Shown: nothing.");
            return TextCommandResult.Success("Shown: " + string.Join(" | ", new[] { "good", "bad", "keys" }
                .Select(key => (key, line: hint.SingleComposer.GetHoverText(key))).Where(l => l.line.IsVisible).Select(l => l.key + " " + l.line.Text)));
        }
    }
}
