using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VillageSample
{
    // Only this world and this listener own these transcripts. Never replay text as a command.
    internal sealed class VillageChat : IDisposable
    {
        const string Key = "villagersample-talk";
        readonly ICoreClientAPI api;
        readonly Conversation talk;
        readonly Dictionary<string, Thread> threads = new();
        Panel panel;
        bool disposed;
        int revision;

        internal VillageChat(ICoreClientAPI api, Conversation talk)
        {
            this.api = api;
            this.talk = talk;
            api.Event.OnSendChatMessage += Address;
            if (api.Input.GetHotKeyByCode(Key) == null)
            {
                bool taken = api.Input.HotKeys.Values.Any(k => k.CurrentMapping is { } m &&
                    m.KeyCode == (int)GlKeys.V && !m.Ctrl && !m.Alt && !m.Shift);
                api.Input.RegisterHotKey(Key, "Talk to villager", taken ? GlKeys.Unknown : GlKeys.V);
            }
            api.Input.SetHotKeyHandler(Key, Hotkey);
        }

        bool Playing => !disposed && api.World.Player?.Entity?.Alive == true;
        Resident[] Nearby() => api.World.LoadedEntities.Values.OfType<Resident>().Where(Valid).ToArray();
        bool Valid(Resident r) => Playing && r != null && talk.Nearby(r) && r.Read("identity") != "" &&
            ReferenceEquals(api.World.GetEntityById(r.EntityId), r);
        string Id(Resident r) => api.World.SavegameIdentifier + "/" + api.World.Player.PlayerUID + "/" + r.Read("identity");

        bool Hotkey(KeyCombination key)
        {
            if (!Playing || api.IsGamePaused || panel != null || api.Gui.OpenedGuis.Any(g => g.Focused)) return false;
            var r = talk.LookingAt();
            if (!Valid(r)) return false;
            talk.Open(r);
            return true;
        }

        // From the window of a villager. The answers can then come from a language model.
        internal void OwnWords(Resident r)
        {
            if (Valid(r) && panel == null) Queue(new[] { r }, "", false);
        }

        void Address(int group, ref string message, ref EnumHandling handling)
        {
            if (handling != EnumHandling.PassThrough || group != GlobalConstants.GeneralChatGroup ||
                !Playing || !talk.Enabled || panel != null) return;
            var people = Nearby();
            if (!LocalAddress.Match(message, people.Select(r => r.GetName()), out var name, out var question)) return;
            var targets = people.Where(r => LocalAddress.Same(name, r.GetName())).ToArray();
            if (targets.Length == 0) return;
            handling = EnumHandling.PreventSubsequent;
            Queue(targets, question, true);
        }

        void Queue(Resident[] people, string draft, bool addressed)
        {
            int ticket = ++revision;
            var keys = people.Select(Id).ToArray();
            // Chat unfocuses after the outgoing event. Bind original entities before yielding.
            api.Event.EnqueueMainThreadTask(() =>
            {
                if (ticket != revision || !Playing || panel != null || (addressed && !talk.Enabled)) return;
                for (int i = 0; i < people.Length; i++)
                    if (!Valid(people[i]) || Id(people[i]) != keys[i]) return;
                if (draft.Length > 240)
                {
                    api.ShowChatMessage("That question exceeds 240 characters. Nothing sent.");
                    return;
                }
                if (people.Length == 1 && talk.Enabled) Open(people[0], draft, addressed);
                else ShowOptions(people, draft);
            }, "villager-chat-open");
        }

        void Close()
        {
            revision++;
            panel?.TryClose();
        }

        void Disable()
        {
            talk.Enable(false);
            threads.Clear();
        }

        void ShowOptions(Resident[] people, string draft, int first = 0)
        {
            var view = new Panel(api, this, people.Length == 1 ? people[0] : null, null);
            panel = view;
            if (!talk.Enabled || people.Length == 0)
            {
                view.Options(talk.Enabled, () =>
                {
                    Close();
                    if (talk.Enabled) Disable();
                    else if (talk.Alone)
                    {
                        talk.Enable(true);
                        if (people.Length > 0) Queue(people, draft, false);
                    }
                });
            }
            else
            {
                view.Choose(people, first, r =>
                {
                    Close();
                    if (Valid(r)) Queue(new[] { r }, draft, false);
                }, next => { Close(); QueueChoice(people, draft, next); });
            }
        }

        void QueueChoice(Resident[] people, string draft, int next)
        {
            int ticket = ++revision;
            api.Event.EnqueueMainThreadTask(() =>
            {
                if (ticket == revision && Playing && talk.Enabled && people.All(Valid)) ShowOptions(people, draft, next);
            }, "villager-choose");
        }

        sealed class Thread
        {
            internal readonly List<string> Lines = new();
            internal string Draft = "", Sent = "", Note = "";
            internal bool Waiting;
            internal void Add(string text)
            {
                Lines.Add(text);
                if (Lines.Count > 60) Lines.RemoveAt(0);
            }
        }

        Thread Get(Resident r)
        {
            var id = Id(r);
            if (!threads.TryGetValue(id, out var t)) threads.Add(id, t = new Thread());
            return t;
        }

        void Open(Resident r, string draft, bool addressed)
        {
            var t = Get(r);
            if (draft != "") t.Draft = draft;
            if (addressed && draft == "") t.Note = r.GetName() + " heard you.";
            panel = new Panel(api, this, r, t);
            panel.Compose();
            if (addressed && draft != "") panel.Submit();
        }

        internal void Begin(Resident target, string question)
        {
            var t = Get(target);
            t.Sent = question;
            t.Waiting = true;
            t.Note = "";
            t.Add("You   " + question);
            panel?.Refresh();
        }

        internal void End(Resident target, string line, bool ok)
        {
            if (!threads.TryGetValue(Id(target), out var t)) return;
            t.Waiting = false;
            if (ok) t.Add(line);
            else
            {
                t.Note = line;
                if (t.Draft == "") t.Draft = t.Sent;
            }
            panel?.Refresh();
        }

        internal void Tick()
        {
            if (panel != null && (!Playing || !panel.ValidNow() || !panel.Focused)) Close();
        }

        public void Dispose()
        {
            disposed = true;
            Close();
            api.Event.OnSendChatMessage -= Address;
            var hotkey = api.Input.GetHotKeyByCode(Key);
            if (hotkey != null && hotkey.Handler == Hotkey) hotkey.Handler = null;
            threads.Clear();
        }

        sealed class Panel : GuiDialog
        {
            readonly VillageChat owner;
            readonly Resident person;
            readonly string identity;
            readonly Thread thread;
            readonly int width, height;
            int offset;
            int itemCount;
            internal Panel(ICoreClientAPI api, VillageChat owner, Resident person, Thread thread) : base(api)
            {
                this.owner = owner;
                this.person = person;
                this.thread = thread;
                identity = person == null ? null : owner.Id(person);
                width = Math.Clamp((int)(api.Render.FrameWidth / RuntimeEnv.GUIScale) - 30, 370, 740);
                height = Math.Clamp((int)(api.Render.FrameHeight / RuntimeEnv.GUIScale) - 30, 310, 440);
            }

            public override bool UnregisterOnClose => true;
            public override bool DisableMouseGrab => true;
            public override string ToggleKeyCombinationCode => null;
            internal bool ValidNow() => person == null || (owner.Valid(person) && owner.Id(person) == identity);

            static ElementBounds At(int x, int y, int w, int h) => ElementBounds.Fixed(x, y, w, h);
            GuiComposer Frame(string title, int h) => capi.Gui.CreateCompo("villager-talk",
                ElementBounds.FixedSize(EnumDialogArea.CenterMiddle, width, h))
                .AddShadedDialogBG(ElementBounds.Fill)
                .AddDialogTitleBar(title, () => TryClose());

            internal void Options(bool enabled, Action toggle)
            {
                string info = "Player2 may send questions and character details to a cloud model. " +
                    "Names typed in general chat can stay in local history.";
                var c = Frame(person == null ? "Village conversations" : "Talk with "+person.GetName(), 254)
                    .AddDynamicText(info, CairoFont.WhiteSmallText().WithFontSize(17), At(20, 52, width - 40, 145), "info")
                    .AddButton(enabled ? "Turn off Player2" : "Enable Player2 for session", () => { toggle(); return true; }, At(20, 202, width-40, 34));
                SingleComposer = c.Compose();
                TryOpen();
            }

            string Position(Resident r)
            {
                var p = capi.World.Player.Entity.Pos;
                double x = r.Pos.X - p.X, z = r.Pos.Z - p.Z;
                string dir = Math.Abs(x) > Math.Abs(z) ? (x < 0 ? "west" : "east") : (z < 0 ? "north" : "south");
                return $"{Math.Sqrt(r.Pos.SquareDistanceTo(p)):0.0} blocks {dir}";
            }

            internal void Choose(Resident[] people, int first, Action<Resident> choose, Action<int> page)
            {
                var c = Frame("Who are you calling?", 286);
                int y = 50;
                foreach (var r in people.Skip(first).Take(3))
                {
                    string label = r.GetName() + "   " + Position(r) + "   " + r.Capture()?.Looks?.Outfit;
                    c.AddButton(label, () => { choose(r); return true; }, At(18, y, width - 36, 38));
                    y += 50;
                }
                if (first > 0) c.AddButton("Back", () => { page(first - 3); return true; }, At(18, 220, 105, 34));
                if (first + 3 < people.Length) c.AddButton("Next", () => { page(first + 3); return true; }, At(width - 124, 220, 105, 34));
                SingleComposer = c.Compose();
                TryOpen();
            }

            bool Draft(string text)
            {
                Input.SetValue(text);
                SingleComposer.FocusElement(Input.TabIndex);
                return true;
            }
            GuiElementTextInput Input => SingleComposer.GetTextInput("draft");
            internal void Compose()
            {
                int w = width - 40, y = height - 138;
                var font = CairoFont.WhiteSmallText().WithFontSize(16);
                var c = Frame(person.GetName() + "   ·   Private conversation", height)
                    .AddDynamicText($"{person.Read("trade")}   ·   {Position(person)}", font, At(20, 48, w-120, 25), "person")
                    .AddDynamicText("", font, At(20, 84, w, y - 88), "lines")
                    .AddButton("Appearance", () => Draft("What do you look like?"), At(20, y, 136, 30))
                    .AddButton("Work", () => Draft("What work do you enjoy?"), At(166, y, 92, 30))
                    .AddButton("Life", () => Draft("Tell me about yourself."), At(268, y, 78, 30))
                    .AddDynamicText("", CairoFont.WhiteDetailText(), At(20, y + 38, w - 76, 38), "state")
                    .AddDynamicText("", CairoFont.WhiteDetailText(), At(width - 90, y + 38, 75, 27), "count")
                    .AddTextInput(At(20, height - 58, w - 100, 36), s =>
                    {
                        thread.Draft = s;
                        SingleComposer?.GetDynamicText("count")?.SetNewText($"{s.Length}/240");
                    }, key: "draft")
                    .AddButton("Send", Submit, At(width - 110, height - 58, 90, 36));
                c.AddSmallButton("Turn off", () => { owner.Close(); owner.Disable(); return true; }, At(width - 120, 41, 100, 32), EnumButtonStyle.Small, "off");
                SingleComposer = c.Compose();
                Input.SetMaxLength(240);
                TryOpen();
                Refresh();
                SingleComposer.FocusElement(Input.TabIndex);
            }

            internal bool Submit()
            {
                if (thread == null || thread.Waiting || !ValidNow() || !owner.talk.Enabled) return true;
                var text = Input.GetText().Trim();
                if (text.Length == 0) return true;
                var result = owner.talk.Send(person, text, true, false);
                if (result.Status == EnumCommandStatus.Success) Draft("");
                else thread.Note = result.StatusMessage;
                Refresh();
                return true;
            }

            internal void Refresh()
            {
                if (thread == null || SingleComposer == null) return;
                if (Input.GetText() != thread.Draft) Input.SetValue(thread.Draft);
                SingleComposer.GetDynamicText("count").SetNewText($"{thread.Draft.Length}/240");
                SingleComposer.GetDynamicText("state").SetNewText(thread.Waiting ? "Waiting for a reply…" :
                    thread.Note != "" ? thread.Note : "Session only    ·    Scroll for earlier messages");
                var rows = new List<string>();
                int wrap = (width - 46) / 10;
                foreach (var entry in thread.Lines)
                {
                    string line = entry;
                    while (line.Length > wrap)
                    {
                        int cut = line.LastIndexOf(' ', wrap);
                        if (cut <= 0) cut = char.IsHighSurrogate(line[wrap - 1]) ? wrap - 1 : wrap;
                        rows.Add(line[..cut]);
                        line = line[cut..].TrimStart();
                    }
                    rows.Add(line);
                    rows.Add("");
                }
                if (offset > 0) offset += rows.Count - itemCount;
                itemCount = rows.Count;
                int visible = Math.Max(1, (height - 226) / 23);
                offset = Math.Clamp(offset, 0, Math.Max(0, itemCount - visible));
                SingleComposer.GetDynamicText("lines").SetNewText(string.Join("\n", rows.Take(itemCount - offset).TakeLast(visible)));
            }

            public override void OnMouseWheel(MouseWheelEventArgs args)
            {
                if (thread == null) return;
                offset += Math.Sign(args.delta);
                Refresh();
                args.SetHandled();
            }

            public override void OnKeyDown(KeyEvent args)
            {
                if (Focused && args.KeyCode == (int)GlKeys.Escape) { args.Handled = true; TryClose(); return; }
                if (Focused && thread != null && (args.KeyCode == (int)GlKeys.Enter || args.KeyCode == (int)GlKeys.KeypadEnter))
                {
                    args.Handled = true;
                    Submit();
                    return;
                }
                base.OnKeyDown(args);
            }

            public override void OnGuiClosed()
            {
                if (owner.panel == this) owner.panel = null;
                base.OnGuiClosed();
            }
        }
    }
}
