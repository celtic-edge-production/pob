using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The lobby's interface over the arena: the room code on the left; on the right the host's settings (map, mode, bots, start), or what he
    /// chose for the others. With a gamepad the stick moves the pirate: the same settings are in the pause menu.
    /// </summary>
    public class LobbyPanel : MonoBehaviour
    {
        const float Width = 636f, Pad = 33f, Inner = Width - Pad * 2f;

        // kept from one map to the next: a panel folded by the host stays folded
        static bool _folded;

        static GameManager Gm => GameManager.Instance;
        static NetBootstrap Net => NetBootstrap.I;

        /// <summary>One of the four seats of a local game.</summary>
        class SeatRow
        {
            public Image stripe, portrait, icon;
            public Text name, detail;
        }

        readonly List<SeatRow> _seats = new List<SeatRow>();
        RectTransform _root, _code, _host, _open, _guest;
        Text _codeText, _codeLabel, _who, _desc, _bots, _level, _fold, _summary, _guestSummary;
        Image _guestPicture;
        Button _start, _less, _more, _copy;
        readonly List<MenuKit.Card> _maps = new List<MenuKit.Card>(), _modes = new List<MenuKit.Card>();
        Image _shadow, _line, _fill, _edge;
        int _shownMap = -1;
        bool _wasFolded;

        /// <summary>Width taken on the right of the screen (0: nothing), for what the HUD shows there.</summary>
        public float RightWidth => !gameObject.activeSelf ? 0f : _host.gameObject.activeSelf || _guest.gameObject.activeSelf ? Width + 60f : 0f;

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

        /// <summary>A click must not leave the button selected: Enter, which starts the game, would press it again.</summary>
        static Action Once(Action action) => () =>
        {
            action();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        };

        // ---------------------------------------------------------------- Room code

        void BuildCode(Action copy)
        {
            _code = UI.Rect(_root, "code", new Vector2(0, 1), new Vector2(0, 1), new Vector2(48, -48), new Vector2(660, 144));
            var frame = MenuKit.Frame(_code, "frame", 0, 0, 660, 144);
            _codeLabel = MenuKit.Label(frame, "", 26, MenuKit.Brown, TextAnchor.MiddleLeft, 30, 18, 340, 34, false);
            // an IP address is longer than a room code
            _codeText = Fit(MenuKit.Label(frame, "", 64, MenuKit.Ink, TextAnchor.MiddleLeft, 30, 50, 348, 74), 26);
            _copy = MenuKit.Plank(frame, Loc.T("lobby.copy"), Once(copy), 396, 38, 234, 66, 32);
            var who = UI.Rect(_root, "who", new Vector2(0, 1), new Vector2(0, 1), new Vector2(54, -210), new Vector2(660, 44));
            _who = MenuKit.Inked(MenuKit.Label(who, "", 32, MenuKit.Cream, TextAnchor.MiddleLeft, 0, 0, 660, 44));
        }

        static Text Fit(Text t, int min)
        {
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.resizeTextForBestFit = true;
            t.resizeTextMaxSize = t.fontSize;
            t.resizeTextMinSize = min;
            return t;
        }

        // ---------------------------------------------------------------- Seats (local game)

        const float SeatsWidth = 560f, SeatStep = 88f;

        void BuildSeats()
        {
            float height = 96f + SeatStep * Couch.MaxSeats + 14f;
            var box = UI.Rect(_root, "seats", new Vector2(0, 1), new Vector2(0, 1), new Vector2(48, -48), new Vector2(SeatsWidth, height));
            var frame = MenuKit.Frame(box, "frame", 0, 0, SeatsWidth, height);
            MenuKit.Label(frame, Loc.T("couch.aboard"), 42, MenuKit.Ink, TextAnchor.MiddleLeft, 30, 24, SeatsWidth - 60, 52);
            for (int i = 0; i < Couch.MaxSeats; i++)
            {
                float y = 92f + i * SeatStep;
                var row = new SeatRow
                {
                    stripe = MenuKit.Block(frame, "stripe", MenuKit.Edge, 30, y, 10, SeatStep - 12),
                    portrait = MenuKit.Picture(frame, "portrait", null, 50, y + 4, 68, 68),
                    name = Fit(MenuKit.Label(frame, "", 32, MenuKit.Ink, TextAnchor.MiddleLeft, 130, y, 330, 40), 20),
                    detail = MenuKit.Label(frame, "", 24, MenuKit.Brown, TextAnchor.MiddleLeft, 130, y + 40, 340, 34, false),
                    icon = MenuKit.Picture(frame, "icon", null, SeatsWidth - 88, y + 10, 56, 56),
                };
                row.icon.preserveAspect = row.portrait.preserveAspect = true;
                _seats.Add(row);
            }
            _who.rectTransform.parent.GetComponent<RectTransform>().anchoredPosition = new Vector2(54, -(48 + height + 14));
        }

        void RefreshSeats()
        {
            var db = GameDatabase.I;
            bool press = Mathf.Repeat(Time.unscaledTime, 1.1f) < 0.75f;
            // what a free device has to press: the key while the keyboard is free, else the button
            string key = !Couch.KeyboardTaken && Mathf.Repeat(Time.unscaledTime, 4.4f) < 2.2f ? "key_space" : "pad_a";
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
                Set(row.detail, ready ? Couch.DeviceName(seat) : asks ? Couch.KeyboardTaken ? Loc.T("couch.pressA") : Loc.T("couch.press") : "");
                row.icon.sprite = ready ? db.Prompt(seat.OnGamepad ? "pad_dpad" : "mouse_left") : asks ? db.Prompt(key) : null;
                row.icon.enabled = row.icon.sprite != null && (ready || press);
            }
        }

        // ---------------------------------------------------------------- Host

        const float OpenHeight = 716f, FoldedHeight = 272f;

        void BuildHost()
        {
            _host = UI.Rect(_root, "host", new Vector2(1, 1), new Vector2(1, 1), new Vector2(-48, -48), new Vector2(Width, OpenHeight));
            // the frame by hand: its height changes when it is folded
            _shadow = MenuKit.Block(_host, "shadow", new Color(MenuKit.Ink.r, MenuKit.Ink.g, MenuKit.Ink.b, 0.5f), 0, 12, Width, OpenHeight);
            _line = MenuKit.Block(_host, "line", MenuKit.Ink, 0, 0, Width, OpenHeight);
            _line.raycastTarget = true;
            _fill = MenuKit.Block(_line.transform, "fill", MenuKit.Parchment, 6, 6, Width - 12, OpenHeight - 12);
            _edge = MenuKit.Block(_line.transform, "edge", MenuKit.Edge, 6, OpenHeight - 15, Width - 12, 9);
            var t = _line.transform;
            MenuKit.Label(t, Loc.T("lobby.settings"), 42, MenuKit.Ink, TextAnchor.MiddleLeft, Pad, 26, 400, 52);
            var fold = MenuKit.Plank(t, Loc.T("lobby.fold"), Once(() => { _folded = !_folded; Refresh(); }), Width - Pad - 150, 28, 150, 48, 24);
            _fold = fold.GetComponentInChildren<Text>();

            _open = MenuKit.Group(t, "open", 0, 0, Width, OpenHeight);
            MenuKit.Label(_open, Loc.T("lobby.map"), 30, MenuKit.Ink, TextAnchor.MiddleLeft, Pad, 92, 200, 36);
            MapCards(_open, _maps, Pad, 134, Inner, 22);
            _desc = MenuKit.Label(_open, "", 23, MenuKit.Brown, TextAnchor.UpperLeft, Pad, 298, Inner, 90, false);

            MenuKit.Label(_open, Loc.T("lobby.mode"), 30, MenuKit.Ink, TextAnchor.MiddleLeft, Pad, 396, 116, 66);
            const float x = Pad + 120f, w = Inner - 120f;
            var modes = new[] { GameMode.Classic, GameMode.Infection };
            for (int i = 0; i < modes.Length; i++)
            {
                var mode = modes[i];
                var card = MenuKit.MakeCard(_open, "mode-" + mode, Once(() => { if (Gm != null && Gm.Mode.Value != mode) Gm.ServerCycleMode(); }), x + i * (w + 12) * 0.5f, 396, (w - 12) * 0.5f, 66);
                MenuKit.Label(card.Root, GameManager.ModeName(mode), 28, MenuKit.Ink, TextAnchor.MiddleCenter, 0, 0, (w - 12) * 0.5f, 64);
                _modes.Add(card);
            }

            MenuKit.Label(_open, Loc.T("lobby.bots"), 30, MenuKit.Ink, TextAnchor.MiddleLeft, Pad, 480, 116, 66);
            _less = MenuKit.Knob(_open, "-", Once(() => Gm?.ServerRemoveBot()), x, 480, 66, 66, 40);
            _bots = MenuKit.Label(_open, "", 38, MenuKit.Ink, TextAnchor.MiddleCenter, x + 66, 480, 66, 66);
            _more = MenuKit.Knob(_open, "+", Once(() => Gm?.ServerAddBot()), x + 132, 480, 66, 66, 40);
            var level = MenuKit.Plank(_open, Loc.T("lobby.level"), Once(() => Gm?.ServerCycleBotLevel()), x + 210, 480, w - 210, 66, 28);
            _level = level.GetComponentInChildren<Text>();

            _summary = MenuKit.Label(t, "", 28, MenuKit.Brown, TextAnchor.MiddleLeft, Pad, 88, Inner, 50, false);
            _start = MenuKit.Plank(t, Loc.T("lobby.start"), Once(() => Gm?.ServerTryStartGame()), Pad, 580, Inner, 96, 46, true);
            Fold();
        }

        /// <summary>The maps side by side; a click moves the whole room there. Shared with the pause menu.</summary>
        public static void MapCards(Transform parent, List<MenuKit.Card> cards, float x, float y, float width, int fontSize)
        {
            int n = NetBootstrap.Maps.Length;
            float w = (width - 12f * (n - 1)) / n, picture = (w - 12f) * 168f / 300f, label = fontSize * 1.9f;
            for (int i = 0; i < n; i++)
            {
                int index = i;
                var card = MenuKit.MakeCard(parent, "map-" + i, Once(() => Net?.ServerChangeMap(index)), x + i * (w + 12), y, w, picture + 12 + label);
                MenuKit.Picture(card.Root, "picture", MenuKit.Art("map_" + NetBootstrap.Maps[i].scene), 6, 6, w - 12, picture);
                MenuKit.Label(card.Root, NetBootstrap.Maps[i].Name, fontSize, MenuKit.Ink, TextAnchor.MiddleCenter, 6, picture + 6, w - 12, label);
                cards.Add(card);
            }
        }

        // ---------------------------------------------------------------- Guests

        void BuildGuest()
        {
            const float w = 510f, inner = w - 60f, picture = inner * 168f / 300f;
            _guest = UI.Rect(_root, "guest", new Vector2(1, 1), new Vector2(1, 1), new Vector2(-48, -48), new Vector2(w, picture + 196));
            var frame = MenuKit.Frame(_guest, "frame", 0, 0, w, picture + 196);
            MenuKit.Label(frame, Loc.T("lobby.waiting"), 36, MenuKit.Ink, TextAnchor.MiddleLeft, 30, 22, inner, 46);
            _guestPicture = MenuKit.Picture(frame, "picture", null, 30, 80, inner, picture);
            _guestSummary = MenuKit.Label(frame, "", 28, MenuKit.Brown, TextAnchor.MiddleLeft, 30, picture + 90, inner, 80, false);
        }

        // ---------------------------------------------------------------- Every image

        /// <summary>Shows the lobby as it is now, or hides it.</summary>
        public void Show(bool lobby)
        {
            lobby &= Gm != null && Net != null;
            if (gameObject.activeSelf != lobby) gameObject.SetActive(lobby);
            if (lobby) Refresh();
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
            string mode = GameManager.ModeName(Gm.Mode.Value);
            if (_host.gameObject.activeSelf != host) _host.gameObject.SetActive(host);
            if (_guest.gameObject.activeSelf == host) _guest.gameObject.SetActive(!host);
            if (host)
            {
                if (_open.gameObject.activeSelf == _folded || _wasFolded != _folded) Fold();
                bool busy = Net.ChangingMap;
                for (int i = 0; i < _maps.Count; i++) { _maps[i].SetOn(i == map); _maps[i].button.interactable = !busy; }
                Set(_desc, NetBootstrap.Maps[map].Description);
                _modes[0].SetOn(Gm.Mode.Value == GameMode.Classic);
                _modes[1].SetOn(Gm.Mode.Value == GameMode.Infection);
                Set(_bots, bots.ToString());
                _less.interactable = !busy && bots > 0;
                _more.interactable = !busy && players < GameDatabase.Config.maxPlayers;
                Set(_level, BotBrain.LevelName(Gm.BotLevel.Value));
                Set(_summary, Loc.T("lobby.summary", NetBootstrap.Maps[map].Name, mode, Loc.N("lobby.nbots", bots)));
                _start.interactable = !busy && players >= min && Couch.Missing == null;
            }
            else
            {
                if (_shownMap != map)
                {
                    _shownMap = map;
                    _guestPicture.sprite = MenuKit.Art("map_" + NetBootstrap.Maps[map].scene);
                    _guestPicture.enabled = _guestPicture.sprite != null;
                }
                Set(_guestSummary, Loc.T("lobby.guest", NetBootstrap.Maps[map].Name, mode));
            }
        }

        void Fold()
        {
            _wasFolded = _folded;
            _open.gameObject.SetActive(!_folded);
            _summary.gameObject.SetActive(_folded);
            _fold.text = _folded ? Loc.T("lobby.unfold") : Loc.T("lobby.fold");
            float h = _folded ? FoldedHeight : OpenHeight;
            _shadow.rectTransform.sizeDelta = _line.rectTransform.sizeDelta = new Vector2(Width, h);
            _fill.rectTransform.sizeDelta = new Vector2(Width - 12, h - 12);
            _edge.rectTransform.anchoredPosition = new Vector2(6, -(h - 15));
            // buttons are held by their middle
            _start.GetComponent<RectTransform>().anchoredPosition = new Vector2(Width * 0.5f, -(h - 136 + 48));
        }

        /// <summary>Only when it changed: a text redraws the whole canvas.</summary>
        static void Set(Text t, string s) { if (t.text != s) t.text = s; }
    }
}
