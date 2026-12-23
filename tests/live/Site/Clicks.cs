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
