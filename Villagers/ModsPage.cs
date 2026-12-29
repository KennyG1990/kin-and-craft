using System;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace VillageSample
{
    // Renders the K-menu Mods tab with mouse-over interaction tooltips and expandable drop-down details.
    internal sealed class ModsPage
    {
        const int RowButton = 98, SwitchButton = 150, Gap = 6, TextColWide = 398, HoverMaxWidth = 430;
        readonly ICoreClientAPI api;
        string expandedId;
        bool snapToExpanded;

        internal ModsPage(ICoreClientAPI api) { this.api = api; }

        internal string StateKey => expandedId ?? "";

        internal void Open() { expandedId = null; snapToExpanded = false; }

        internal void Toggle(string modId)
        {
            expandedId = string.Equals(expandedId, modId, StringComparison.OrdinalIgnoreCase) ? null : modId;
            snapToExpanded = expandedId != null;
        }

        static string Say(string key, params object[] with) => Lang.Get("kinandcraft:affairs-" + key, with);

        internal double Compose(
            GuiComposer to,
            ElementBounds under,
            AffairsReply reply,
            int wide,
            double startY,
            int first,
            Action<int> setFirst,
            Action again,
            Func<string, string, int, bool> act,
            Func<string, string> called)
        {
            double screenH = api.Render.FrameHeight / RuntimeEnv.GUIScale;
            bool compact = expandedId != null && screenH < 620;
            var small = ChronicleBook.Letter(true);
            var bodySmall = compact ? small.Clone().WithFontSize(13) : small;
            var normal = ChronicleBook.Letter();
            var hoverFont = CairoFont.WhiteDetailText();
            double y = startY;
            double textPad = compact ? 1 : 3;

            ElementBounds At(double x, double w, double h, double down = 0) =>
                ElementBounds.Fixed(x, y + down, w, h).FixedUnder(under);

            double Text(string text, CairoFont font, double x = 0, double width = -1)
            {
                double w = width > 0 ? width : wide - x;
                double high = api.Gui.Text.GetMultilineTextHeight(font, text, GuiElement.scaled(w)) / RuntimeEnv.GUIScale + textPad;
                to.AddStaticText(text, font, At(x, w, high));
                y += high;
                return high;
            }

            if (!compact)
            {
                Text(Say(reply.Admin ? "mods-about" : "mods-look"), small);
                Text(Say("mod-hover-hint"), small.Clone().WithColor(ChronicleBook.Pigment(0x785a49)));
                y += 6;
            }

            var all = reply.Mods ?? Array.Empty<LinkedMod>();
            if (all.Length == 0)
            {
                Text(Say("mods-none"), small);
                return y;
            }

            int maxCollapsed = screenH >= 900 ? 5 : screenH >= 740 ? 4 : 3;
            int maxExpanded = screenH >= 900 ? 3 : screenH >= 740 ? 2 : 1;
            int each = expandedId == null ? maxCollapsed : maxExpanded;
            if (snapToExpanded && expandedId != null)
            {
                int expIdx = Array.FindIndex(all, m => string.Equals(m.Id, expandedId, StringComparison.OrdinalIgnoreCase));
                if (expIdx >= 0) first = (expIdx / each) * each;
                snapToExpanded = false;
            }
            first = Math.Clamp(first, 0, Math.Max(0, all.Length - 1) / each * each);
            setFirst(first);

            foreach (var m in all.Skip(first).Take(each))
            {
                ChronicleBook.Rule(to, At(0, wide, 1, -3));
                double top = y;
                string state = Switches.State(m);
                string stateLabel = Say("mod-" + state, m.Needs ?? "");
                double[] colour = state switch
                {
                    "on" or "always" => ChronicleBook.Pigment(0x354e26),
                    "gone" => ChronicleBook.Pigment(0x785a49),
                    "goes" or "comes" => ChronicleBook.Pigment(0x894717),
                    _ => ChronicleBook.Pigment(0x423120)
                };
                bool expanded = string.Equals(expandedId, m.Id, StringComparison.OrdinalIgnoreCase);

                string heading = m.Version == null ? m.Name : m.Name + " " + m.Version;
                double headingHeight = Math.Max(24, api.Gui.Text.GetMultilineTextHeight(normal, heading, GuiElement.scaled(TextColWide)) / RuntimeEnv.GUIScale + 2);
                to.AddStaticText(heading, state == "gone" ? normal.Clone().WithColor(ChronicleBook.Pigment(0x785a49)) : normal, At(0, TextColWide, headingHeight));

                string toggleId = m.Id;
                double detailsX = wide - SwitchButton - Gap - RowButton;
                to.AddSmallButton(
                    Say(expanded ? "mod-hide" : "mod-details"),
                    () => { Toggle(toggleId); again(); return true; },
                    At(detailsX, RowButton, 24),
                    EnumButtonStyle.Small,
                    "details-" + m.Id);

                if (reply.Admin && m.Here && (m.Follows || !m.Wanted))
                {
                    to.AddSmallButton(
                        Say(m.Wanted ? "mod-switch-off" : "mod-switch-on"),
                        () => act("switch", toggleId, m.Wanted ? 0 : 1),
                        At(wide - SwitchButton, SwitchButton, 24),
                        EnumButtonStyle.Small,
                        "switch-" + m.Id);
                }

                y = top + Math.Max(compact ? 24 : 26, headingHeight);
                string[] tradeNames = m.Trades.Select(t => Duties.Role(t) ?? t).Distinct().ToArray();
                string[] goodNames = m.Goods.Select(called).ToArray();
                if (compact && tradeNames.Length > 0)
                    Text(stateLabel + " · " + Say("mod-trades", string.Join(", ", tradeNames)), bodySmall.Clone().WithColor(colour));
                else
                    Text(stateLabel, bodySmall.Clone().WithColor(colour));
                if (!string.IsNullOrEmpty(m.About)) Text(m.About, bodySmall);

                if (!compact && tradeNames.Length > 0) Text(Say("mod-trades", string.Join(", ", tradeNames)), bodySmall);
                if (!expanded && !string.IsNullOrEmpty(m.LiveStatus))
                    Text(Say("mod-live", m.LiveStatus), bodySmall.Clone().WithColor(ChronicleBook.Pigment(0x354e26)));
                if (m.Fault != null) Text(Say("mod-fault", m.Fault), bodySmall.Clone().WithColor(ChronicleBook.Pigment(0x922f25)));

                double hoverHeight = Math.Max(46, y - top);
                string hoverText = ModInteractions.EscapeVtml(ModInteractions.HoverText(m, stateLabel, tradeNames, goodNames));
                to.AddAutoSizeHoverText(
                    hoverText,
                    hoverFont,
                    HoverMaxWidth,
                    ElementBounds.Fixed(0, top, TextColWide, hoverHeight).FixedUnder(under),
                    "mod-hover-" + m.Id);

                if (expanded)
                {
                    y += compact ? 1 : 4;
                    double indent = compact ? 8 : 12;
                    Text(Say("mod-gains"), bodySmall.Clone().WithColor(ChronicleBook.Pigment(0x8e3f2a)).WithWeight(Cairo.FontWeight.Bold), indent);
                    var interactions = m.Interactions is { Length: > 0 }
                        ? m.Interactions
                        : ModInteractions.BuildInteractions(m.Id, null, tradeNames, m.Goods, m.Follows, m.Needs);
                    foreach (string bullet in interactions)
                        Text("• " + bullet, bodySmall, indent + 4);
                    if (goodNames.Length > 0)
                        Text(Say("mod-goods", string.Join(", ", goodNames)), bodySmall, indent);
                    if (!string.IsNullOrEmpty(m.LiveStatus))
                        Text(Say("mod-live", m.LiveStatus), bodySmall.Clone().WithColor(ChronicleBook.Pigment(0x354e26)), indent);
                    if (m.Here && !m.Works)
                        Text(Say("mod-resting-note"), bodySmall.Clone().WithColor(ChronicleBook.Pigment(0x894717)), indent);
                    if (!compact) y += 2;
                }

                y += compact ? 4 : 10;
            }

            if (all.Length > each)
            {
                int pageEach = each;
                int curFirst = first;
                to.AddSmallButton("<", () => { if (curFirst <= 0) return true; expandedId = null; snapToExpanded = false; setFirst(Math.Max(0, curFirst - pageEach)); again(); return true; }, At(0, 40, 24), EnumButtonStyle.Small, "before");
                to.AddSmallButton(">", () => { if (curFirst + pageEach >= all.Length) return true; expandedId = null; snapToExpanded = false; setFirst(curFirst + pageEach); again(); return true; }, At(50, 40, 24), EnumButtonStyle.Small, "after");
                y += 28;
            }

            return y;
        }
    }
}
