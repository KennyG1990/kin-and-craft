using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageTestSite
{
    // #216. Puts up buildings from a file that the trial wrote, around the player, at the height where they stand.
    static class Hamlet
    {
        internal static TextCommandResult Build(IWorldAccessor world, IPlayer player)
        {
            string home = Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME");
            var plan = JObject.Parse(File.ReadAllText(Path.Combine(home, "..", "hamlet.json")));
            var middle = player.Entity.Pos.AsBlockPos;
            var map = world.BlockAccessor;
            BlockPos At(JToken p) => middle.AddCopy((int)p[0], (int)p[1], (int)p[2]);
            Block Of(string code) => world.GetBlock(new AssetLocation("game", code));
            var parts = plan["buildings"].SelectMany(b => b["parts"]).Select(p => (At: At(p), Role: (string)p[3], Side: (string)p[4], Code: (string)p[5])).ToArray();
            foreach (var p in parts)
            {
                if (Of(p.Code) is not { Id: > 0 }) return TextCommandResult.Error("Unknown block " + p.Code);
                if (map.GetChunkAtBlockPos(p.At) == null) return TextCommandResult.Error("Not loaded " + p.At);
            }
            foreach (var hole in plan["buildings"].SelectMany(b => b["dug"])) map.SetBlock(0, At(hole));
            foreach (var p in parts.OrderBy(p => p.At.Y))
            {
                map.SetBlock(Of(p.Code).Id, p.At);
                if (p.Role == "bed") map.SetBlock(Of(p.Code.Replace("-head-", "-feet-")).Id, p.At.AddCopy(BlockFacing.FromCode(p.Side)));
                // As if the player stood in front of it.
                if (map.GetBlockEntity(p.At)?.GetBehavior<BEBehaviorDoor>() is { } door)
                {
                    var out_ = BlockFacing.FromCode(p.Side).Normali;
                    door.OnBlockPlaced(new ItemStack(Of(p.Code)), player, new BlockSelection { Position = p.At, HitPosition = new Vec3d(player.Entity.Pos.X - p.At.X - out_.X * 4, 0, player.Entity.Pos.Z - p.At.Z - out_.Z * 4) });
                    door.doorBh.placeMultiblockParts(world, p.At);
                    door.Blockentity.MarkDirty(true);
                }
            }
            int wrong = parts.Count(p => map.GetBlock(p.At).Code.Path != p.Code);
            return TextCommandResult.Success($"Hamlet of {parts.Length} parts, {wrong} did not stay" + string.Concat(parts.Where(p => map.GetBlock(p.At).Code.Path != p.Code).Take(5).Select(p => $"; {p.Code} is {map.GetBlock(p.At).Code.Path}")) + ".");
        }

        // One block away, or put back. The place counts from the middle of the hamlet.
        internal static TextCommandResult Change(IWorldAccessor world, string[] words)
        {
            var at = new BlockPos(int.Parse(words[0]), int.Parse(words[1]), int.Parse(words[2]), 0);
            string before = world.BlockAccessor.GetBlock(at).Code.Path;
            world.BlockAccessor.SetBlock(words[3] == "air" ? 0 : world.GetBlock(new AssetLocation("game", words[3])).Id, at);
            return TextCommandResult.Success("Was " + before);
        }

        // #265. Snow of so many layers wherever it would fall, or how much lies there when no layers are given.
        internal static TextCommandResult Snow(IWorldAccessor world, int[] n)
        {
            var map = world.BlockAccessor;
            int lies = 0;
            for (int x = n[0]; x <= n[2]; x++)
                for (int z = n[1]; z <= n[3]; z++)
                {
                    var at = new BlockPos(x, 0, z, 0);
                    at.Y = map.GetRainMapHeightAt(at);
                    if (map.GetBlock(at).SideSolid[BlockFacing.UP.Index]) at.Y++; // Else grass or snow that lies there already.
                    var here = map.GetBlock(at);
                    if (n.Length > 4 && map.GetBlock(at.DownCopy()).SideSolid[BlockFacing.UP.Index])
                    {
                        string code = here.Id == 0 ? "snowlayer-" + n[4] : here.Code.Path.StartsWith("tallgrass-") ? here.Code.Path[..(here.Code.Path.LastIndexOf('-') + 1)] + "snow" + n[4] : null;
                        if (code != null && world.GetBlock(new AssetLocation("game", code)) is { } snow) map.SetBlock(snow.Id, at);
                    }
                    if (map.GetBlock(at).Code.Path.Contains("snow")) lies++;
                }
            return TextCommandResult.Success("Snow " + lies);
        }
    }

    // What a player does with the page of buildings in the village window.
    static class Rooms
    {
        const System.Reflection.BindingFlags Inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;

        internal static TextCommandResult Run(Vintagestory.API.Client.ICoreClientAPI api, string op, string value)
        {
            Vintagestory.API.Client.GuiDialog Window() => api.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name == "VillageWindow");
            if (op == "colours") return api.Input.HotKeys["village-rooms"].Handler(null) ? TextCommandResult.Success("Turned.") : TextCommandResult.Error("Nothing happened.");
            if (op == "open")
            {
                if (Window() == null) api.Input.HotKeys["village"].Handler(null);
                if (Window() is not { } window) return TextCommandResult.Error("Nothing opened.");
                ((Vintagestory.API.Client.GuiElementHorizontalTabs)window.SingleComposer.GetElement("tabs")).SetValue(value == null ? 1 : int.Parse(value));
                return TextCommandResult.Success("Turned.");
            }
            if (op == "close") return Window()?.TryClose() == true ? TextCommandResult.Success("Turned.") : TextCommandResult.Error("It is closed.");
            if (op == "page") return Page(api, value);
            if (Window() is not { } open) return TextCommandResult.Error("It is closed.");
            var page = open.GetType().GetField("buildings", Inside).GetValue(open);
            object Field(string name) => page.GetType().GetField(name, Inside).GetValue(page);
            void Set(string name, object to) => page.GetType().GetField(name, Inside).SetValue(page, to);
            var composer = open.SingleComposer;
            void Mouse(double x, double y)
            {
                composer.OnMouseDown(new Vintagestory.API.Client.MouseEvent((int)x, (int)y, 0, 0, EnumMouseButton.Left, 0));
                composer.OnMouseUp(new Vintagestory.API.Client.MouseEvent((int)x, (int)y, 0, 0, EnumMouseButton.Left, 0));
            }
            switch (op)
            {
                case "building": page.GetType().GetMethod("Choose", Inside).Invoke(page, new object[] { int.Parse(value) }); page.GetType().GetMethod("Later", Inside).Invoke(page, null); break;
                case "room": // A real click on the drawing.
                    var drawing = composer.GetElement("plan");
                    var spot = drawing.GetType().GetMethod("Spot", Inside).Invoke(drawing, new object[] { int.Parse(value) }) as (int X, int Y)?;
                    if (spot is not { } s) return TextCommandResult.Error("That room is not on this floor.");
                    Mouse(s.X, s.Y);
                    break;
                case "floor": Set("floor", int.Parse(value)); page.GetType().GetMethod("Later", Inside).Invoke(page, null); break;
                case "name":
                    var input = (Vintagestory.API.Client.GuiElementTextInput)composer.GetElement("name");
                    input.SetValue(value.Replace('_', ' '));
                    page.GetType().GetMethod("KeepName", Inside).Invoke(page, null);
                    break;
                case "front": // One line of the list of doors. The first one leaves it to the village.
                    var doors = (Vintagestory.API.Client.GuiElementDropDown)composer.GetElement("front");
                    if (doors == null) return TextCommandResult.Error("There is only one door.");
                    doors.SetSelectedIndex(int.Parse(value));
                    ((Delegate)doors.GetType().GetField("onSelectionChanged", Inside).GetValue(doors)).DynamicInvoke(doors.SelectedValue, true);
                    break;
                case "use": page.GetType().GetMethod("Say", Inside).Invoke(page, new[] { ((dynamic)Field("room")), "use", value == "none" ? "" : value }); break;
                case "keep": var knob = composer.GetElement("keep").Bounds; Mouse(knob.absX + 5, knob.absY + 5); break;
                case "show": var button = composer.GetElement("show").Bounds; Mouse(button.absX + 5, button.absY + 5); break;
                case "guide": // The handbook would stop the game, and the trial with it.
                    api.Settings.Bool["noHandbookPause"] = true;
                    var guide = composer.GetElement("guide").Bounds;
                    Mouse(guide.absX + 5, guide.absY + 5);
                    break;
                case "tell": // All that the window knows, for the trial.
                    var channel = page.GetType().GetProperty("Reply", Inside).GetValue(page);
                    if (channel == null) return TextCommandResult.Error("Nothing came yet.");
                    File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"), "..", "seen.json"), System.Text.Json.JsonSerializer.Serialize(channel, channel.GetType()));
                    break;
                default: return TextCommandResult.Error("Use open, close, building, room, floor, name, use, keep, show, tell or colours.");
            }
            return TextCommandResult.Success("Turned.");
        }

        // The page of the handbook that is open. With a part of 100 it scrolls there, with a code it opens that page.
        static TextCommandResult Page(Vintagestory.API.Client.ICoreClientAPI api, string value)
        {
            var book = api.Gui.OpenedGuis.FirstOrDefault(g => g is Vintagestory.GameContent.GuiDialogHandbook) as Vintagestory.GameContent.GuiDialogHandbook;
            if (book == null) return TextCommandResult.Error("The handbook is closed.");
            if (value == "close") return book.TryClose() ? TextCommandResult.Success("Turned.") : TextCommandResult.Error("It stays open.");
            object Inner(string name) => typeof(Vintagestory.GameContent.GuiDialogHandbook).GetField(name, Inside).GetValue(book);
            if (value != null && !int.TryParse(value, out _) && !book.OpenDetailPageFor(value)) return TextCommandResult.Error("There is no such page.");
            var pages = (System.Collections.ICollection)Inner("browseHistory");
            if (pages.Count == 0) return TextCommandResult.Error("No page is open.");
            object top = pages.Cast<object>().First();
            var page = (Vintagestory.GameContent.GuiHandbookPage)top.GetType().GetField("Page", Inside).GetValue(top);
            var composer = (Vintagestory.API.Client.GuiComposer)Inner("detailViewGui");
            var text = composer.GetElement("richtext").Bounds;
            if (int.TryParse(value, out int part))
            {
                var bar = (Vintagestory.API.Client.GuiElementScrollbar)composer.GetElement("scrollbar");
                bar.CurrentYPosition = (float)(System.Math.Max(0, text.fixedHeight - 500) * part / 100);
                bar.TriggerChanged();
            }
            return TextCommandResult.Success($"Page {page.PageCode} of {page.CategoryCode}, {text.fixedHeight:0} high.");
        }
    }
}
