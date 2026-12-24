using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The end of a game, on the deck of the ship: the picture closes on the arena and opens on a podium of crates, the third and the second fall
    /// on theirs, then the winner on his, with his name on the sail, a crown and confetti; the camera makes room for the scores, that come down on
    /// their ropes with the titles and the experience. Everything is computed from the time since the beginning (<see cref="Place"/>): Enter,
    /// Space, A, Start or a click goes to the scores at once. The pictures are in Resources/Menu/Fin and in Resources/Menu/Bateau.
    /// </summary>
    public class ResultsShow : MonoBehaviour
    {
        /// <summary>What this player has won, for the plank under the scores (null: he was not in the game).</summary>
        public class Reward
        {
            public int xp, awards;
            public float before;
            public XpResult result;
        }

        /// <summary>Somebody of the game, as he was at its end: he can leave while the scores are shown.</summary>
        class Actor
        {
            public ResultEntry entry;
            public string name = "?";
            public Color color = Color.white, tint = Color.white;
            public int skin, variant;
            public bool you, right = true, wins, lies;
            public float x, feet, lands; // on the page; seconds (0: he is there from the beginning)
            public Image image, crown, dust;
        }

        /// <summary>One line of the scores.</summary>
        class Row
        {
            public RectTransform rect;
            public CanvasGroup group;
            public Vector2 rest;
            public float starts;
            public Text line;
            public float hidden; // what does not fit of its text, in units
        }

        class Paper
        {
            public RectTransform rect;
            public float x, y, speed, phase;
        }

        // one pixel of the drawings, in units of the page
        const float Px = MenuShip.Px;
        // in pixels of the ship: its mast, its deck; how far the camera goes to make room for the scores
        const float Mast = 799f, Deck = 223f, Aside = 112f;
        // seconds
        const float Closes = 0.5f, Opens = 0.6f, Drop = 0.42f, Dance = 2.2f;
        // the line under a name that is too long: it waits, goes by slowly (units per second), waits, fades out and in again at its beginning. All of them together
        const float ScrollWait = 2f, ScrollSpeed = 50f, ScrollEnd = 1.5f, ScrollFade = 0.3f;
        const float Wide = 1150f;
        const float NewsTime = 3.5f;
        static readonly Color NewsColor = new Color(1f, 0.82f, 0.3f);
        const int Papers = 80, TitleSize = 84; // sixteen letters fit in the sail

        static readonly float[] Heights = { 40f, 28f, 18f };
        static readonly AnimKey[] Dances = { AnimKey.Dance1, AnimKey.Dance3, AnimKey.Dance2, AnimKey.Dance4 };

        /// <summary>Is the show going on? The key that ends it must not send the room back to the lobby at the same time.</summary>
        public static bool Playing => _current != null && (_current._t < _current._end || _current._skippedAt == Time.frameCount);
        static ResultsShow _current;

        readonly List<Actor> _actors = new List<Actor>();
        readonly List<string> _messages = new List<string>();
        readonly List<Row> _rows = new List<Row>();
        readonly List<Paper> _papers = new List<Paper>();
        readonly List<(float at, Action play)> _sounds = new List<(float, Action)>();
        RectTransform _world, _ship, _far, _bank, _sea, _title, _board, _plank, _fill;
        Text _wait, _winner, _names, _news, _level;
        GameObject _footer;
        CreditsIris _iris;
        Reward _reward;
        float _t, _third, _second, _first, _crown, _pan, _falls, _lines, _xp, _end, _cameraX, _barWidth, _round;
        int _nextSound, _skippedAt = -1;
        bool _counting;

        static GameDatabase Db => GameDatabase.I;

        public static ResultsShow Create(RectTransform root, ResultEntry[] results, Reward reward, GameObject footer)
        {
            var s = root.gameObject.AddComponent<ResultsShow>();
            s._reward = reward;
            s._footer = footer;
            s.Build(root, results);
            _current = s;
            return s;
        }

        void OnDestroy()
        {
            if (_current == this) _current = null;
        }

        // ---------------------------------------------------------------- Building

        void Build(RectTransform root, ResultEntry[] results)
        {
            // two players: nobody to wait for on the third crate
            float gone = results.Length > 2 ? 0f : 0.6f;
            _third = 1.6f;
            _second = 2.2f - gone;
            _first = 3.4f - gone;
            _crown = _first + 0.5f;
            _pan = _crown + 1.45f;
            _falls = _pan + 0.35f;
            _lines = _falls + 0.55f;
            _xp = _lines + 0.16f * results.Length + 0.35f;
            _end = _xp + 0.2f;

            var page = MenuStage.Create(root, "page");
            _world = MenuKit.Group(page, "world", 0, 0, MenuStage.Width, MenuStage.Height);
            BuildSea();
            _ship = MenuKit.Group(_world, "ship", 0, 0, MenuStage.Width, MenuStage.Height);
            MenuShip.Piece(_ship, "greement", 0, -130f * Px);
            MenuShip.Piece(_ship, "navire", 0, 0);
            for (int i = 0; i < results.Length; i++) _actors.Add(Meet(results[i], i, results));
            BuildSail();
            BuildPodium();
            BuildPapers();
            BuildBoard(page);
            _iris = MenuKit.Group(page, "iris", 0, 0, MenuStage.Width, MenuStage.Height).gameObject.AddComponent<CreditsIris>();
            _iris.color = new Color(0.05f, 0.045f, 0.07f);
            _iris.raycastTarget = false;
            BuildSounds();
            Place();
        }

        void BuildSea()
        {
            // screens taller than the page see higher than the picture
            MenuKit.Block(_world, "above", new Color(221 / 255f, 198 / 255f, 161 / 255f), -960, -1130, 3840, 1002);
            MenuKit.Picture(_world, "sky", MenuKit.Art("Bateau/ciel"), -960, -130, 3840, 796);
            _far = MenuKit.Group(_world, "far", 0, 0, MenuStage.Width, MenuStage.Height);
            _bank = MenuKit.Group(_far, "bank", 0, 0, MenuStage.Width, MenuStage.Height);
            for (int i = -1; i < 4; i++) MenuShip.Piece(_bank, "nuages", i * 448f * Px, 371);
            _sea = MenuKit.Group(_far, "sea", 0, 655, MenuStage.Width, MenuStage.Height);
            MenuKit.Block(_sea, "water", new Color(143 / 255f, 170 / 255f, 206 / 255f), -960, 0, 3840, 1700);
            MenuKit.Block(_sea, "line", new Color(236 / 255f, 242 / 255f, 246 / 255f), -960, 0, 3840, 4);
            var glints = MenuKit.Sheet("Bateau/reflets", 4, 5f);
            for (int i = 0; i < 12; i++) MenuKit.Animated(_sea, SeaBackdrop.Shifted(glints, i & 3), i * 331 - 960, 18 + i * 37 % 74, Px);
        }

        Actor Meet(ResultEntry entry, int index, ResultEntry[] all)
        {
            var a = new Actor { entry = entry, wins = entry.rank == 1 };
            if (PlayerState.ById.TryGetValue(entry.clientId, out var p) && p != null)
            {
                a.name = p.Name;
                a.color = p.Color;
                a.skin = p.Skin.Value;
                a.variant = p.Variant.Value;
                a.you = p.IsYou;
            }
            a.right = Db.Skin(a.skin).facesRight;
            a.tint = Db.Variant(a.variant).tint;
            // the podium: the first in the middle, the second on the left, the third on the right; the others on the deck, on both sides
            float side = index % 2 == 1 ? -1f : 1f;
            float away = index == 0 ? 0f : index < 3 ? 58f : 120f + 54f * ((index - 3) / 2);
            a.x = (Mast + side * away) * Px;
            a.feet = (Deck - (index < 3 ? Heights[Mathf.Clamp(entry.rank, 1, 3) - 1] : 0f)) * Px;
            a.lands = index == 0 ? _first : index == 1 ? _second : index == 2 ? _third : 0f;
            a.lies = index >= 3 && index == all.Length - 1 && !a.wins;
            return a;
        }

        void BuildSail()
        {
            const float x = (Mast - 146f) * Px;
            MenuShip.Piece(_ship, "ecoutes", x - 120, 80);
            MenuShip.Piece(_ship, "voile", x, 80).gameObject.AddComponent<SailWave>();
            _title = MenuKit.Group(_ship, "title", x, 80, 1168, 396);
            MenuShip.Piece(_ship, "vergue", x - 52, 44);
            _wait = MenuKit.Inked(MenuKit.Label(_title, "", TitleSize, MenuKit.Cream, TextAnchor.MiddleCenter, 20, 120, 1128, 140), 7f);
            var winners = _actors.Where(a => a.wins).ToList();
            bool alone = winners.Count == 1;
            // his name in his colour, the rest like the other texts of the sail; the same size for everybody, whatever the length of the name; seen between the edge of the screen and the scores: 900 units
            string winner = "<color=#" + ColorUtility.ToHtmlStringRGB(Color.Lerp(winners[0].color, Color.white, 0.15f)) + ">" + winners[0].name + "</color>";
            _winner = Middle(Fit(MenuKit.Inked(MenuKit.Label(_title, alone ? Loc.T("result.winner", winner) : Loc.T("result.tie"), TitleSize, MenuKit.Cream, TextAnchor.MiddleCenter, 134, alone ? 120 : 62, 900, 140), 7f), 50));
            _names = Middle(Fit(MenuKit.Inked(MenuKit.Label(_title, alone ? "" : string.Join(", ", winners.Select(w => w.name)), 60, MenuKit.Cream, TextAnchor.MiddleCenter, 134, 190, 900, 130), 6f), 26));
        }

        void BuildPodium()
        {
            for (int i = _actors.Count - 1; i >= 3; i--) Draw(_actors[i]);
            for (int i = 0; i < Mathf.Min(3, _actors.Count); i++)
            {
                int place = Mathf.Clamp(_actors[i].entry.rank, 1, 3);
                float h = Heights[place - 1] * Px;
                var crate = MenuKit.Picture(_ship, "crate", MenuKit.Art("Fin/caisse_" + place), _actors[i].x - 28f * Px, Deck * Px - h, 56f * Px, h);
                MenuKit.Inked(MenuKit.Label(crate.transform, _actors[i].entry.rank.ToString(), new[] { 92, 70, 52 }[place - 1], MenuKit.Cream, TextAnchor.MiddleCenter, 0, 0, 56f * Px, h - 4), 6f);
            }
            // the winner in front of the others
            for (int i = Mathf.Min(3, _actors.Count) - 1; i >= 0; i--) Draw(_actors[i]);
        }

        void Draw(Actor a)
        {
            a.image = MenuKit.Picture(_ship, "actor", null, 0, 0, 0, 0);
            a.image.color = a.tint;
            if (a.lands > 0f) a.dust = MenuKit.Picture(_ship, "dust", null, 0, 0, 0, 0);
            if (!a.wins || Db.crown == null) return;
            a.crown = MenuKit.Picture(_ship, "crown", Db.crown, 0, 0, 0, 0);
            a.crown.rectTransform.pivot = new Vector2(0.5f, 0f);
            a.crown.rectTransform.sizeDelta = Db.crown.rect.size * Px;
        }

        void BuildPapers()
        {
            var colors = new[] { new Color(0.91f, 0.35f, 0.35f), new Color(0.98f, 0.77f, 0.31f), new Color(0.43f, 0.8f, 0.43f), new Color(0.35f, 0.63f, 0.94f), new Color(0.94f, 0.51f, 0.75f), MenuKit.Cream };
            var random = new System.Random(4);
            float Between(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
            for (int i = 0; i < Papers; i++)
            {
                float size = random.Next(2) == 0 ? 8f : 12f;
                _papers.Add(new Paper
                {
                    rect = MenuKit.Block(_ship, "paper", colors[i % colors.Length], 0, 0, size, 8).rectTransform,
                    x = (Mast + Between(-160f, 160f)) * Px, y = Between(-760f, -60f), speed = Between(104f, 208f), phase = Between(0f, 6f),
                });
            }
        }

        static Text Fit(Text t, int min)
        {
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.resizeTextForBestFit = true;
            t.resizeTextMaxSize = t.fontSize;
            t.resizeTextMinSize = min;
            return t;
        }

        /// <summary>Held by its middle, to grow in place.</summary>
        static Text Middle(Text t)
        {
            var r = t.rectTransform;
            r.anchoredPosition += Vector2.Scale(r.sizeDelta, new Vector2(0.5f, 0.5f) - r.pivot);
            r.pivot = new Vector2(0.5f, 0.5f);
            return t;
        }

        // ---------------------------------------------------------------- Scores

        const float BoardX = 246f, BoardWidth = 226f;

        void BuildBoard(Transform page)
        {
            // the board is as high as its lines; more than six: they are closer
            int count = _actors.Count, size = count <= 4 ? 4 : count <= 6 ? 6 : 8;
            float height = size == 4 ? 126f : size == 6 ? 176f : 200f, step = (size == 8 ? 22f : 25f) * Px;
            _board = MenuKit.Group(page, "board", BoardX * Px, 0, BoardWidth * Px, 270f * Px);
            LobbyPanel.Rope(_board, 16, 4);
            LobbyPanel.Rope(_board, BoardWidth - 17, 4);
            LobbyPanel.Rope(_board, 34, height + 10, 16);
            LobbyPanel.Rope(_board, BoardWidth - 35, height + 10, 16);
            Piece(_board, "scores_" + size, 0, 0);
            for (int i = 0; i < count; i++) BuildRow(_actors[i], i, count, step);
            if (_reward != null) BuildReward(height + (size == 8 ? 3f : 7f)); // the line under it stays above the bar of keys
        }

        static Image Piece(Transform parent, string art, float x, float y)
        {
            var sprite = MenuKit.Art("Fin/" + art);
            var size = sprite != null ? sprite.rect.size * Px : Vector2.zero;
            return MenuKit.Picture(parent, art, sprite, x * Px, y * Px, size.x, size.y);
        }

        void BuildRow(Actor a, int index, int count, float step)
        {
            const float width = (BoardWidth - 26f) * Px;
            var rest = new Vector2(13f * Px, 13f * Px + index * step);
            var box = MenuKit.Group(_board, "row", rest.x, rest.y, width, step);
            var row = new Row { rect = box, rest = new Vector2(rest.x, -rest.y), starts = _lines + (count - 1 - index) * 0.16f };
            row.group = box.gameObject.AddComponent<CanvasGroup>();
            if (a.wins) MenuKit.Block(box, "back", new Color(252 / 255f, 196 / 255f, 110 / 255f), 0, 0, width, step - 4);
            else if (index % 2 == 0) MenuKit.Block(box, "back", new Color(233 / 255f, 212 / 255f, 170 / 255f), 0, 0, width, step - 4);
            // your own line
            if (a.you) MenuKit.Block(box, "you", a.color, 0, 0, 8, step - 4);
            float middle = step * 0.5f - 2f;
            MenuKit.Label(box, a.entry.rank.ToString(), 44, a.wins ? new Color(138 / 255f, 60 / 255f, 50 / 255f) : MenuKit.Ink, TextAnchor.MiddleCenter, 12, 0, 72, step - 4);
            PlayerMedal.Small(box, a.skin, a.variant, a.color, 148, middle);
            var dark = new Color(a.color.r * 0.6f, a.color.g * 0.6f, a.color.b * 0.6f);
            MenuKit.Label(box, a.entry.score.ToString(), 44, MenuKit.Ink, TextAnchor.MiddleRight, width - 112, 0, 92, step - 4);

            // his titles under his name; without any, his name is in the middle of the line
            var titles = Enumerable.Range(0, 6).Where(t => (a.entry.awards & (1 << t)) != 0).Select(t => GameManager.AwardName((Award)t)).ToList();
            Fit(MenuKit.Label(box, a.name, 36, dark, TextAnchor.MiddleLeft, 216, titles.Count > 0 ? middle - 42 : middle - 23, width - 216f - 120f, 46), 16);
            if (titles.Count > 0)
            {
                const float seen = width - 216f - 116f;
                var window = MenuKit.Group(box, "line", 216, middle + 6, seen, 32);
                window.gameObject.AddComponent<RectMask2D>();
                row.line = MenuKit.Label(window, string.Join(" · ", titles), 24, MenuKit.Brown, TextAnchor.MiddleLeft, 0, 0, seen, 32);
                row.line.horizontalOverflow = HorizontalWrapMode.Overflow;
                // two titles always fit; three or more do not: the line moves
                row.hidden = Mathf.Max(0f, row.line.preferredWidth + 4f - seen);
                if (row.hidden > 0f) _round = Mathf.Max(_round, ScrollWait + row.hidden / ScrollSpeed + ScrollEnd);
            }
            _rows.Add(row);
        }

        void BuildReward(float y)
        {
            _plank = Piece(_board, "xp", 15, y).rectTransform;
            var level = Fit(MenuKit.Inked(MenuKit.Label(_plank, Loc.T("ui.level.short", _reward.result.oldLevel), 34, MenuKit.Cream, TextAnchor.MiddleLeft, 48, 30, 164, 56), 4f), 16);
            const float x = 212f, width = 316f;
            MenuKit.Block(_plank, "bar-line", MenuKit.Ink, x, 40, width + 8, 40);
            MenuKit.Block(_plank, "bar-back", new Color(92 / 255f, 72 / 255f, 84 / 255f), x + 4, 44, width, 32);
            var fill = MenuKit.Block(_plank, "bar", new Color(150 / 255f, 226 / 255f, 96 / 255f), x + 4, 44, width * _reward.before, 32).rectTransform;
            // local game: only player 1 has a profile here
            string gain = Couch.Active && PlayerState.Local != null ? Loc.T("couch.xp", PlayerState.Local.Name, _reward.xp) : "+" + _reward.xp + " XP";
            Fit(MenuKit.Inked(MenuKit.Label(_plank, gain, 32, new Color(190 / 255f, 250 / 255f, 140 / 255f), TextAnchor.MiddleLeft, x + width + 24, 30, 206, 56), 4f), 14);
            // under it, one after the other: what he unlocked, then why he has his titles
            _news = Fit(MenuKit.Inked(MenuKit.Label(_board, "", 28, NewsColor, TextAnchor.MiddleCenter, 0, (y + 32f) * Px, BoardWidth * Px, 40), 4f), 16);
            if (_reward.result.unlocks != null)
                foreach (string unlocked in _reward.result.unlocks) _messages.Add(Loc.T("result.unlocked", unlocked));
            for (int t = 0; t < 6; t++)
                if ((_reward.awards & (1 << t)) != 0) _messages.Add(Loc.T("result.why", GameManager.AwardName((Award)t), GameManager.AwardDescription((Award)t)));
            _fill = fill;
            _level = level;
            _barWidth = width;
        }

        // ---------------------------------------------------------------- Sounds

        void BuildSounds()
        {
            void At(float at, AudioClip clip, float volume, float pitch = 1f) => _sounds.Add((at, () => AudioFx.Play(clip, volume, 0f, pitch)));
            var s = Db.sfx;
            At(0f, s.whoosh, 0.5f);
            At(Opens, s.whoosh, 0.4f, 1.2f);
            foreach (var a in _actors)
            {
                if (a.lands <= 0f) continue;
                At(a.lands - Drop, s.whoosh, 0.3f, 1.2f);
                At(a.lands, s.land, 0.9f, a.lands == _first ? 0.85f : a.lands == _second ? 1.05f : 1.15f);
            }
            // a drum roll before the winner
            float from = _second + 0.45f, to = _first - 0.12f;
            for (float t = from; t < to; t += 0.062f) At(t, s.land, 0.16f + 0.34f * (t - from) / (to - from), 1.5f);
            At(_first, s.win, 0.5f);
            _sounds.Add((_first, () => AudioFx.Music(s.musicWin)));
            At(_crown, s.pickup, 0.6f);
            At(_falls, s.whoosh, 0.5f, 0.9f);
            At(_falls + 0.4f, s.place, 0.7f);
            for (int i = 0; i < _actors.Count; i++) At(_lines + i * 0.16f, s.uiHover, 0.5f, 1f + 0.05f * i);
            _sounds.Sort((a, b) => a.at.CompareTo(b.at));
            // the music of the arena leaves its place to the drum
            AudioFx.MusicPitch(1f);
        }

        // ---------------------------------------------------------------- Every image

        void Update()
        {
            _t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (_t < _end && _t > 0.2f && !PlayerController.UiBlocksInput && Pressed()) Skip();
            if (_t < _first && _nextSound > 0) AudioFx.Duck(0.35f);
            while (_nextSound < _sounds.Count && _sounds[_nextSound].at <= _t) _sounds[_nextSound++].play();
            if (!_counting && _t >= _xp && _reward != null)
            {
                _counting = true;
                gameObject.AddComponent<XpBarAnimator>().Init(_fill, _level, _reward.before, _reward.result, _barWidth, "ui.level.short", 0.2f);
            }
            Place();
        }

        static bool Pressed()
        {
            var k = Keyboard.current;
            if (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame)) return true;
            var m = Mouse.current;
            if (m != null && m.leftButton.wasPressedThisFrame) return true;
            foreach (var g in Gamepad.all) if (PadStyle.Confirm(g).wasPressedThisFrame || g.startButton.wasPressedThisFrame) return true;
            return false;
        }

        /// <summary>To the scores at once.</summary>
        void Skip()
        {
            _skippedAt = Time.frameCount;
            _t = _end;
            while (_nextSound < _sounds.Count && _sounds[_nextSound].at <= _t) _nextSound++;
            AudioFx.Music(Db.sfx.musicWin);
            AudioFx.Play(Db.sfx.win, 0.5f, 0f);
        }

        void Place()
        {
            float time = Time.unscaledTime;
            // the arena, black, the ship
            bool ship = _t >= Closes;
            if (_world.gameObject.activeSelf != ship) _world.gameObject.SetActive(ship);
            float round = ship ? Wide * Mathf.SmoothStep(0f, 1f, (_t - Opens) / 0.5f) : Wide * (1f - Mathf.SmoothStep(0f, 1f, _t / (Closes - 0.05f)));
            if (_iris.gameObject.activeSelf != round < Wide) _iris.gameObject.SetActive(round < Wide);
            if (round < Wide) _iris.Set(new Vector2(960f, 600f), round);

            _cameraX = (Mast - 240f + Aside * Mathf.SmoothStep(0f, 1f, (_t - _pan) / 0.75f)) * Px;
            float shake = 0f;
            foreach (var a in _actors)
            {
                float since = _t - a.lands;
                if (a.lands > 0f && since >= 0f && since < 0.22f) shake += Mathf.Round(Mathf.Cos(since * 60f) * (1f - since / 0.22f) * (a.lands == _first ? 3f : 1f)) * Px;
            }
            _ship.anchoredPosition = new Vector2(-Mathf.Round(_cameraX), -shake);
            _bank.anchoredPosition = new Vector2(-Mathf.Round(Mathf.Repeat(time * 16f + _cameraX * 0.175f, 448f * Px)), 0);
            _sea.anchoredPosition = new Vector2(-Mathf.Round((_cameraX - (Mast - 240f) * Px) * 0.3f), -655f - Mathf.Round(4f * Mathf.Sin(time * 1.3f)));
            _title.anchoredPosition = new Vector2((Mast - 146f) * Px, -80f - Px * Mathf.Round(2.2f * (1f + 0.5f * Mathf.Sin(time * 1.9f + 3.2f))));

            foreach (var a in _actors) Place(a);
            PlaceTitle();
            PlacePapers();
            PlaceBoard();
        }

        void Place(Actor a)
        {
            float since = _t - a.lands, up = 0f;
            bool here = a.lands <= 0f || since > -Drop;
            a.image.enabled = here;
            if (a.crown != null) a.crown.enabled = here && _t > _crown - 0.3f;
            if (a.dust != null) a.dust.enabled = false;
            if (!here) return;
            Sprite pose;
            bool dances = a.wins && _t >= _crown;
            if (a.lies) pose = Frame(a, AnimKey.DeadGround, 99f, false);
            else if (since < 0f && a.lands > 0f)
            {
                float fallen = 1f + since / Drop;
                up = 880f * (1f - fallen * fallen);
                pose = Frame(a, AnimKey.Fall, _t, true);
            }
            else if (a.lands > 0f && since < 0.18f) pose = Frame(a, AnimKey.Ground, since, false);
            else if (dances)
            {
                // one dance after the other
                float dancing = _t - _crown;
                pose = Frame(a, Dances[(int)(dancing / Dance) % Dances.Length], dancing % Dance, true);
            }
            else pose = Frame(a, AnimKey.Idle, _t, true);
            Show(a.image, pose, a.x, a.feet - up, a.right);

            if (a.dust != null && since >= 0f)
            {
                var anim = Db.fx.landDust;
                int k = anim != null && anim.IsValid ? (int)(since * anim.fps) : 99;
                if (k < 99 && k < anim.frames.Length) Show(a.dust, anim.frames[k], a.x, a.feet + 8f, true);
            }
            if (a.crown == null || !a.crown.enabled || pose == null) return;
            var head = HeadOf(pose);
            float falls = dances ? 0f : Mathf.Clamp01((_crown - _t) / 0.3f) * 360f;
            a.crown.rectTransform.anchoredPosition = new Vector2(a.x + (a.right ? head.x : -head.x) * Px, -(a.feet - up) + head.y * Px - 4f * Px + falls);
        }

        /// <summary>The picture of an animation at this time; a character without it keeps his idle one.</summary>
        static Sprite Frame(Actor a, AnimKey key, float t, bool loop)
        {
            var anim = SkinPalette.Get(a.skin, a.variant, key);
            if (anim == null || !anim.IsValid) anim = SkinPalette.Get(a.skin, a.variant, AnimKey.Idle);
            if (anim == null || !anim.IsValid) return null;
            int k = Mathf.Max(0, (int)(t * anim.fps));
            return anim.frames[loop ? k % anim.frames.Length : Mathf.Min(k, anim.frames.Length - 1)];
        }

        /// <summary>Feet at this place of the ship: the pivot of the characters' pictures.</summary>
        static void Show(Image img, Sprite sprite, float x, float y, bool right)
        {
            img.enabled = sprite != null;
            if (sprite == null) return;
            var r = img.rectTransform;
            var size = sprite.rect.size;
            img.sprite = sprite;
            r.pivot = new Vector2(sprite.pivot.x / size.x, sprite.pivot.y / size.y);
            r.sizeDelta = size * Px;
            r.localScale = new Vector3(right ? 1f : -1f, 1f, 1f);
            r.anchoredPosition = new Vector2(Mathf.Round(x), -Mathf.Round(y));
        }

        static readonly Dictionary<Sprite, Vector2> Heads = new Dictionary<Sprite, Vector2>();

        /// <summary>The top of a character in this picture, in pixels from his feet: the crown follows his head from one step to the next.</summary>
        static Vector2 HeadOf(Sprite s)
        {
            if (Heads.TryGetValue(s, out var known)) return known;
            var r = s.rect;
            var head = new Vector2(0f, r.height - s.pivot.y);
            if (s.texture.isReadable)
            {
                var pixels = s.texture.GetPixels32();
                int w = (int)r.width, h = (int)r.height, row = s.texture.width, x0 = (int)r.x, y0 = (int)r.y, top = -1, left = w, right = -1;
                for (int y = h - 1; y >= 0 && (top < 0 || y > top - 6); y--)
                    for (int x = 0; x < w; x++)
                    {
                        if (pixels[(y0 + y) * row + x0 + x].a == 0) continue;
                        if (top < 0) top = y;
                        left = Mathf.Min(left, x);
                        right = Mathf.Max(right, x);
                    }
                if (top >= 0) head = new Vector2((left + right + 1) * 0.5f - s.pivot.x, top + 1 - s.pivot.y);
            }
            return Heads[s] = head;
        }

        void PlaceTitle()
        {
            bool won = _t >= _first, waits = !won && _t > _second + 0.45f;
            _wait.enabled = waits;
            if (waits) Set(_wait, Loc.T("result.and") + new string('.', 1 + (int)((_t - _second - 0.45f) / 0.22f) % 3));
            _winner.enabled = _names.enabled = won;
            _winner.transform.localScale = _names.transform.localScale = Vector3.one * (1f + 0.7f * Mathf.Clamp01(1f - (_t - _first) / 0.13f));
        }

        void PlacePapers()
        {
            float t = _t - _first;
            foreach (var p in _papers)
            {
                float y = p.y + p.speed * t;
                bool seen = t > 0f && y > -160f && y < Deck * Px;
                if (p.rect.gameObject.activeSelf != seen) p.rect.gameObject.SetActive(seen);
                if (!seen) continue;
                p.rect.anchoredPosition = new Vector2(Mathf.Round(p.x + 24f * Mathf.Sin(t * 3f + p.phase)), -Mathf.Round(y));
                p.rect.localScale = new Vector3(1f, (int)(t * 8f + p.phase) % 2 == 0 ? 1f : 0.5f, 1f);
            }
        }

        void PlaceBoard()
        {
            bool seen = _t >= _falls;
            if (_board.gameObject.activeSelf != seen) _board.gameObject.SetActive(seen);
            if (_footer != null && _footer.activeSelf != _t >= _lines) _footer.SetActive(_t >= _lines);
            if (!seen) return;
            _board.anchoredPosition = new Vector2(BoardX * Px, Mathf.LerpUnclamped(1080f, -8f * Px, MenuTrip.Land((_t - _falls) / 0.55f)));
            // the lines that move share one clock, set on the longest: a shorter one waits for it at its end
            float since = Mathf.Max(0f, _t - _xp), turn = _round > 0f ? Mathf.Repeat(since, _round) : 0f;
            // the very first time they are already there
            float clear = Mathf.Clamp01(Mathf.Min((_round - turn) / ScrollFade, since < _round ? 1f : turn / ScrollFade));
            foreach (var row in _rows)
            {
                float u = Mathf.SmoothStep(0f, 1f, (_t - row.starts) / 0.16f);
                row.group.alpha = u;
                row.rect.anchoredPosition = row.rest + new Vector2(Mathf.Round(56f * (1f - u)), 0);
                if (row.hidden <= 0f) continue;
                row.line.rectTransform.anchoredPosition = new Vector2(-Mathf.Round(Mathf.Clamp((turn - ScrollWait) * ScrollSpeed, 0f, row.hidden)), 0f);
                row.line.color = new Color(MenuKit.Brown.r, MenuKit.Brown.g, MenuKit.Brown.b, clear);
            }
            PlaceNews();
        }

        void PlaceNews()
        {
            float t = _t - _xp - 0.8f;
            if (_news == null || _messages.Count == 0 || t < 0f) return;
            Set(_news, _messages[(int)(t / NewsTime) % _messages.Count]);
            // a fade between two of them; alone, it stays
            float turn = t % NewsTime, clear = _messages.Count == 1 ? Mathf.Clamp01(t / ScrollFade) : Mathf.Clamp01(Mathf.Min(turn, NewsTime - turn) / ScrollFade);
            _news.color = new Color(NewsColor.r, NewsColor.g, NewsColor.b, clear);
        }

        static void Set(Text t, string s) { if (t.text != s) t.text = s; }
    }
}
