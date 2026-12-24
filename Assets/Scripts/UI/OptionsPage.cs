using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The options of the main menu, in the hold: "Général" (each volume is a shelf of ten bottles or ten bombs, the other settings are written under them),
    /// "Touches" on a wooden board, and a third sign that plays the credits. "Général" is one list:
    /// up and down choose a setting, left and right change it. Same settings as the pause menu's window (<see cref="OptionsPanel"/>).
    /// </summary>
    public class OptionsPage : WallPage
    {
        const int Marks = 10;
        const float SignX = 96f, FirstY = 232f, SignStep = 136f, SignWidth = 444f, SignHeight = 108f, Pushed = 16f;
        static readonly Color Gold = new Color(0.98f, 0.776f, 0.275f), Tan = new Color(0.478f, 0.329f, 0.282f);

        /// <summary>Middle of the "Crédits" sign, on the page: the scene closes in a round on it.</summary>
        public static readonly Vector2 CreditsSign = new Vector2(SignX + 216f, FirstY + 2f * SignStep + 48f);

        class Tab
        {
            public Button button;
            public Image image;
            public Text text;
            public InkOutline outline;
        }

        readonly List<Tab> _tabs = new List<Tab>();
        /// <summary>What is only there with "Général".</summary>
        readonly List<GameObject> _general = new List<GameObject>();
        readonly List<Action> _refresh = new List<Action>();
        readonly Pager _pages = new Pager { count = 2 };
        RectTransform _screen;
        /// <summary>The settings of "Général", from top to bottom.</summary>
        readonly List<Dial> _dials = new List<Dial>();
        Text _window, _resolution, _message;
        Action<string> _language;
        Action _credits;
        Button _firstKey;
        bool _windowed, _seenWindowed;
        string _seenSize;

        public override bool HasPages => true;
        /// <summary>The setting where the gamepad arrives: the first one, except after a change of language.</summary>
        int _first;
        /// <summary>The first setting, or the sign of the open page.</summary>
        public override Selectable Current => _pages.page == 0 ? (Selectable)_dials[_first] : _tabs[_pages.page].button;
        /// <summary>The menu was built again in another language: the gamepad is still on that line.</summary>
        public void StartOnLanguage() => _first = _dials.Count - 1;
        // twenty of them, in the time of the crew's six posters
        protected override float NailStep => 0.025f;

        /// <param name="stage">A page of 1920 x 1080.</param>
        /// <param name="wall">The same page, but what is on it comes down with the wall.</param>
        /// <param name="screen">This screen, as given to <see cref="MenuFocus"/>.</param>
        /// <param name="credits">What the "Crédits" sign does.</param>
        /// <param name="language">Changes the language: the menu has to be built again.</param>
        public static OptionsPage Create(RectTransform stage, RectTransform wall, RectTransform screen, Action credits, Action<string> language)
        {
            var p = stage.gameObject.AddComponent<OptionsPage>();
            p._screen = screen;
            p._language = language;
            p._credits = credits;
            p._seenWindowed = p._windowed = Screen.fullScreenMode == FullScreenMode.Windowed;
            p.BuildSigns(stage, credits);
            p.BuildVolumes(stage, wall);
            p.BuildPaper(stage);
            p.Link();
            p.BuildKeys(stage);
            p.Open();
            return p;
        }

        public override void Open() => Turn(_pages, -_pages.page);

        protected override void Turn(Pager pager, int by)
        {
            pager.Turn(by);
            _first = 0;
            for (int i = 0; i < _tabs.Count; i++) Show(_tabs[i], i, i == pager.page);
            foreach (var o in _general) o.SetActive(pager.page == 0);
            Sheet.gameObject.SetActive(pager.page == 1);
            _message.text = "";
            LinkSigns();
            Refresh();
            // with LB and RB, the gamepad goes on the new page
            if (MenuFocus.UsingGamepad && MenuFocus.IsTop(_screen) && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(Current.gameObject);
        }

        /// <summary>Shows the current settings (some change outside of here: the window's size, the pause menu).</summary>
        void Refresh()
        {
            foreach (var r in _refresh) r();
        }

        void Changed()
        {
            Profile.Save();
            Refresh();
        }

        // ---------------------------------------------------------------- Signs

        void BuildSigns(Transform stage, Action credits)
        {
            Head = MenuKit.Group(stage, "head", 0, 0, MenuStage.Width, 620);
            Piece(Head, "enseigne", 18, 0);
            AchievementsPage.Fitted(MenuKit.Inked(MenuKit.Label(Head, Loc.T("options.title"), 76, MenuKit.Cream, TextAnchor.MiddleCenter, 96, 60, 432, 96), 5f), 40);
            AddSign(Loc.T("options.general"), () => Turn(_pages, 0 - _pages.page));
            AddSign(Loc.T("keys.title"), () => Turn(_pages, 1 - _pages.page));
            AddSign(Loc.T("menu.credits"), credits);
            // under the signs: what has just happened to a key
            _message = AchievementsPage.Fitted(MenuKit.Inked(MenuKit.Label(Head, "", 26, MenuKit.Cream, TextAnchor.MiddleCenter, 72, 626, 480, 76, false)), 16);
        }

        void AddSign(string label, Action onClick)
        {
            int index = _tabs.Count;
            var t = new Tab { button = MenuKit.PictureButton(Head, "sign-" + label, null, onClick, SignX, FirstY + index * SignStep, SignWidth, SignHeight) };
            t.image = (Image)t.button.targetGraphic;
            t.button.GetComponent<MenuHover>().shadow = 3f * Pixel;
            t.text = AchievementsPage.Fitted(MenuKit.Inked(MenuKit.Label(t.image.transform, label, 46, MenuKit.Cream, TextAnchor.MiddleCenter, 24, 8, SignWidth - 60, 80)), 28);
            t.outline = t.text.GetComponent<InkOutline>();
            _tabs.Add(t);
        }

        static void Show(Tab t, int index, bool on)
        {
            var sheet = MenuKit.Sheet("Cale/onglets", 2, 1f);
            t.image.sprite = sheet?.frames[on ? 1 : 0];
            t.image.enabled = t.image.sprite != null;
            t.text.color = on ? MenuKit.Ink : MenuKit.Cream;
            t.outline.enabled = !on;
            // held by its middle, see MenuKit
            t.image.rectTransform.anchoredPosition = new Vector2(SignX + (on ? Pushed : 0f) + SignWidth * 0.5f, -(FirstY + index * SignStep + SignHeight * 0.5f));
        }

        // ---------------------------------------------------------------- Volumes

        void BuildVolumes(Transform stage, Transform wall)
        {
            _general.Add(Piece(wall, "etageres", 154, 65).gameObject);
            var p = Profile.Data;
            Volume(stage, wall, Loc.T("options.music"), "bouteille", 128, () => p.musicVolume, v => p.musicVolume = v, false);
            Volume(stage, wall, Loc.T("options.effects"), "bombe", 344, () => p.sfxVolume, v => p.sfxVolume = v, true);
        }

        void Volume(Transform stage, Transform wall, string label, string art, float y, Func<float> get, Action<float> set, bool example)
        {
            const float x = 936f, step = 88f, w = 96f, h = 136f;
            void Change(int marks)
            {
                set(Mathf.Clamp(marks, 0, Marks) / (float)Marks);
                // heard at its new volume
                if (example) AudioFx.Play(Db.sfx.uiClick, 1f);
                Changed();
            }
            int Now() => Mathf.RoundToInt(get() * Marks);

            var texts = MenuKit.Group(wall, "volume-" + label, 632, y + 12, 300, 120);
            _general.Add(texts.gameObject);
            AchievementsPage.Fitted(MenuKit.Inked(MenuKit.Label(texts, label, 44, MenuKit.Cream, TextAnchor.MiddleLeft, 0, 0, 290, 60)), 28);
            var percent = MenuKit.Inked(MenuKit.Label(texts, "", 34, Gold, TextAnchor.MiddleLeft, 0, 60, 290, 48));

            AddDial(stage, label, 616, y + 8, 1228, h - 12, by => Change(Now() + by), false);

            var marks = new Image[Marks];
            for (int i = 0; i < Marks; i++)
            {
                int rank = i + 1;
                var place = new Nailed();
                var root = Hang(stage, place, art + "-" + rank, x + i * step - 4, y, w, h);
                // on the last one that is lit: it goes out, so that the sound can be cut
                var button = MenuKit.PictureButton(root, "mark-" + label + "-" + rank, null, () => Change(Now() == rank ? rank - 1 : rank), 0, 0, w, h);
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                marks[i] = (Image)button.targetGraphic;
                _general.Add(place.root);
            }
            _refresh.Add(() =>
            {
                int on = Now();
                var sheet = MenuKit.Sheet("Cale/" + art, 2, 1f);
                for (int i = 0; i < Marks; i++)
                {
                    marks[i].sprite = sheet?.frames[i < on ? 1 : 0];
                    marks[i].enabled = marks[i].sprite != null;
                }
                percent.text = on == 0 ? Loc.T("options.muted") : OptionsPanel.Percent(get());
            });
        }

        // ---------------------------------------------------------------- One setting for each line

        /// <summary>A whole line, for the gamepad and the arrow keys. The mouse does not see it: it uses what is on the line.</summary>
        /// <param name="press">A goes to the next value too.</param>
        Dial AddDial(Transform parent, string label, float x, float y, float w, float h, Action<int> turned, bool press)
        {
            var dial = MenuKit.Block(parent, "dial-" + label, Color.clear, x, y, w, h).gameObject.AddComponent<Dial>();
            dial.transition = Selectable.Transition.None;
            dial.turned = turned;
            dial.press = press;
            dial.gameObject.AddComponent<MenuHover>().grow = 1f;
            _dials.Add(dial);
            _general.Add(dial.gameObject);
            return dial;
        }

        /// <summary>Up and down follow the list; above the first line, the signs.</summary>
        void Link()
        {
            for (int i = 0; i < _dials.Count; i++)
                _dials[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = i > 0 ? (Selectable)_dials[i - 1] : _tabs[0].button,
                    selectOnDown = i + 1 < _dials.Count ? _dials[i + 1] : null,
                };
        }

        /// <summary>LB and RB go through the three signs. The credits are only aimed at: they play when the player confirms.</summary>
        void StepSigns(int by)
        {
            var es = EventSystem.current;
            if (by == 0 || es == null) return;
            var credits = _tabs[_tabs.Count - 1].button.gameObject;
            int now = es.currentSelectedGameObject == credits ? _tabs.Count - 1 : _pages.page;
            int next = (now + by + _tabs.Count) % _tabs.Count;
            if (next == _tabs.Count - 1) es.SetSelectedGameObject(credits);
            else Turn(_pages, next - _pages.page);
        }

        /// <summary>Up and down go from one sign to the next, down to the credits; right goes to the open page.</summary>
        void LinkSigns()
        {
            for (int i = 0; i < _tabs.Count; i++)
                _tabs[i].button.navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = i > 0 ? _tabs[i - 1].button : null,
                    selectOnDown = i + 1 < _tabs.Count ? _tabs[i + 1].button : null,
                    selectOnRight = _pages.page == 0 ? (Selectable)_dials[0] : _firstKey,
                };
        }

        /// <summary>A setting that left and right change.</summary>
        class Dial : Selectable, ISubmitHandler
        {
            public Action<int> turned;
            public bool press;
            public Image band;

            public override void OnMove(AxisEventData e)
            {
                if (e.moveDir == MoveDirection.Left) turned(-1);
                else if (e.moveDir == MoveDirection.Right) turned(1);
                else base.OnMove(e);
            }

            public void OnSubmit(BaseEventData e)
            {
                if (press) turned(1);
            }
        }

        // ---------------------------------------------------------------- The paper

        void BuildPaper(Transform stage)
        {
            Foot = MenuKit.Group(stage, "foot", 0, 0, MenuStage.Width, MenuStage.Height);
            _general.Add(Foot.gameObject);
            Piece(Foot, "papiers", 154, 137);
            var p = Profile.Data;
            var shakes = OptionsPanel.ShakeSteps;
            _window = Line(0, Loc.T("options.window"), by =>
            {
                OptionsPanel.ToggleFullScreen();
                _windowed = !_windowed;
            });
            _resolution = Line(1, Loc.T("options.resolution"), OptionsPanel.StepResolution);
            var shake = Line(2, Loc.T("options.shake"), by => p.screenShake = shakes[(OptionsPanel.ShakeIndex(p.screenShake) + by + shakes.Length) % shakes.Length]);
            // each language under its own name: a player who cannot read this one still finds his
            var language = Line(3, Loc.T("options.language"), by =>
            {
                int n = Loc.Languages.Length;
                _language(Loc.Languages[(Loc.IndexOf(Loc.Language) + by + n) % n].code);
            });
            _refresh.Add(() =>
            {
                float s = shakes[OptionsPanel.ShakeIndex(p.screenShake)];
                shake.text = s >= 0.99f ? Loc.T("options.shake.normal") : s <= 0.01f ? Loc.T("options.shake.none") : OptionsPanel.Percent(s);
                language.text = Loc.Languages[Loc.IndexOf(Loc.Language)].name;
                _window.text = Loc.T(_windowed ? "options.windowed" : "options.fullscreen");
                _resolution.text = _seenSize = OptionsPanel.ResolutionLabel();
            });
        }

        /// <summary>A line of the paper: a setting and its two arrows. Returns the text of its value.</summary>
        Text Line(int index, string label, Action<int> step)
        {
            const float x = 640f, w = 1180f, h = 72f, knob = 56f, left = 1200f, right = 1736f;
            float y = 572f + index * 80f;
            void Turned(int by) { step(by); Changed(); }
            var dial = AddDial(Foot, label, x, y, w, h, Turned, true);
            // orange under the gamepad
            dial.band = MenuKit.Block(Foot, "band-" + label, MenuKit.Orange, x, y, w, h);
            dial.band.enabled = false;
            dial.GetComponent<MenuHover>().framed = false;
            AchievementsPage.Fitted(MenuKit.Label(Foot, label, 36, MenuKit.Ink, TextAnchor.MiddleLeft, 680, y, 500, h), 22);
            var value = AchievementsPage.Fitted(MenuKit.Label(Foot, "", 36, MenuKit.Ink, TextAnchor.MiddleCenter, left + knob + 8, y, right - left - knob - 16, h), 22);
            Arrow("<", label, () => Turned(-1), left, y + (h - knob) * 0.5f, knob);
            Arrow(">", label, () => Turned(1), right, y + (h - knob) * 0.5f, knob);
            return value;
        }

        /// <summary>For the mouse: the gamepad has the whole line.</summary>
        void Arrow(string sign, string label, Action onClick, float x, float y, float size)
        {
            var button = MenuKit.Knob(Foot, sign, onClick, x, y, size, size, 34);
            button.gameObject.name = "arrow-" + label + sign;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        // ---------------------------------------------------------------- Keys

        void BuildKeys(Transform stage)
        {
            const float left = 616f, keyX = 1070f - left, padX = 1446f - left, width = 340f, top = 154f, step = 56f;
            Sheet = Piece(stage, "panneau", left / Pixel, 0).rectTransform;
            var look = new ControlsPanel.Look
            {
                text = MenuKit.Cream, line = new Color(0.196f, 0.141f, 0.173f), fill = new Color(0.259f, 0.18f, 0.212f), locked = new Color(0.722f, 0.604f, 0.58f), size = 32,
            };
            MenuKit.Label(Sheet, Loc.T("keys.keyboard"), 30, Gold, TextAnchor.MiddleCenter, keyX, 100, width, 48, false);
            MenuKit.Label(Sheet, Loc.T("keys.gamepad"), 30, Gold, TextAnchor.MiddleCenter, padX, 100, width, 48, false);
            var (first, refresh) = ControlsPanel.Rows(Sheet, _screen, _message, 688 - left, keyX, width, padX, width, top, step, look);
            MenuKit.Plank(Sheet, Loc.T("ui.defaults"), () => { InputBindings.ResetAll(); _message.text = Loc.T("keys.reset"); refresh(); }, 684 - left, 97, 250, 50, 28);
            _firstKey = first;
            _refresh.Add(refresh);
        }

        void Update()
        {
            Move();
            // not under the credits, nor while a new key is awaited
            if (MenuFocus.IsTop(_screen))
            {
                StepSigns(PadStep());
                var pad = Gamepad.current;
                if (pad != null && Still && pad.buttonNorth.wasPressedThisFrame) _credits?.Invoke();
            }
            var selected = MenuFocus.UsingGamepad && EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            foreach (var d in _dials) if (d.band != null) d.band.enabled = selected == d.gameObject;
            // Unity changes the window at the end of the image, and Alt + Enter changes it without asking us
            bool windowed = Screen.fullScreenMode == FullScreenMode.Windowed;
            if (windowed != _seenWindowed) { _seenWindowed = _windowed = windowed; Refresh(); }
            if (_seenSize != OptionsPanel.ResolutionLabel()) Refresh();
        }
    }
}
