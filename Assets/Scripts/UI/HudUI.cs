using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// HUD of the game scene: player cards, phases, banners, floating texts, world labels,
    /// danger vignette, results screen (XP, titles, unlocks) and pause menu.
    /// </summary>
    public class HudUI : MonoBehaviour
    {
        static HudUI _i;

        Canvas _canvas;
        RectTransform _root, _cardsRoot, _worldRoot, _feedRoot;
        Text _phaseLabel, _phaseTimer, _banner, _hint, _big;
        Image _flash, _vignette;
        LobbyPanel _lobby;
        GameObject _lobbyBar;
        float _nextInfectionTick;
        bool _spotOn;
        // local game: whoever asks is shown for a moment (switching it on would darken everyone's screen)
        const float CouchSpot = 1.6f;
        PlayerState _spotWho;
        float _spotUntil;
        RectTransform _results, _pause;
        PromptBar _prompts;
        bool _paused;
        Couch.Seat _pausedBy; // local game: the player whose menu it is (null: everyone's)
        // labels of the pause menu that follow the game (lobby settings), refreshed while it is open
        readonly System.Collections.Generic.List<System.Action> _pauseRefresh = new System.Collections.Generic.List<System.Action>();

        class Card
        {
            public PlayerState p;
            public RectTransform rt;
            public Image bg, stripe, portrait, bomb, crown;
            public Text name, score;
            public Image[] hearts;
            public float shownScore, punch, heartPunch;
            public int lastScore = int.MinValue;
        }

        class Label { public Text t; public bool used; }
        class Floater { public Text t; public Vector2 world; public float life, max, scale; }
        class FeedLine { public Text t; public float until; }

        readonly List<Card> _cards = new List<Card>();
        readonly Dictionary<object, Label> _labels = new Dictionary<object, Label>();
        readonly List<Floater> _floaters = new List<Floater>();
        readonly List<FeedLine> _feed = new List<FeedLine>();

        float _bannerUntil, _bannerStart, _bannerScale = 1f;
        float _bigUntil, _bigStart;
        GamePhase _lastPhase = (GamePhase)255;
        int _lastCount = -1;
        GameManager _boundGm;

        static GameDatabase Db => GameDatabase.I;
        static GameConfig C => GameDatabase.Config;

        // ================================================================ Static API

        public static void FloatingText(Vector2 world, string text, Color color, float scale = 1f)
        {
            if (_i == null) return;
            var t = UI.Text(_i._worldRoot, text, 34, color, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(600, 60), true);
            _i._floaters.Add(new Floater { t = t, world = world, life = 1.2f, max = 1.2f, scale = scale });
        }

        public static void Banner(string text, Color color, float scale = 1f, float duration = 1.2f)
        {
            if (_i == null) return;
            _i._banner.text = text;
            _i._banner.color = color;
            _i._bannerStart = Time.unscaledTime;
            _i._bannerUntil = Time.unscaledTime + duration;
            _i._bannerScale = scale;
        }

        public static void Feed(string text, Color color)
        {
            if (_i == null) return;
            var t = UI.Text(_i._feedRoot, text, 26, color, TextAnchor.MiddleRight, new Vector2(1, 1), new Vector2(1, 1), Vector2.zero, new Vector2(900, 36), false);
            // one line each, since they are stacked: a long message is written smaller
            t.rectTransform.sizeDelta = new Vector2(1160, 36);
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 16;
            t.resizeTextMaxSize = 26;
            _i._feed.Insert(0, new FeedLine { t = t, until = Time.unscaledTime + 4.5f });
            while (_i._feed.Count > 6)
            {
                Destroy(_i._feed[_i._feed.Count - 1].t.gameObject);
                _i._feed.RemoveAt(_i._feed.Count - 1);
            }
        }

        public static void ScreenFlash(Color color)
        {
            if (_i == null) return;
            _i._flash.color = color;
        }

        public static void HeartPop(PlayerState p, int hearts)
        {
            if (_i == null) return;
            var c = _i._cards.FirstOrDefault(x => x.p == p);
            if (c != null) c.heartPunch = 1f;
        }

        /// <summary>Immediate mode label: call again every frame, hidden otherwise.</summary>
        public static void WorldLabel(object key, Vector2 world, string text, Color color, float size = 1f)
        {
            if (_i == null) return;
            if (!_i._labels.TryGetValue(key, out var l) || l.t == null)
            {
                l = new Label { t = UI.Text(_i._worldRoot, text, 30, color, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(700, 50), true) };
                _i._labels[key] = l;
            }
            l.used = true;
            l.t.gameObject.SetActive(true);
            l.t.text = text;
            l.t.color = color;
            l.t.rectTransform.localScale = Vector3.one * size;
            l.t.rectTransform.localPosition = _i.WorldToCanvas(world);
        }

        // ================================================================ Build phase

        void Awake()
        {
            _i = this;
            _canvas = UI.Canvas("HUD", 10);
            _canvas.transform.SetParent(transform, false);
            _root = (RectTransform)_canvas.transform;

            _worldRoot = UI.Stretch(_root, "world");
            _vignette = UI.Image(_root, "vignette", Db.vignette, new Color(1, 0, 0, 0), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _vignette.rectTransform.anchorMin = Vector2.zero;
            _vignette.rectTransform.anchorMax = Vector2.one;
            _vignette.rectTransform.sizeDelta = Vector2.zero;
            _vignette.preserveAspect = false;

            _cardsRoot = UI.Rect(_root, "cards", new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -12), new Vector2(1800, 110));
            _phaseLabel = UI.Text(_root, "", 30, UI.Paper, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -128), new Vector2(900, 40), true);
            _phaseTimer = UI.Text(_root, "", 44, UI.Accent, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -170), new Vector2(300, 50), true);
            _feedRoot = UI.Rect(_root, "feed", new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -190), new Vector2(900, 300));
            _banner = UI.Text(_root, "", 96, Color.white, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 160), new Vector2(1800, 140), true);
            _banner.GetComponent<Outline>().effectDistance = new Vector2(5, -5);
            _big = UI.Text(_root, "", 220, Color.white, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 40), new Vector2(800, 300), true);
            _big.GetComponent<Outline>().effectDistance = new Vector2(8, -8);
            // bottom line: the keys as icons, for the device in use; the hint text (messages) just above
            _hint = UI.Text(_root, "", 24, UI.Muted, TextAnchor.MiddleCenter, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 64), new Vector2(1800, 34), false);
            // lobby: the same dark strip as in the menu, behind the prompts
            var strip = UI.Image(_root, "bar", Db.white, new Color(MenuKit.Ink.r, MenuKit.Ink.g, MenuKit.Ink.b, 0.9f), Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(0, 66));
            strip.rectTransform.anchorMax = new Vector2(1, 0);
            _lobbyBar = strip.gameObject;
            _prompts = PromptBar.Create(_root, new Vector2(0.5f, 0), new Vector2(0, 13), Couch.Active ? 22 : 24, UI.Paper);
            _lobby = LobbyPanel.Create(_root, CopyJoinInfo);
            _flash = UI.Image(_root, "flash", Db.white, new Color(1, 1, 1, 0), Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            _flash.rectTransform.anchorMin = Vector2.zero;
            _flash.rectTransform.anchorMax = Vector2.one;
            _flash.preserveAspect = false;

            PlayerState.Added += OnPlayerAdded;
            PlayerState.Removed += OnPlayerRemoved;
            foreach (var p in PlayerState.ById.Values) OnPlayerAdded(p);
            AudioFx.Music(Db.sfx.music);
            StartCoroutine(WarmUpResults());
        }

        /// <summary>Text sizes of the results screen (size, bold), the only big texts not seen before the end of a game.</summary>
        static readonly (int size, bool bold)[] ResultsTextSizes =
        {
            (88, true), (56, true), (44, true), (40, true), (34, true), (30, true), (24, true),
            (28, false), (24, false), (20, false), (18, false),
        };

        const string WarmChars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789"
                                 + "ÀÂÇÉÈÊËÎÏÔÙÛÜàâçéèêëîïôùûü +-:!?.,'()/%×«»";

        /// <summary>
        /// The first results screen froze for an instant, the first time only: most likely the fonts drawing their
        /// letters at the results' big sizes. Ask for them now, one size per frame, while the map loads.
        /// </summary>
        IEnumerator WarmUpResults()
        {
            yield return null; // the canvas knows its scale after its first frame
            float scale = _canvas != null ? _canvas.scaleFactor : 1f;
            var normal = Db.font != null ? Db.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var bold = Db.fontBold != null ? Db.fontBold : normal;
            foreach (var (size, isBold) in ResultsTextSizes)
            {
                var font = isBold ? bold : normal;
                if (font != null && font.dynamic) font.RequestCharactersInTexture(WarmChars, Mathf.Max(1, Mathf.RoundToInt(size * scale)), FontStyle.Normal);
                yield return null;
            }
            if (Db.sfx.win != null) Db.sfx.win.LoadAudioData();
            if (Db.sfx.scoreDown != null) Db.sfx.scoreDown.LoadAudioData();
        }

        void OnDestroy()
        {
            PlayerState.Added -= OnPlayerAdded;
            PlayerState.Removed -= OnPlayerRemoved;
            if (_boundGm != null) _boundGm.ResultsReceived -= ShowResults;
            PlayerController.UiBlocksInput = false;
            if (_paused) { MenuFocus.OnlyFor(null); Couch.Freeze(false); }
            if (_i == this) _i = null;
        }

        void CopyJoinInfo()
        {
            var info = NetBootstrap.I != null ? NetBootstrap.I.JoinInfo : null;
            if (string.IsNullOrEmpty(info)) return;
            GUIUtility.systemCopyBuffer = info;
            Feed(Loc.T("hud.copied", info), UI.Accent);
        }

        Vector2 WorldToCanvas(Vector2 world)
        {
            var cam = CameraRig.Cam;
            if (cam == null) return Vector2.zero;
            Vector2 screen = cam.WorldToScreenPoint(world);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_worldRoot, screen, null, out var local);
            return local;
        }

        // ================================================================ Player cards

        void OnPlayerAdded(PlayerState p)
        {
            if (p == null || _cards.Any(c => c.p == p)) return;
            var c = new Card { p = p };
            c.rt = UI.Rect(_cardsRoot, "card", new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(210, 104));
            c.bg = UI.Panel(c.rt, "bg", UI.Ink, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(210, 104));
            c.stripe = UI.Panel(c.rt, "stripe", p.Color, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(10, 104));
            c.portrait = UI.Image(c.rt, "portrait", null, Color.white, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14, 6), new Vector2(64, 64));
            c.name = UI.Text(c.rt, "", 20, p.Color, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(84, -8), new Vector2(122, 26), true);
            c.name.horizontalOverflow = HorizontalWrapMode.Overflow;
            c.score = UI.Text(c.rt, "100", 40, UI.Paper, TextAnchor.MiddleLeft, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(84, 2), new Vector2(110, 44), true);
            c.hearts = new Image[C.startHearts];
            for (int i = 0; i < c.hearts.Length; i++)
                c.hearts[i] = UI.Image(c.rt, "heart", Db.heart, Color.white, new Vector2(0, 0), new Vector2(0, 0), new Vector2(86 + i * 26, 8), new Vector2(22, 20));
            c.bomb = UI.Image(c.rt, "bomb", Db.fx.bombOff != null && Db.fx.bombOff.IsValid ? Db.fx.bombOff.frames[0] : null, Color.white, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(6, 0), new Vector2(72, 80));
            c.crown = UI.Image(c.rt, "crown", Db.crown, Color.white, new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(46, -6), new Vector2(34, 24));
            c.shownScore = p.Score.Value;
            _cards.Add(c);
            LayoutCards();
        }

        void OnPlayerRemoved(PlayerState p)
        {
            var c = _cards.FirstOrDefault(x => x.p == p);
            if (c == null) return;
            Destroy(c.rt.gameObject);
            _cards.Remove(c);
            LayoutCards();
        }

        void LayoutCards()
        {
            var ordered = _cards.OrderBy(c => c.p != null ? c.p.Slot.Value : 99).ToList();
            float w = 222f;
            float x0 = -(ordered.Count - 1) * w * 0.5f;
            for (int i = 0; i < ordered.Count; i++) ordered[i].rt.anchoredPosition = new Vector2(x0 + i * w, 0);
        }

        void UpdateCards(bool hideHearts)
        {
            int best = _cards.Count > 0 ? _cards.Where(c => c.p != null).Select(c => c.p.Score.Value).DefaultIfEmpty(0).Max() : 0;
            bool anyBelow = _cards.Any(c => c.p != null && c.p.Score.Value < best);
            foreach (var c in _cards)
            {
                var p = c.p;
                if (p == null) continue;
                c.name.text = p.Name;
                c.name.color = p.Color;
                c.stripe.color = p.Color;
                c.portrait.sprite = SkinPalette.Portrait(p.Skin.Value, p.Variant.Value);
                c.portrait.color = Db.Variant(p.Variant.Value).tint;
                int score = p.Score.Value;
                if (c.lastScore != int.MinValue && score != c.lastScore) c.punch = 1f;
                c.lastScore = score;
                c.shownScore = Mathf.MoveTowards(c.shownScore, score, Time.unscaledDeltaTime * 40f);
                c.score.text = Mathf.RoundToInt(c.shownScore).ToString();
                c.score.color = score <= 20 ? Color.Lerp(UI.Paper, new Color(1f, 0.3f, 0.3f), Mathf.PingPong(Time.unscaledTime * 3f, 1f)) : UI.Paper;
                c.punch = Mathf.MoveTowards(c.punch, 0, Time.unscaledDeltaTime * 3f);
                c.score.rectTransform.localScale = Vector3.one * (1f + c.punch * 0.4f);
                c.heartPunch = Mathf.MoveTowards(c.heartPunch, 0, Time.unscaledDeltaTime * 3f);
                for (int i = 0; i < c.hearts.Length; i++)
                {
                    bool full = i < p.Hearts.Value;
                    c.hearts[i].enabled = !hideHearts;
                    c.hearts[i].color = full ? Color.white : new Color(0.25f, 0.2f, 0.3f, 0.8f);
                    c.hearts[i].rectTransform.localScale = Vector3.one * (1f + c.heartPunch * 0.5f);
                }
                bool owner = p.IsBombOwner;
                bool holder = p.IsHolder || owner;
                c.bomb.enabled = holder;
                c.bomb.color = owner ? new Color(1f, 1f, 1f, 0.45f + 0.55f * Mathf.PingPong(Time.unscaledTime * 3f, 1f)) : Color.white;
                if (holder) c.bomb.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(Time.unscaledTime * 12f) * 10f);
                c.crown.enabled = anyBelow && score == best;
                c.bg.color = p.IsYou ? new Color(0.16f, 0.12f, 0.2f, 0.95f) : UI.Ink;
            }
        }

        // ================================================================ Loop

        void Update()
        {
            var gm = GameManager.Instance;
            if (gm != _boundGm)
            {
                if (_boundGm != null) _boundGm.ResultsReceived -= ShowResults;
                _boundGm = gm;
                if (gm != null) gm.ResultsReceived += ShowResults;
            }
            var phase = gm != null ? gm.Phase.Value : GamePhase.Lobby;
            if (phase != _lastPhase) OnPhaseChanged(_lastPhase, phase);

            foreach (var l in _labels.Values) l.used = false;

            // spotlight: Tab / Select toggles the effect (one press turns it on, another turns it off)
            bool spotPhase = phase == GamePhase.Playing || phase == GamePhase.Lobby || phase == GamePhase.Countdown;
            if (!PlayerController.UiBlocksInput)
                foreach (var p in PlayerState.Simulated)
                {
                    if (p == null || !p.IsHere || p.Controller.Input == null || !p.Controller.Input.Spotlight.WasPressedThisFrame()) continue;
                    _spotWho = p;
                    _spotOn = !_spotOn;
                    _spotUntil = Time.unscaledTime + CouchSpot;
                }
            if (_spotWho == null) _spotOn = false;
            bool spot = Couch.Active ? Time.unscaledTime < _spotUntil && _spotWho != null : _spotOn;
            Spotlight.Tick(spot && spotPhase, _spotWho);

            UpdateCards(phase == GamePhase.Lobby);
            UpdatePhaseTexts(gm, phase);
            UpdateWorld(phase);
            UpdateTransient();
            UpdatePause();

            foreach (var l in _labels.Values)
                if (!l.used && l.t != null && l.t.gameObject.activeSelf) l.t.gameObject.SetActive(false);
        }

        void OnPhaseChanged(GamePhase from, GamePhase to)
        {
            _lastPhase = to;
            _lastCount = -1;
            LayoutCards(); // a player gets his place just after he appears
            if (to == GamePhase.Playing && from == GamePhase.Countdown)
            {
                ShowBig(Loc.T("hud.go"), new Color(1f, 0.85f, 0.3f));
                AudioFx.Play(Db.sfx.go, 1f, 0f);
                CameraRig.Punch(0.6f);
            }
            if (to == GamePhase.Explosion) Banner(Loc.T("hud.boom"), new Color(1f, 0.55f, 0.2f), 1.6f, 1.6f);
            if (to == GamePhase.Place) Banner(Loc.T("hud.place"), new Color(0.6f, 0.9f, 1f), 1.1f, 0.9f);
            if (to != GamePhase.Results && _results != null) { Destroy(_results.gameObject); _results = null; }
            if (to == GamePhase.Lobby) Banner(Loc.T("hud.lobby"), UI.Paper, 1f, 0.8f);
        }

        void ShowBig(string text, Color color)
        {
            _big.text = text;
            _big.color = color;
            _bigStart = Time.unscaledTime;
            _bigUntil = Time.unscaledTime + 0.8f;
        }

        void UpdatePhaseTexts(GameManager gm, GamePhase phase)
        {
            string label = "", timer = "", hint = "";
            PromptBar.Prompt[] prompts = null;
            bool host = NetBootstrap.I != null && NetBootstrap.I.Net.IsServer;
            int remaining = gm != null ? Mathf.CeilToInt((float)gm.PhaseRemaining) : 0;
            switch (phase)
            {
                case GamePhase.Lobby:
                    prompts = LobbyPrompts(host);
                    break;
                case GamePhase.Countdown:
                    label = Loc.T("hud.ready");
                    if (remaining != _lastCount && remaining > 0)
                    {
                        _lastCount = remaining;
                        ShowBig(remaining.ToString(), Color.white);
                        AudioFx.Play(Db.sfx.countdown, 0.9f, 0f);
                    }
                    prompts = PlayPrompts();
                    break;
                case GamePhase.Playing:
                    label = gm != null ? Loc.T("hud.round", gm.Round.Value) : "";
                    prompts = PlayPrompts();
                    if (gm != null && gm.IsInfection)
                    {
                        int survivors = gm.SurvivorCount;
                        label = Loc.T("hud.infection", gm.Round.Value, Loc.N("hud.survivors", survivors));
                        float rem = (float)gm.InfectionRemaining;
                        if (!float.IsInfinity(rem))
                        {
                            timer = Mathf.CeilToInt(rem).ToString();
                            _phaseTimer.color = rem < 5f ? Color.Lerp(UI.Accent, Color.red, Mathf.PingPong(Time.unscaledTime * 6, 1)) : UI.Accent;
                            // common ticking, more and more urgent
                            if (Time.unscaledTime >= _nextInfectionTick)
                            {
                                _nextInfectionTick = Time.unscaledTime + Mathf.Clamp(rem / 12f, 0.09f, 0.9f);
                                var me = PlayerState.Local;
                                AudioFx.Play(rem < C.finalPhaseThreshold ? Db.sfx.tickHot : Db.sfx.tick, Couch.Active || me != null && me.Infected.Value ? 1f : 0.55f, 0.02f);
                            }
                            AudioFx.MusicPitch(rem < C.finalPhaseThreshold ? 1.12f : 1f);
                        }
                        var meInf = PlayerState.Local;
                        hint = Couch.Active ? "<color=#ff8050>" + Loc.T("hud.bombs") + "</color>   <color=#80ff90>" + Loc.T("hud.survivorsAll") + "</color>"
                            : meInf != null && meInf.Infected.Value ? "<color=#ff8050>" + Loc.T("hud.youBomb") + "</color>" : "<color=#80ff90>" + Loc.T("hud.youSurvivor") + "</color>";
                    }
                    break;
                case GamePhase.Explosion:
                    label = Loc.T("hud.boom");
                    break;
                case GamePhase.Pick:
                    label = Loc.T("hud.pick");
                    timer = remaining.ToString();
                    prompts = new[] { new PromptBar.Prompt("mouse_left", "pad_stick_l pad_a", Loc.T("hud.pick.prompt")) };
                    break;
                case GamePhase.Place:
                    label = Loc.T("hud.place");
                    timer = remaining.ToString();
                    prompts = new[]
                    {
                        new PromptBar.Prompt("mouse_left", "pad_a", Loc.T("hud.place.prompt")),
                        InputBindings.Prompt("rotate", Loc.T("hud.rotate")),
                        new PromptBar.Prompt("", "", Loc.T("hud.place.hint")),
                    };
                    break;
            }
            _phaseLabel.text = label;
            _phaseTimer.text = timer;
            if (phase == GamePhase.Pick || phase == GamePhase.Place)
                _phaseTimer.color = remaining <= 5 ? Color.Lerp(UI.Accent, Color.red, Mathf.PingPong(Time.unscaledTime * 4, 1)) : UI.Accent;
            _hint.text = hint;
            _prompts.Shown = Couch.Active ? Couch.Icons : PromptBar.Icons.InUse;
            if (prompts != null) _prompts.Show(prompts);
            else _prompts.Clear();

            bool lobby = phase == GamePhase.Lobby;
            _lobby.Show(lobby);
            if (_lobbyBar.activeSelf != lobby) _lobbyBar.SetActive(lobby);
            // scores mean nothing yet, and the panels take their place: the names are above the heads
            if (_cardsRoot.gameObject.activeSelf == lobby) _cardsRoot.gameObject.SetActive(!lobby);
            _feedRoot.anchoredPosition = lobby ? new Vector2(-24 - _lobby.RightWidth, -264) : new Vector2(-24, -190);
        }

        /// <summary>Icon of the player's key for an action on keyboard / mouse (Options > Touches).</summary>
        static string KeyIcon(string id) => InputBindings.Icon(InputBindings.Current(InputBindings.Find(id), InputBindings.Device.Keyboard));

        /// <summary>Lobby: starting and bots (host), character and outfit (fixed keys), then a taunt to try.</summary>
        static PromptBar.Prompt[] LobbyPrompts(bool host)
        {
            var list = new System.Collections.Generic.List<PromptBar.Prompt>();
            if (host)
            {
                list.Add(new PromptBar.Prompt("key_enter", "pad_start", "<color=#ffb050>" + Loc.T("lobby.start") + "</color>"));
                if (Couch.Active) list.Add(new PromptBar.Prompt("key_esc", "pad_select", Loc.T("couch.settings")));
                else
                {
                    list.Add(new PromptBar.Prompt("#+ #-", "", Loc.T("lobby.bots"))); // keyboard only; with a gamepad, in the pause menu
                    list.Add(new PromptBar.Prompt("", "pad_select", Loc.T("lobby.settings")));
                }
            }
            else list.Add(new PromptBar.Prompt("", "", Loc.T("hud.waiting")));
            list.Add(new PromptBar.Prompt(InputBindings.Icon("<Keyboard>/c"), "pad_lb", Loc.T("hud.character")));
            list.Add(new PromptBar.Prompt(InputBindings.Icon("<Keyboard>/v"), "pad_lt", Loc.T("pirate.outfit")));
            list.Add(InputBindings.Prompt("taunt", Loc.T("action.taunt")));
            return list.ToArray();
        }

        /// <summary>Countdown and rounds: the moves, with the player's keys.</summary>
        static PromptBar.Prompt[] PlayPrompts() => Couch.Active && Couch.Icons == PromptBar.Icons.Both ? new[]
        {
            // twice the icons: only the main moves fit
            new PromptBar.Prompt($"{KeyIcon("up")} {KeyIcon("left")} {KeyIcon("down")} {KeyIcon("right")}", "pad_stick_l", Loc.T("hud.move")),
            InputBindings.Prompt("jump", Loc.T("action.jump")),
            InputBindings.Prompt("dash", Loc.T("action.dash")),
            InputBindings.Prompt("throw", Loc.T("couch.throw")),
            InputBindings.Prompt("punch", Loc.T("action.punch")),
        } : new[]
        {
            new PromptBar.Prompt($"{KeyIcon("up")} {KeyIcon("left")} {KeyIcon("down")} {KeyIcon("right")}", "pad_stick_l", Loc.T("hud.move")),
            InputBindings.Prompt("jump", Loc.T("action.jump")),
            InputBindings.Prompt("dash", Loc.T("action.dash")),
            InputBindings.Prompt("throw", Loc.T("action.throw")),
            InputBindings.Prompt("punch", Loc.T("action.punch")),
            InputBindings.Prompt("spotlight", Loc.T("action.spotlight")),
            InputBindings.Prompt("dance", Loc.T("action.dance")),
        };

        void UpdateWorld(GamePhase phase)
        {
            bool build = phase == GamePhase.Pick || phase == GamePhase.Place;
            // name labels
            if (!build)
            {
                foreach (var p in PlayerState.ById.Values)
                {
                    if (p == null || !p.IsSpawned) continue;
                    float head = p.Visual != null && p.Visual.body != null && p.Visual.body.sprite != null ? p.Visual.body.sprite.bounds.max.y : 1f;
                    var seat = Couch.Active ? Couch.SeatOf(p) : null;
                    string shown = p.IsYou ? Loc.T("hud.you") : seat != null && !seat.Ready ? Loc.T("couch.join") : p.Name;
                    WorldLabel(("name", p.PlayerId), (Vector2)p.transform.position + new Vector2(0, head + 0.75f), shown, p.Color, p.IsHere ? 0.6f : 0.55f);
                }
            }

            // big map: an off-screen bomb is marked on the edge
            var bombOff = Bomb.Instance;
            var cam = CameraRig.Cam;
            if (CameraRig.IsFollowing && cam != null && bombOff != null && (phase == GamePhase.Playing || phase == GamePhase.Lobby)
                && bombOff.State.Value != BombState.Hidden)
            {
                Vector3 vp = cam.WorldToViewportPoint(bombOff.VisualPosition);
                if (vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f)
                {
                    float x = Mathf.Clamp(vp.x, 0.06f, 0.94f), y = Mathf.Clamp(vp.y, 0.08f, 0.9f);
                    string arrow = vp.x < 0f ? "< " : vp.x > 1f ? "" : vp.y > 1f ? "^ " : "v ";
                    string tail = vp.x > 1f ? " >" : "";
                    string who = bombOff.State.Value == BombState.Held && PlayerState.ById.TryGetValue(bombOff.Holder.Value, out var bh) && bh != null ? $" ({(bh.IsYou ? Loc.T("hud.you") : bh.Name)})" : "";
                    Vector2 w = cam.ViewportToWorldPoint(new Vector3(x, y, 10f));
                    float pulse = 1f + 0.12f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6f));
                    WorldLabel("bomb-offscreen", w, arrow + Loc.T("hud.bomb") + who + tail, new Color(1f, 0.55f, 0.3f), 0.7f * pulse);
                }
            }

            // countdown above the bomb in overtime + holder vignette
            var bomb = Bomb.Instance;
            float vig = 0f;
            if (bomb != null && bomb.Armed.Value && phase == GamePhase.Playing)
            {
                float rem = (float)bomb.Remaining;
                if (bomb.InOvertime)
                {
                    float pulse = 1f + 0.15f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 8f));
                    WorldLabel("bomb-count", bomb.VisualPosition + new Vector2(0, 0.9f), Mathf.CeilToInt(rem).ToString(), Color.Lerp(new Color(1f, 0.85f, 0.3f), Color.red, 1f - rem / C.finalPhaseThreshold), 1.6f * pulse);
                }
                var local = PlayerState.Local;
                // a red screen is a message to one player: not on a shared screen
                if (local != null && local.IsHolder && !Couch.Active)
                {
                    float danger = 1f - Mathf.Clamp01(rem / 15f);
                    vig = 0.25f + 0.45f * danger * Mathf.Abs(Mathf.Sin(Time.unscaledTime * Mathf.Lerp(2f, 9f, danger)));
                }
            }
            // Infection mode: vignette for the bombs
            if (GameManager.Instance != null && GameManager.Instance.IsInfection && phase == GamePhase.Playing)
            {
                var me = PlayerState.Local;
                float rem = (float)GameManager.Instance.InfectionRemaining;
                if (me != null && me.Infected.Value && !Couch.Active && !float.IsInfinity(rem))
                {
                    float danger = 1f - Mathf.Clamp01(rem / 15f);
                    vig = 0.2f + 0.45f * danger * Mathf.Abs(Mathf.Sin(Time.unscaledTime * Mathf.Lerp(2f, 9f, danger)));
                }
            }
            var vc = _vignette.color;
            vc.a = Mathf.Lerp(vc.a, vig, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
            _vignette.color = new Color(0.85f, 0.1f, 0.05f, vc.a);
        }

        void UpdateTransient()
        {
            float now = Time.unscaledTime;
            // banner
            float bt = (now - _bannerStart);
            bool bannerOn = now < _bannerUntil + 0.25f;
            _banner.gameObject.SetActive(bannerOn);
            if (bannerOn)
            {
                float appear = Mathf.Clamp01(bt / 0.15f);
                float fade = Mathf.Clamp01((_bannerUntil + 0.25f - now) / 0.25f);
                float s = _bannerScale * (appear < 1f ? Mathf.Lerp(1.8f, 1f, appear) : 1f);
                _banner.rectTransform.localScale = Vector3.one * s;
                var c = _banner.color; c.a = fade; _banner.color = c;
            }
            // big text (countdown)
            bool bigOn = now < _bigUntil;
            _big.gameObject.SetActive(bigOn);
            if (bigOn)
            {
                float t = (now - _bigStart) / 0.8f;
                _big.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.6f, 0.9f, Mathf.Sqrt(t));
                var c = _big.color; c.a = 1f - t * t; _big.color = c;
            }
            // full screen flash
            var fc = _flash.color;
            fc.a = Mathf.MoveTowards(fc.a, 0, Time.unscaledDeltaTime * 3f);
            _flash.color = fc;
            // floating texts
            for (int i = _floaters.Count - 1; i >= 0; i--)
            {
                var f = _floaters[i];
                f.life -= Time.unscaledDeltaTime;
                if (f.life <= 0 || f.t == null) { if (f.t) Destroy(f.t.gameObject); _floaters.RemoveAt(i); continue; }
                float k = 1f - f.life / f.max;
                f.t.rectTransform.localPosition = WorldToCanvas(f.world + Vector2.up * (k * 1.2f));
                float pop = k < 0.12f ? Mathf.Lerp(0.3f, 1.3f, k / 0.12f) : Mathf.Lerp(1.3f, 1f, Mathf.Clamp01((k - 0.12f) * 5f));
                f.t.rectTransform.localScale = Vector3.one * f.scale * pop;
                var c = f.t.color; c.a = Mathf.Clamp01(f.life / 0.4f); f.t.color = c;
            }
            // news feed
            for (int i = 0; i < _feed.Count; i++)
            {
                var l = _feed[i];
                if (l.t == null) continue;
                l.t.rectTransform.anchoredPosition = Vector2.Lerp(l.t.rectTransform.anchoredPosition, new Vector2(0, -i * 38), 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
                var c = l.t.color; c.a = Mathf.Clamp01(l.until - now); l.t.color = c;
            }
            for (int i = _feed.Count - 1; i >= 0; i--)
                if (now > _feed[i].until) { if (_feed[i].t) Destroy(_feed[i].t.gameObject); _feed.RemoveAt(i); }
        }

        // ================================================================ Pause

        void UpdatePause()
        {
            // a window over the pause (Options, Touches) takes Escape / Select for itself
            bool overPause = _paused && _pause != null && (MenuFocus.HandledThisFrame || !MenuFocus.IsTop(_pause));
            PlayerState asking = null;
            foreach (var p in PlayerState.Simulated)
                if (p != null && p.IsHere && p.Controller.Input != null && p.Controller.Input.Pause.WasPressedThisFrame()) asking = p;
            if (Couch.Active) UpdateCouchPause(asking, overPause);
            else if (asking != null && !overPause) SetPaused(!_paused);
            PlayerController.UiBlocksInput = _paused;
            if (_pause != null) foreach (var r in _pauseRefresh) r();
        }

        /// <summary>Local game: the menu belongs to the player who opened it, the game really stops, and it stops by itself when a gamepad is unplugged.</summary>
        void UpdateCouchPause(PlayerState asking, bool overPause)
        {
            var phase = GameManager.Instance != null ? GameManager.Instance.Phase.Value : GamePhase.Lobby;
            bool lost = Couch.Missing != null && phase != GamePhase.Lobby;
            var seat = Couch.SeatOf(asking);
            // Escape always works, even if nobody plays on the keyboard
            var k = UnityEngine.InputSystem.Keyboard.current;
            bool escape = k != null && k.escapeKey.wasPressedThisFrame && !Couch.KeyboardTaken;
            if (_paused && _pausedBy != null && !_pausedBy.Ready) { _pausedBy = null; MenuFocus.OnlyFor(null); } // his gamepad is gone: the menu is everyone's
            if (!_paused)
            {
                if (seat != null || escape || lost) { _pausedBy = lost ? null : seat; SetPaused(true); }
            }
            else if (!overPause && (escape || (seat != null && (_pausedBy == null || seat == _pausedBy)))) SetPaused(false);
            // nothing to stop in the lobby, and the map can change there
            Couch.Freeze(_paused && phase != GamePhase.Lobby && phase != GamePhase.Results);
        }

        void SetPaused(bool paused)
        {
            // nobody plays without his gamepad
            if (!paused && Couch.Missing != null && GameManager.Instance != null && GameManager.Instance.Phase.Value != GamePhase.Lobby) return;
            _paused = paused;
            if (Couch.Active) MenuFocus.OnlyFor(paused && _pausedBy != null ? _pausedBy.device : null);
            if (_pause != null) { Destroy(_pause.gameObject); _pause = null; }
            if (!paused) return;
            _pause = UI.Stretch(_root, "pause");
            UI.Image(_pause, "dim", Db.white, new Color(0, 0, 0, 0.6f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4000, 3000));
            _pauseRefresh.Clear();
            var gm = GameManager.Instance;
            bool lobby = gm != null && gm.Phase.Value == GamePhase.Lobby;
            bool host = NetBootstrap.I != null && NetBootstrap.I.Net.IsServer;
            bool hasCode = lobby && NetBootstrap.I != null && !string.IsNullOrEmpty(NetBootstrap.I.JoinInfo);

            const float width = 620f, rowWidth = 420f, rowStep = 84f;
            var seat = lobby ? _pausedBy : null; // local game, in the lobby: his own device and seat
            int rowCount = 3 + (lobby && host ? 4 : 0) + (hasCode ? 1 : 0) + (seat != null ? seat.index > 0 ? 2 : 1 : 0);
            bool warning = Couch.Active && !lobby;
            float height = 136f + rowStep * rowCount + (warning ? 116f : 0f), x = (width - rowWidth) * 0.5f, y = 116f + (warning ? 116f : 0f);
            var page = MenuStage.Create(_pause, "page", true);
            var panel = MenuKit.Frame(page, "panel", (MenuStage.Width - width) * 0.5f, (MenuStage.Height - height) * 0.5f, width, height);
            string title = seat != null && seat.Player != null ? seat.Player.Name : Loc.T("pause.title");
            var titleText = MenuKit.Label(panel, title, 60, MenuKit.Ink, TextAnchor.MiddleCenter, 30, 24, width - 60, 76);
            titleText.verticalOverflow = VerticalWrapMode.Truncate;
            titleText.resizeTextForBestFit = true;
            titleText.resizeTextMinSize = 30;
            titleText.resizeTextMaxSize = 60;
            Button Row(string label, System.Action onClick, bool primary = false)
            {
                var b = MenuKit.Plank(panel, label, onClick, x, y, rowWidth, 64, 30, primary);
                y += rowStep;
                return b;
            }
            var resume = Row(Loc.T("pause.resume"), () => SetPaused(false), true);
            if (warning)
            {
                var state = MenuKit.Label(panel, "", 28, MenuKit.Brown, TextAnchor.MiddleCenter, 40, 104, width - 80, 104, false);
                _pauseRefresh.Add(() =>
                {
                    var missing = Couch.Missing;
                    resume.interactable = missing == null;
                    state.text = missing != null
                        ? Loc.T("couch.lost", missing.Player != null ? missing.Player.Name : Loc.T("couch.someone"))
                        : Loc.T("couch.paused");
                });
            }
            if (seat != null)
            {
                Row(Loc.T("couch.change"), () => { Couch.Release(seat); SetPaused(false); });
                if (seat.index > 0) Row(Loc.T("couch.leave"), () => { SetPaused(false); Couch.Leave(seat); });
            }

            // lobby: the settings of the buttons on screen, reachable with a gamepad (the stick moves the pirate there)
            if (lobby && host)
            {
                Row(Loc.T("pause.map", NetBootstrap.Maps[NetBootstrap.CurrentMap].Name), () =>
                {
                    page.gameObject.SetActive(false);
                    OpenMaps(() => { if (page != null) page.gameObject.SetActive(true); });
                });
                var mode = Row("", () => GameManager.Instance?.ServerCycleMode());
                var modeText = mode.GetComponentInChildren<Text>();
                _pauseRefresh.Add(() => { if (GameManager.Instance != null) modeText.text = Loc.T("pause.mode", GameManager.ModeName(GameManager.Instance.Mode.Value)); });

                var less = MenuKit.Plank(panel, "- Bot", () => GameManager.Instance?.ServerRemoveBot(), x, y, 204, 64, 30);
                MenuKit.Plank(panel, "+ Bot", () => GameManager.Instance?.ServerAddBot(), x + rowWidth - 204, y, 204, 64, 30);
                y += rowStep;
                _pauseRefresh.Add(() => less.interactable = GameManager.Instance != null && GameManager.Instance.BotCount > 0);

                var level = Row("", () => GameManager.Instance?.ServerCycleBotLevel());
                var levelText = level.GetComponentInChildren<Text>();
                _pauseRefresh.Add(() =>
                {
                    if (GameManager.Instance == null) return;
                    levelText.text = Loc.T("pause.bots", BotBrain.LevelName(GameManager.Instance.BotLevel.Value));
                });
            }
            if (hasCode) Row(Loc.T("pause.copy"), CopyJoinInfo);

            Row(Loc.T("options.title"), () =>
            {
                // one window at a time: the pause comes back when the options close
                page.gameObject.SetActive(false);
                OptionsPanel.Open(_pause, () => { if (page != null) page.gameObject.SetActive(true); });
            });
            Row(Couch.Active ? Loc.T("couch.quit") : Loc.T("pause.leave"), () => NetBootstrap.I.Leave());
            foreach (var r in _pauseRefresh) r();
            // B resumes (Escape already toggles the pause)
            MenuFocus.Push(_pause, () => SetPaused(false), resume, escapeCloses: false);
        }

        /// <summary>Host, from the pause menu (gamepad): the maps, one press away.</summary>
        void OpenMaps(System.Action onClose)
        {
            const float width = 1010f, height = 470f;
            var root = UI.Stretch(_pause, "maps");
            var panel = MenuKit.Frame(MenuStage.Create(root, "page", true), "panel", (MenuStage.Width - width) * 0.5f, (MenuStage.Height - height) * 0.5f, width, height);
            MenuKit.Label(panel, Loc.T("pause.maps"), 52, MenuKit.Ink, TextAnchor.MiddleCenter, 0, 24, width, 66);
            var cards = new List<MenuKit.Card>();
            LobbyPanel.MapCards(panel, cards, 48, 108, width - 96, 30);
            void Close()
            {
                if (root == null) return;
                MenuFocus.Pop(root);
                Destroy(root.gameObject);
                onClose();
            }
            for (int i = 0; i < cards.Count; i++)
            {
                cards[i].SetOn(i == NetBootstrap.CurrentMap);
                // the room moves: the pause has no reason to stay
                if (i != NetBootstrap.CurrentMap) cards[i].button.onClick.AddListener(() => SetPaused(false));
            }
            MenuKit.Plank(panel, Loc.T("ui.back"), Close, (width - 320) * 0.5f, 374, 320, 64, 30, true);
            MenuFocus.Push(root, Close, cards[NetBootstrap.CurrentMap].button);
        }

        // ================================================================ Results

        void ShowResults(ResultEntry[] results)
        {
            if (_results != null) Destroy(_results.gameObject);
            _results = UI.Stretch(_root, "results");
            UI.Image(_results, "dim", Db.white, new Color(0.03f, 0.02f, 0.05f, 0.82f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4000, 3000));

            var winners = results.Where(r => r.rank == 1).ToList();
            var local = PlayerState.Local;
            // on a shared screen, somebody here has always won: say who
            bool localWon = !Couch.Active && local != null && winners.Any(w => w.clientId == local.PlayerId);
            bool party = localWon || (Couch.Active && winners.Any(w => PlayerState.ById.TryGetValue(w.clientId, out var h) && !h.IsBot));
            string title;
            Color titleColor = UI.Accent;
            if (winners.Count == 1 && PlayerState.ById.TryGetValue(winners[0].clientId, out var wp))
            {
                title = localWon ? Loc.T("result.win") : Loc.T("result.winOf", wp.Name.ToUpperInvariant());
                titleColor = wp.Color;
            }
            else title = localWon ? Loc.T("result.tieFirst") : Loc.T("result.tie");
            var t = UI.Text(_results, title, 88, titleColor, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -60), new Vector2(1800, 120), true);
            t.GetComponent<Outline>().effectDistance = new Vector2(5, -5);
            AudioFx.Play(party ? Db.sfx.win : Db.sfx.scoreDown, 1f, 0f);
            if (party) { CameraRig.Punch(1f); for (int i = 0; i < 4; i++) Fx.Burst(CameraRig.Cam.transform.position + new Vector3(Random.Range(-8f, 8f), Random.Range(-3f, 4f)), Color.HSVToRGB(Random.value, 0.6f, 1f), 20, 9f); }

            // ranking
            for (int i = 0; i < results.Length; i++)
            {
                var r = results[i];
                PlayerState.ById.TryGetValue(r.clientId, out var p);
                float y = -200 - i * 84;
                var row = UI.Panel(_results, "row", p != null && p.IsYou ? new Color(0.2f, 0.15f, 0.25f, 0.95f) : UI.Ink, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-260, y), new Vector2(1000, 76)).transform;
                Color medal = r.rank == 1 ? new Color(1f, 0.82f, 0.3f) : r.rank == 2 ? new Color(0.8f, 0.85f, 0.9f) : r.rank == 3 ? new Color(0.85f, 0.55f, 0.3f) : UI.Muted;
                UI.Text(row, "#" + r.rank, 40, medal, TextAnchor.MiddleCenter, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(10, 0), new Vector2(80, 70), true);
                if (p != null) UI.Image(row, "portrait", SkinPalette.Portrait(p.Skin.Value, p.Variant.Value), Db.Variant(p.Variant.Value).tint, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(96, 0), new Vector2(64, 64));
                UI.Text(row, p != null ? p.Name : "?", 30, p != null ? p.Color : Color.white, TextAnchor.MiddleLeft, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(176, 12), new Vector2(360, 40), true);
                var awards = new List<string>();
                for (int a = 0; a < 6; a++) if ((r.awards & (1 << a)) != 0) awards.Add(GameManager.AwardName((Award)a));
                string stats = Loc.T("result.stats", r.passes, r.throwHits, r.trapKills, r.bombDeaths);
                var line = UI.Text(row, stats + (awards.Count > 0 ? "   <color=#ffcc55>★ " + string.Join(" ★ ", awards) + "</color>" : ""), 23, UI.Muted, TextAnchor.MiddleLeft, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(176, -20), new Vector2(690, 32), false);
                // as big as the titles leave room for: the Steam Deck's screen is small
                line.verticalOverflow = VerticalWrapMode.Truncate;
                line.resizeTextForBestFit = true;
                line.resizeTextMinSize = 12;
                line.resizeTextMaxSize = 23;
                UI.Text(row, r.score.ToString(), 44, UI.Paper, TextAnchor.MiddleRight, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(140, 70), true);
            }

            // local progression
            var mine = results.FirstOrDefault(r => local != null && r.clientId == local.PlayerId);
            if (local != null && results.Any(r => r.clientId == local.PlayerId))
            {
                var rewards = new ScoreRules.XpRewards(C.xpParticipation, C.xpWin, C.xpPerPass, C.xpPerTrapKill, C.xpPerAward);
                int awardsCount = ScoreRules.TitleCount(mine.awards);
                int xp = ScoreRules.XpForGame(mine.rank, mine.passes, mine.trapKills, awardsCount, rewards);
                float before = Profile.LevelProgress(Profile.Data.xp);
                var d = Profile.Data;
                d.gamesPlayed++;
                if (mine.rank == 1) d.wins++;
                var res = Profile.AddXp(xp);
                int here = 1;
                foreach (var other in PlayerState.ById.Values) if (other != null && other.IsGuest) here++;
                Achievements.GameEnded(mine.rank == 1, NetBootstrap.CurrentMap, results.Length, here);
                var panel = UI.Panel(_results, "xp", UI.Ink, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(560, -200), new Vector2(440, 400)).transform;
                // local game: only player 1 has a profile here
                UI.Text(panel, Couch.Active ? Loc.T("couch.xp", local.Name, xp) : $"+{xp} XP", Couch.Active ? 30 : 56, new Color(0.6f, 1f, 0.5f), TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -20), new Vector2(420, 70), true);
                var lvl = UI.Text(panel, Loc.T("ui.level", res.oldLevel), 34, UI.Paper, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -100), new Vector2(420, 50), true);
                UI.Panel(panel, "bar-bg", new Color(0.25f, 0.22f, 0.3f), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -160), new Vector2(380, 26));
                var fill = UI.Panel(panel, "bar", new Color(0.6f, 1f, 0.5f), new Vector2(0.5f, 1), new Vector2(0, 1), new Vector2(-190, -160), new Vector2(380 * before, 26));
                var anim = panel.gameObject.AddComponent<XpBarAnimator>();
                anim.Init(fill.rectTransform, lvl, before, res, 380f);
                float uy = -210;
                foreach (var u in res.unlocks)
                {
                    UI.Text(panel, Loc.T("result.unlocked", u), 24, new Color(1f, 0.82f, 0.3f), TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, uy), new Vector2(420, 34), true);
                    uy -= 36;
                }
                if (awardsCount > 0)
                {
                    for (int a = 0; a < 6; a++)
                        if ((mine.awards & (1 << a)) != 0)
                        {
                            UI.Text(panel, Loc.T("result.award", GameManager.AwardName((Award)a), GameManager.AwardDescription((Award)a)), 20, UI.Accent, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, uy), new Vector2(420, 30), false);
                            uy -= 30;
                        }
                }
            }

            bool host = NetBootstrap.I != null && NetBootstrap.I.Net.IsServer;
            var footer = PromptBar.Create(_results, new Vector2(0.5f, 0), new Vector2(0, 70), 28);
            if (Couch.Active) footer.Shown = Couch.Icons;
            if (host) footer.Show(new PromptBar.Prompt("key_enter", "pad_start", "<color=#ffb050>" + Loc.T("result.rematch") + "</color>"), new PromptBar.Prompt("key_esc", "pad_select", Loc.T("result.menu")));
            else footer.Show(new PromptBar.Prompt("", "", Loc.T("result.waiting")), new PromptBar.Prompt("key_esc", "pad_select", Loc.T("result.menu")));
        }
    }
}