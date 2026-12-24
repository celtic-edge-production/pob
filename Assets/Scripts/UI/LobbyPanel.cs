using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The lobby's interface over the arena, hung from the top of the screen: the room code on the left; on the right what the host chose, for the
    /// others, and for him the button to start and a board of settings (map, mode, bots) that falls when he asks for it and goes back up.
    /// It is up by default, to leave the arena to the players. With a gamepad, the pirate stops moving while the board is down.
    /// </summary>
    public class LobbyPanel : MonoBehaviour
    {
        // pictures of Resources/Menu/Salon: one pixel is this many units
        const float Px = 4f;
        // the board, in pixels: when it is up, nothing of it (nor of its shadow) is left on screen
        const float BoardWidth = 168f, Up = -142f, Down = 8f, Fall = 0.5f, Rise = 0.35f;

        // kept from one map to the next: the host who changes the map finds his settings as he left them
        static bool _open;
        static InputDevice _owner; // local game: who opened it

        static GameManager Gm => GameManager.Instance;
        static NetBootstrap Net => NetBootstrap.I;

        /// <summary>One of the four seats of a local game.</summary>
        class SeatRow
        {
            public Image stripe, portrait, icon;
            public Text name, detail;
        }

        /// <summary>A plank or a map: orange when it is the current choice.</summary>
        class Choice
        {
            public Button button;
            public Image fill;
            public Sprite off, on;
            public Text label;
            public InkOutline outline;

            public void SetOn(bool chosen)
            {
                if (on != null) fill.sprite = chosen ? on : off;
                else fill.color = chosen ? MenuKit.Orange : MapWood;
                label.color = chosen ? MenuKit.Ink : MenuKit.Cream;
                outline.enabled = !chosen;
            }
        }

        static readonly Color MapWood = new Color(150f / 255f, 108f / 255f, 86f / 255f);

        readonly List<SeatRow> _seats = new List<SeatRow>();
        RectTransform _root, _code, _host, _board, _guest;
        Text _codeText, _codeLabel, _who, _desc, _bots, _level, _handleText, _guestSummary;
        Image _guestPicture;
        Button _start, _handle, _less, _more;
        readonly List<Choice> _maps = new List<Choice>(), _modes = new List<Choice>();
        int _shownMap = -1;
        float _moved = 99f; // seconds since the board began to fall or to rise

        /// <summary>Width taken on the right of the screen (0: nothing), for what the HUD shows there.</summary>
        public float RightWidth => !gameObject.activeSelf ? 0f : _guest.gameObject.activeSelf || _open ? BoardWidth * Px + 48f : 0f;

        /// <summary>How far from the top a line as wide as what is left can be written without passing over the panels.</summary>
        public float MessagesTop => !_open ? 264f : _seats.Count > 0 ? 700f : 310f;

        /// <summary>The settings are down.</summary>
        public bool Open => _open && gameObject.activeSelf;

        /// <summary>Settings chosen with a gamepad: its stick must not move the pirate at the same time.</summary>
        public bool TakesInput => Open && MenuFocus.UsingGamepad;

        /// <summary>Local game: is the open board his?</summary>
        public bool IsOwner(InputDevice device) => _owner == null || _owner == device;

        public static LobbyPanel Create(RectTransform hud, Action copy)
        {
            var root = UI.Stretch(hud, "lobby");
            var p = root.gameObject.AddComponent<LobbyPanel>();
            p._root = root;
            p.BuildCode(copy);
            if (Couch.Active) p.BuildSeats();
            p.BuildHost();
            p.BuildGuest();
            root.gameObject.SetActive(false);
            return p;
        }

        void OnDestroy()
        {
            if (!_open) return;
            if (Couch.Active) MenuFocus.OnlyFor(null);
            if (Net == null || !Net.ChangingMap) Forget();
        }

        static void Forget()
        {
            _open = false;
            _owner = null;
        }

        /// <summary>A click must not leave the button selected: Enter, which starts the game, would press it again.</summary>
        static Action Once(Action action) => () =>
        {
            action();
            if (!MenuFocus.UsingGamepad && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        };

        // ---------------------------------------------------------------- Pieces

        public static Image Piece(Transform parent, string art, float x, float y)
        {
            var sprite = MenuKit.Art("Salon/" + art);
            var size = sprite != null ? sprite.rect.size * Px : Vector2.zero;
            return MenuKit.Picture(parent, art, sprite, x * Px, y * Px, size.x, size.y);
        }

        /// <summary>A rope from <paramref name="top"/> to <paramref name="bottom"/>, longer than any screen when it comes from above.</summary>
        public static void Rope(Transform parent, float x, float bottom, float length = 200f)
        {
            var sprite = MenuKit.Art("Salon/corde");
            if (sprite == null) return;
            var box = MenuKit.Group(parent, "rope", (x - 1f) * Px, (bottom - length) * Px, sprite.rect.width * Px, length * Px);
            // cut rather than squeezed
            if (length < sprite.rect.height) box.gameObject.AddComponent<RectMask2D>();
            MenuKit.Picture(box, "strands", sprite, 0, 0, sprite.rect.width * Px, sprite.rect.height * Px);
        }

        /// <summary>A wooden plank with its text. The picture holds a shadow of 3 pixels on the right and at the bottom.</summary>
        public static Button Plank(Transform parent, string art, string label, Action onClick, float x, float y, int fontSize, bool orange = false)
        {
            const float shadow = 3f * Px;
            var sprite = MenuKit.Art("Salon/" + art);
            var size = sprite != null ? sprite.rect.size * Px : new Vector2(200, 80);
            var b = MenuKit.PictureButton(parent, "plank-" + label, sprite, onClick, x * Px, y * Px, size.x, size.y);
            b.GetComponent<MenuHover>().shadow = shadow;
            // greyed, but not transparent: the ropes behind must not show
            var colors = b.colors;
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 1f);
            b.colors = colors;
            // one line: a long text is written smaller, not on two lines
            float face = size.y - shadow - 4f, line = Mathf.Min(face, fontSize * 1.3f);
            var text = Fit(MenuKit.Label(b.transform, label, fontSize, orange ? MenuKit.Ink : MenuKit.Cream, TextAnchor.MiddleCenter, 12, (face - line) * 0.5f, size.x - shadow - 24, line), 16);
            var outline = MenuKit.Inked(text).GetComponent<InkOutline>();
            outline.enabled = !orange;
            return b;
        }

        Choice PlankChoice(Transform parent, string art, string label, Action onClick, float x, float y, int fontSize)
        {
            var b = Plank(parent, art, label, onClick, x, y, fontSize);
            var text = b.GetComponentInChildren<Text>();
            return new Choice { button = b, fill = (Image)b.targetGraphic, off = MenuKit.Art("Salon/" + art), on = MenuKit.Art("Salon/" + art + "_on"), label = text, outline = text.GetComponent<InkOutline>() };
        }

        static Text Fit(Text t, int min)
        {
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.resizeTextForBestFit = true;
            t.resizeTextMaxSize = t.fontSize;
            t.resizeTextMinSize = min;
            return t;
        }

        /// <summary>Text on a board, its middle given in pixels like the rest.</summary>
        static Text Write(Transform parent, string text, int size, Color color, float x, float middle, float w, float h, bool bold = true, TextAnchor align = TextAnchor.MiddleLeft)
            => MenuKit.Label(parent, text, size, color, align, x * Px, (middle - h * 0.5f) * Px, w * Px, h * Px, bold);

        // ---------------------------------------------------------------- Room code

        void BuildCode(Action copy)
        {
            _code = UI.Rect(_root, "code", new Vector2(0, 1), new Vector2(0, 1), new Vector2(40, -32), new Vector2(172 * Px, 50 * Px));
            Rope(_code, 14, 4);
            Rope(_code, 140, 4);
            Piece(_code, "code", 0, 0);
            _codeLabel = Fit(Write(_code, "", 26, MenuKit.Brown, 15, 15, 82, 9, false), 16);
            // an IP address is longer than a room code
            _codeText = Fit(Write(_code, "", 58, MenuKit.Ink, 15, 31, 82, 18), 22);
            Plank(_code, "copier", Loc.T("lobby.copy"), Once(copy), 100, 16, 34);
            var who = UI.Rect(_root, "who", new Vector2(0, 1), new Vector2(0, 1), new Vector2(56, -258), new Vector2(660, 44));
            _who = MenuKit.Inked(MenuKit.Label(who, "", 32, MenuKit.Cream, TextAnchor.MiddleLeft, 0, 0, 660, 44));
        }

        // ---------------------------------------------------------------- Seats (local game)

        const float SeatStep = 25f;

        void BuildSeats()
        {
            const float width = 148f, height = 136f, left = 12f;
            var box = UI.Rect(_root, "seats", new Vector2(0, 1), new Vector2(0, 1), new Vector2(40, -32), new Vector2(width * Px, height * Px));
            Rope(box, 14, 4);
            Rope(box, 133, 4);
            Piece(box, "places", 0, 0);
            Write(box, Loc.T("couch.aboard"), 40, MenuKit.Ink, left, 18, 120, 12);
            for (int i = 0; i < Couch.MaxSeats; i++)
            {
                float y = (27f + i * SeatStep) * Px;
                const float x = left * Px;
                _seats.Add(new SeatRow
                {
                    stripe = MenuKit.Block(box, "stripe", MenuKit.Edge, x, y, 8, (SeatStep - 4) * Px),
                    portrait = MenuKit.Picture(box, "portrait", null, x + 16, y + 6, 72, 72),
                    name = Fit(MenuKit.Label(box, "", 32, MenuKit.Ink, TextAnchor.MiddleLeft, x + 100, y + 2, 326, 40), 20),
                    detail = Fit(MenuKit.Label(box, "", 24, MenuKit.Brown, TextAnchor.MiddleLeft, x + 100, y + 42, 326, 34, false), 16),
                    icon = MenuKit.Picture(box, "icon", null, (width - left) * Px - 60, y + 14, 56, 56),
                });
                _seats[i].icon.preserveAspect = _seats[i].portrait.preserveAspect = true;
            }
            ((RectTransform)_who.transform.parent).anchoredPosition = new Vector2(56, -(32 + height * Px + 26));
        }

        void RefreshSeats()
        {
            var db = GameDatabase.I;
            bool press = Mathf.Repeat(Time.unscaledTime, 1.1f) < 0.75f;
            // what a free device has to press: the key while the keyboard is free, else the button
            string key = !Couch.KeyboardTaken && Mathf.Repeat(Time.unscaledTime, 4.4f) < 2.2f ? "key_space" : "pad_ok";
            bool nextFree = true; // only the next free seat asks for a player
            for (int i = 0; i < _seats.Count; i++)
            {
                var row = _seats[i];
                var seat = Couch.At(i);
                var p = seat?.Player;
                bool ready = seat != null && seat.Ready;
                row.portrait.enabled = p != null;
                if (p != null)
                {
                    row.portrait.sprite = SkinPalette.Portrait(p.Skin.Value, p.Variant.Value);
                    row.portrait.color = db.Variant(p.Variant.Value).tint;
                }
                row.stripe.color = p != null ? p.Color : MenuKit.Edge;
                Set(row.name, p != null ? p.Name : i == 0 ? Loc.T("couch.player", 1) : Loc.T("couch.free"));
                bool asks = !ready && (seat != null || (nextFree && Couch.Missing == null));
                if (seat == null) nextFree = false;
                Set(row.detail, ready ? Couch.DeviceName(seat) : asks ? Couch.KeyboardTaken ? Loc.T("couch.pressPad", PadStyle.ConfirmName) : Loc.T("couch.pressAny", PadStyle.ConfirmName) : "");
                row.icon.sprite = ready ? db.Prompt(seat.OnGamepad ? "pad_dpad" : "mouse_left") : asks ? db.Prompt(key) : null;
                row.icon.enabled = row.icon.sprite != null && (ready || press);
            }
        }

        // ---------------------------------------------------------------- Host

        void BuildHost()
        {
            _host = UI.Rect(_root, "host", new Vector2(1, 1), new Vector2(1, 1), Vector2.zero, new Vector2(BoardWidth * Px, 200 * Px));
            Rope(_host, 14, 4);
            Rope(_host, BoardWidth - 15, 4);
            // under the board: always on screen
            Rope(_host, 30, 150, 16);
            Rope(_host, BoardWidth - 31, 150, 16);
            Rope(_host, 38, 184, 14);
            Rope(_host, BoardWidth - 39, 184, 14);

            _board = MenuKit.Group(_host, "board", 0, 0, BoardWidth * Px, 138 * Px);
            Piece(_board, "reglages", 0, 0).raycastTarget = true;
            Fit(Write(_board, Loc.T("lobby.settings"), 42, MenuKit.Ink, 18, 19, 132, 13), 24);
            for (int i = 0; i < NetBootstrap.Maps.Length; i++) _maps.Add(Map(i, NetBootstrap.Maps.Length));
            _desc = Fit(Write(_board, "", 22, MenuKit.Brown, 18, 75, 132, 15, false), 14);

            Write(_board, Loc.T("lobby.mode"), 30, MenuKit.Ink, 18, 91.6f, 31, 18);
            var modes = new[] { GameMode.Classic, GameMode.Infection };
            for (int i = 0; i < modes.Length; i++)
            {
                var mode = modes[i];
                _modes.Add(PlankChoice(_board, "mode", GameManager.ModeName(mode), Once(() => { if (Gm != null && Gm.Mode.Value != mode) Gm.ServerCycleMode(); }), 50 + i * 52, 83, 28));
            }

            Write(_board, Loc.T("lobby.bots"), 30, MenuKit.Ink, 18, 115.6f, 31, 18);
            _less = Plank(_board, "carre", "-", Once(() => Gm?.ServerRemoveBot()), 50, 107, 40);
            _bots = Write(_board, "", 40, MenuKit.Ink, 68, 115.6f, 16, 18, true, TextAnchor.MiddleCenter);
            _more = Plank(_board, "carre", "+", Once(() => Gm?.ServerAddBot()), 84, 107, 40);
            _level = Plank(_board, "niveau", " ", Once(() => Gm?.ServerCycleBotLevel()), 106, 107, 28).GetComponentInChildren<Text>();

            _start = Plank(_host, "lancer", Loc.T("lobby.start"), Once(() => Gm?.ServerTryStartGame()), 18, 146, 46, true);
            _handle = Plank(_host, "poignee", Loc.T("lobby.panel"), Once(() => SetOpen(!_open, MouseOwner)), 28, 181, 32);
            _handleText = _handle.GetComponentInChildren<Text>();
            Place();
        }

        /// <summary>A map to choose: its picture and its name. The whole room moves there.</summary>
        Choice Map(int index, int count)
        {
            // the three of them as wide as the plank under the board
            float w = (132f - 3f * (count - 1)) / count, picture = (w - 4f) * 168f / 300f;
            var frame = MenuKit.PictureButton(_board, "map-" + index, GameDatabase.I.white, Once(() => Net?.ServerChangeMap(index)), (18f + index * (w + 3f)) * Px, 28 * Px, w * Px, 37 * Px);
            frame.targetGraphic.color = MenuKit.Ink;
            var fill = MenuKit.Block(frame.transform, "fill", MapWood, Px, Px, (w - 2f) * Px, 35 * Px);
            MenuKit.Picture(frame.transform, "picture", MenuKit.Art("map_" + NetBootstrap.Maps[index].scene), 2 * Px, 2 * Px, (w - 4f) * Px, picture * Px);
            float under = 2f + picture;
            var name = Fit(MenuKit.Label(frame.transform, NetBootstrap.Maps[index].Name, 22, MenuKit.Cream, TextAnchor.MiddleCenter, 2 * Px, under * Px, (w - 4f) * Px, (36f - under) * Px), 14);
            return new Choice { button = frame, fill = fill, label = name, outline = MenuKit.Inked(name, 3f).GetComponent<InkOutline>() };
        }

        /// <summary>Local game, a click: the mouse goes with the keyboard.</summary>
        static InputDevice MouseOwner => !Couch.Active ? null : MenuFocus.UsingGamepad && _owner != null ? _owner : Keyboard.current != null ? (InputDevice)Keyboard.current : Mouse.current;

        /// <summary>The board falls, or goes back up.</summary>
        /// <param name="owner">Local game: the keyboard or the gamepad that asks; the others do not press its buttons.</param>
        public void SetOpen(bool open, InputDevice owner = null)
        {
            if (open == _open) return;
            // a change of mind on the way: it leaves from where it is
            float shown = Shown;
            _open = open;
            _owner = open ? owner : null;
            _moved = open ? (shown > 0f ? Fall * 0.5f : 0f) : Rise * Mathf.Sqrt(1f - Mathf.Clamp01(shown));
            AudioFx.Play(GameDatabase.I.sfx.uiClick, 0.5f);
            Place();
            if (open) TakeFocus();
            else
            {
                MenuFocus.Pop(_root);
                if (Couch.Active) MenuFocus.OnlyFor(null);
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            }
        }

        void TakeFocus()
        {
            if (Couch.Active) MenuFocus.OnlyFor(_owner);
            // everything hung here can be reached with a gamepad, the code too
            MenuFocus.Push(_root, () => SetOpen(false), _maps[NetBootstrap.CurrentMap].button);
        }

        /// <summary>0: up, 1: down; a little more when it bounces at the end of its ropes.</summary>
        float Shown
        {
            get
            {
                float t = Mathf.Clamp01(_moved / (_open ? Fall : Rise));
                if (!_open) return 1f - t * t;
                float q = t - 1f;
                return 1f + 1.9f * q * q * q + 0.9f * q * q;
            }
        }

        void Place()
        {
            float shown = Shown;
            _host.anchoredPosition = new Vector2(-8 * Px, -Mathf.LerpUnclamped(Up, Down, shown) * Px);
            bool seen = _open || shown > 0.001f;
            if (_board.gameObject.activeSelf != seen) _board.gameObject.SetActive(seen);
            Set(_handleText, Loc.T(_open ? "lobby.up" : "lobby.panel"));
        }

        // ---------------------------------------------------------------- Guests

        void BuildGuest()
        {
            _guest = UI.Rect(_root, "guest", new Vector2(1, 1), new Vector2(1, 1), new Vector2(-32, -32), new Vector2(172 * Px, 50 * Px));
            Rope(_guest, 14, 4);
            Rope(_guest, 157, 4);
            Piece(_guest, "code", 0, 0);
            _guestPicture = MenuKit.Picture(_guest, "picture", null, 12 * Px, 10 * Px, 54 * Px, 30 * Px);
            Fit(Write(_guest, Loc.T("lobby.waiting"), 30, MenuKit.Ink, 72, 15, 88, 11), 18);
            _guestSummary = Fit(Write(_guest, "", 26, MenuKit.Brown, 72, 31, 88, 20, false), 16);
        }

        // ---------------------------------------------------------------- Every image

        /// <summary>Shows the lobby as it is now, or hides it.</summary>
        public void Show(bool lobby)
        {
            lobby &= Gm != null && Net != null;
            // the game starts: the board is up when the room comes back here. Another map: it stays down
            if (!lobby && gameObject.activeSelf && _open && (Net == null || !Net.ChangingMap)) SetOpen(false);
            if (gameObject.activeSelf != lobby)
            {
                gameObject.SetActive(lobby);
                _moved = 99f;
                // another map: the board is still down
                if (lobby && _open) TakeFocus();
            }
            if (lobby) Refresh();
        }

        /// <summary>The key of the settings (the one that turns objects during a game), for the host.</summary>
        public void Listen()
        {
            if (!gameObject.activeSelf || !Net.Net.IsServer) return;
            // his gamepad is gone
            if (_open && Couch.Active && _owner is Gamepad && !_owner.added) SetOpen(false);
            foreach (var p in PlayerState.Simulated)
            {
                var input = p != null && p.IsHere ? p.Controller.Input : null;
                if (input == null || !input.Rotate.WasPressedThisFrame()) continue;
                var device = Couch.Active ? Couch.SeatOf(p)?.device : null;
                bool pad = Couch.Active ? device is Gamepad : MenuFocus.UsingGamepad;
                if (InputBindings.UsedInPlay("rotate", pad ? InputBindings.Device.Gamepad : InputBindings.Device.Keyboard)) continue;
                if (!_open || IsOwner(device)) SetOpen(!_open, device);
                return;
            }
        }

        void Refresh()
        {
            if (Gm == null || Net == null) return;
            bool host = Net.Net.IsServer;
            string info = Net.JoinInfo;
            bool hasCode = !string.IsNullOrEmpty(info);
            if (_code.gameObject.activeSelf != hasCode) _code.gameObject.SetActive(hasCode);
            if (hasCode)
            {
                Set(_codeText, info);
                Set(_codeLabel, info.IndexOf(':') >= 0 ? Loc.T("lobby.address") : Loc.T("lobby.code") + (Net.Active != null ? " · " + Net.Active.DisplayName : ""));
            }
            int players = PlayerState.ById.Count, bots = Gm.BotCount, min = GameDatabase.Config.minPlayersToStart;
            Set(_who, Loc.N("lobby.players", players) + (bots > 0 ? Loc.N("lobby.ofBots", bots) : "")
                      + (players < min ? Loc.T("lobby.needed", min) : ""));

            if (_seats.Count > 0) RefreshSeats();

            int map = NetBootstrap.CurrentMap;
            if (_host.gameObject.activeSelf != host) _host.gameObject.SetActive(host);
            if (_guest.gameObject.activeSelf == host) _guest.gameObject.SetActive(!host);
            if (host)
            {
                if (_moved < 1f)
                {
                    _moved += Time.unscaledDeltaTime;
                    Place();
                }
                bool busy = Net.ChangingMap;
                _start.interactable = !busy && players >= min && Couch.Missing == null;
                if (!_board.gameObject.activeSelf) return;
                for (int i = 0; i < _maps.Count; i++) { _maps[i].SetOn(i == map); _maps[i].button.interactable = !busy; }
                Set(_desc, NetBootstrap.Maps[map].Description);
                _modes[0].SetOn(Gm.Mode.Value == GameMode.Classic);
                _modes[1].SetOn(Gm.Mode.Value == GameMode.Infection);
                Set(_bots, bots.ToString());
                _less.interactable = !busy && bots > 0;
                _more.interactable = !busy && players < GameDatabase.Config.maxPlayers;
                Set(_level, BotBrain.LevelName(Gm.BotLevel.Value));
            }
            else
            {
                if (_shownMap != map)
                {
                    _shownMap = map;
                    _guestPicture.sprite = MenuKit.Art("map_" + NetBootstrap.Maps[map].scene);
                    _guestPicture.enabled = _guestPicture.sprite != null;
                }
                Set(_guestSummary, Loc.T("lobby.guest", NetBootstrap.Maps[map].Name, GameManager.ModeName(Gm.Mode.Value)));
            }
        }

        /// <summary>Only when it changed: a text redraws the whole canvas.</summary>
        static void Set(Text t, string s) { if (t.text != s) t.text = s; }
    }
}
