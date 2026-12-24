using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// HUD of the game scene: players, phases, banners, floating texts, world labels,
    /// danger vignette, results screen (XP, titles, unlocks) and pause menu.
    /// </summary>
    public class HudUI : MonoBehaviour
    {
        static HudUI _i;

        Canvas _canvas;
        RectTransform _root, _medalsRoot, _worldRoot, _feedRoot;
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

        class Label { public Text t; public bool used; }
        class Floater { public Text t; public Vector2 world; public float life, max, scale; }
        class FeedLine { public Text t; public float until; }

        readonly List<PlayerMedal> _medals = new List<PlayerMedal>();
        readonly Dictionary<object, Label> _labels = new Dictionary<object, Label>();
        readonly List<Floater> _floaters = new List<Floater>();
        readonly List<FeedLine> _feed = new List<FeedLine>();

        // the players at the top of the screen, then the round and the timer
        const float MedalsTop = 6f, UnderMedals = MedalsTop + PlayerMedal.Height + 4f;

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
            _i._medals.FirstOrDefault(m => m.p == p)?.HeartPop();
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

            _medalsRoot = UI.Rect(_root, "medals", new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -MedalsTop), new Vector2(1800, PlayerMedal.Height));
            _phaseLabel = UI.Text(_root, "", 30, UI.Paper, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -UnderMedals), new Vector2(900, 40), true);
            _phaseTimer = UI.Text(_root, "", 44, UI.Accent, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -UnderMedals - 42), new Vector2(300, 50), true);
            _feedRoot = UI.Rect(_root, "feed", new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -UnderMedals), new Vector2(900, 300));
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
            AudioFx.Music(Db.sfx.MusicOf(NetBootstrap.Maps[NetBootstrap.CurrentMap].scene));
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

        // ================================================================ Players

        void OnPlayerAdded(PlayerState p)
        {
            if (p == null || _medals.Any(m => m.p == p)) return;
            _medals.Add(new PlayerMedal(_medalsRoot, p, C.startHearts, Db.fx.bombOff));
            LayoutMedals();
        }

        void OnPlayerRemoved(PlayerState p)
        {
            var m = _medals.FirstOrDefault(x => x.p == p);
            if (m == null) return;
            Destroy(m.rt.gameObject);
            _medals.Remove(m);
            LayoutMedals();
        }

        void LayoutMedals()
        {
            var ordered = _medals.OrderBy(m => m.p != null ? m.p.Slot.Value : 99).ToList();
            float x0 = -(ordered.Count - 1) * PlayerMedal.Step * 0.5f, room = _root.rect.width;
            // eight players on a 4:3 screen
            _medalsRoot.localScale = Vector3.one * (room > 1f ? Mathf.Min(1f, room / (ordered.Count * PlayerMedal.Step)) : 1f);
            for (int i = 0; i < ordered.Count; i++) ordered[i].rt.anchoredPosition = new Vector2(x0 + i * PlayerMedal.Step, 0);
        }

        void UpdateMedals()
        {
            int best = _medals.Where(m => m.p != null).Select(m => m.p.Score.Value).DefaultIfEmpty(0).Max();
            bool anyBelow = _medals.Any(m => m.p != null && m.p.Score.Value < best);
            foreach (var m in _medals)
                if (m.p != null) m.Update(anyBelow && m.p.Score.Value == best);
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

            if (phase != GamePhase.Lobby) UpdateMedals();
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
            LayoutMedals(); // a player gets his place just after he appears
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
            if (_medalsRoot.gameObject.activeSelf == lobby) _medalsRoot.gameObject.SetActive(!lobby);
            _feedRoot.anchoredPosition = lobby ? new Vector2(-24 - _lobby.RightWidth, -_lobby.MessagesTop) : new Vector2(-24, -UnderMedals);
        }

        /// <summary>Icon of the player's key for an action on keyboard / mouse (Options > Touches).</summary>
        static string KeyIcon(string id) => InputBindings.Icon(InputBindings.Current(InputBindings.Find(id), InputBindings.Device.Keyboard));

        /// <summary>Lobby: starting and the settings (host), character and outfit (fixed keys), the pause. While a gamepad is in the settings, how to use them.</summary>
        PromptBar.Prompt[] LobbyPrompts(bool host)
        {
            if (_lobby.TakesInput) return new[]
            {
                new PromptBar.Prompt("", "pad_a", Loc.T("ui.choose")),
                new PromptBar.Prompt("", "pad_b", Loc.T("lobby.up")),
            };
            var list = new List<PromptBar.Prompt>();
            if (host)
            {
                list.Add(new PromptBar.Prompt("key_enter", "pad_start", "<color=#ffb050>" + Loc.T("lobby.start") + "</color>"));
                bool key = !InputBindings.UsedInPlay("rotate", InputBindings.Device.Keyboard), pad = !InputBindings.UsedInPlay("rotate", InputBindings.Device.Gamepad);
                if (key || pad)
                {
                    var settings = InputBindings.Prompt("rotate", Loc.T("lobby.panel"));
                    if (!key) settings.keyboard = new string[0];
                    if (!pad) settings.gamepad = new string[0];
                    list.Add(settings);
                }
            }
            else list.Add(new PromptBar.Prompt("", "", Loc.T("hud.waiting")));
            list.Add(new PromptBar.Prompt(InputBindings.Icon("<Keyboard>/c"), "pad_lb", Loc.T("hud.character")));
            list.Add(new PromptBar.Prompt(InputBindings.Icon("<Keyboard>/v"), "pad_lt", Loc.T("pirate.outfit")));
            list.Add(new PromptBar.Prompt("key_esc", "pad_select", Loc.T("lobby.pause")));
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
            if (!_paused) _lobby.Listen();
            // the lobby's settings are under everything: the same keys send them back up first
            bool lobbyOpen = !_paused && _lobby.Open;
            if (lobbyOpen || (!_paused && MenuFocus.HandledThisFrame))
            {
                if (lobbyOpen && asking != null && (!Couch.Active || _lobby.IsOwner(Couch.SeatOf(asking)?.device))) _lobby.SetOpen(false);
                asking = null;
                overPause = true;
            }
            if (Couch.Active) UpdateCouchPause(asking, overPause);
            else if (asking != null && !overPause) SetPaused(!_paused);
            PlayerController.UiBlocksInput = _paused || _lobby.TakesInput;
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
            bool escape = k != null && k.escapeKey.wasPressedThisFrame && !Couch.KeyboardTaken && (_paused || !overPause);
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
            var phase = GameManager.Instance != null ? GameManager.Instance.Phase.Value : GamePhase.Lobby;
            bool lobby = phase == GamePhase.Lobby;
            bool host = NetBootstrap.I != null && NetBootstrap.I.Net.IsServer;
            var seat = lobby ? _pausedBy : null; // local game, in the lobby: his own device and seat

            // planks hung under each other, in the middle of the page: places in pixels of the pictures, of 4 units
            var rows = new List<(string label, System.Action act)> { (Loc.T("pause.resume"), () => SetPaused(false)) };
            // his key for the settings is taken by a move: they are here
            if (lobby && host && InputBindings.UsedInPlay("rotate", MenuFocus.UsingGamepad ? InputBindings.Device.Gamepad : InputBindings.Device.Keyboard))
            {
                var device = seat?.device;
                rows.Add((Loc.T("lobby.settings"), () => { SetPaused(false); _lobby.SetOpen(true, device); }));
            }
            if (seat != null)
            {
                rows.Add((Loc.T("couch.change"), () => { Couch.Release(seat); SetPaused(false); }));
                if (seat.index > 0) rows.Add((Loc.T("couch.leave"), () => { SetPaused(false); Couch.Leave(seat); }));
            }
            RectTransform page = null;
            rows.Add((Loc.T("options.title"), () =>
            {
                // one window at a time: the pause comes back when the options close
                page.gameObject.SetActive(false);
                OptionsPanel.Open(_pause, () => { if (page != null) page.gameObject.SetActive(true); });
            }));
            rows.Add((Couch.Active ? Loc.T("couch.quit") : Loc.T("pause.leave"), () => NetBootstrap.I.Leave()));

            page = MenuStage.Create(_pause, "page", true);
            bool warning = Couch.Active && !lobby;
            float step = warning ? 36f : rows.Count > 4 ? 35f : 38f, top = warning ? 126f : rows.Count > 3 ? 74f : 80f;
            const float middle = MenuStage.Width * 0.5f / 4f;
            foreach (float x in new[] { middle - 46f, middle + 45f })
            {
                LobbyPanel.Rope(page, x, 40f);
                LobbyPanel.Rope(page, x, top + step * (rows.Count - 1) + 4f, top + step * (rows.Count - 1) - 52f);
            }
            var sign = MenuKit.Art("Salon/pause");
            if (sign != null) MenuKit.Picture(page, "title", sign, (middle - 56f) * 4f, 32f * 4f, sign.rect.width * 4f, sign.rect.height * 4f);
            string title = seat != null && seat.Player != null ? seat.Player.Name : Loc.T("pause.title");
            var titleText = MenuKit.Inked(MenuKit.Label(page, title, 72, MenuKit.Cream, TextAnchor.MiddleCenter, (middle - 52f) * 4f, 32f * 4f, 104f * 4f, 29f * 4f), 6f);
            titleText.verticalOverflow = VerticalWrapMode.Truncate;
            titleText.resizeTextForBestFit = true;
            titleText.resizeTextMinSize = 30;
            titleText.resizeTextMaxSize = 72;
            Button resume = null;
            for (int i = 0; i < rows.Count; i++)
            {
                bool first = i == 0;
                var b = LobbyPanel.Plank(page, first ? "pause_0" : i % 2 == 1 ? "pause_1" : "pause_2", rows[i].label, rows[i].act, middle - (first ? 64f : 59f), top + i * step, first ? 52 : 46, first);
                if (first) resume = b;
            }
            if (warning)
            {
                LobbyPanel.Piece(page, "code", middle - 86f, 70f);
                var state = MenuKit.Label(page, "", 30, MenuKit.Ink, TextAnchor.MiddleCenter, (middle - 74f) * 4f, 78f * 4f, 148f * 4f, 34f * 4f, false);
                _pauseRefresh.Add(() =>
                {
                    var missing = Couch.Missing;
                    resume.interactable = missing == null;
                    state.text = missing != null
                        ? Loc.T("couch.lost", missing.Player != null ? missing.Player.Name : Loc.T("couch.someone"))
                        : Loc.T("couch.paused");
                });
            }
            foreach (var refresh in _pauseRefresh) refresh();
            // B resumes (Escape already toggles the pause)
            MenuFocus.Push(_pause, () => SetPaused(false), resume, escapeCloses: false);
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