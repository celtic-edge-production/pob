using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The credits, over the main menu: the screen closes in a round on the sign, the scene is played (<see cref="CreditsFilm"/>), then the menu
    /// comes back the same way. Holding a key speeds the scene up, another opens the licences (the scene waits), Escape leaves at once.
    /// The bar with the keys is only there when the player moves. The object destroys itself at the end.
    /// </summary>
    public class CreditsPage : MonoBehaviour
    {
        enum Step { Closing, Film, Leaving, Opening }

        const float CloseTime = 0.55f, OpenTime = 0.6f, LeaveTime = 0.35f, Fast = 3f;
        const float BarHeight = 66f, BarStay = 3f;
        static readonly Color Black = new Color(20 / 255f, 18 / 255f, 27 / 255f);

        RectTransform _root, _stage, _focus, _bar, _set;
        CreditsIris _iris;
        CreditsFilm _film;
        LicencesPage _licences;
        GameObject _fast;
        GameObject[] _planks;
        Vector2 _sign;
        Step _step;
        float _t, _time, _barUntil, _barShown;

        /// <param name="screen">The whole screen of the menu.</param>
        /// <param name="sign">Middle of the sign that was pressed, on the page of 1920 x 1080: the round closes on it.</param>
        public static CreditsPage Open(RectTransform screen, Vector2 sign)
        {
            var root = UI.Stretch(screen, "credits");
            var p = root.gameObject.AddComponent<CreditsPage>();
            p._root = root;
            p._sign = sign;
            p.Build();
            return p;
        }

        void Build()
        {
            // nothing under this page can be clicked
            var glass = _root.gameObject.AddComponent<Image>();
            glass.color = Color.clear;
            glass.raycastTarget = true;
            _set = UI.Stretch(_root, "set");
            BuildBar();
            _stage = MenuStage.Create(_root, "round");
            _iris = MenuKit.Group(_stage, "iris", 0, 0, MenuStage.Width, MenuStage.Height).gameObject.AddComponent<CreditsIris>();
            _iris.color = Black;
            _iris.raycastTarget = false;
            _iris.Set(_sign, Whole());
            // the keys are read here, not by the buttons: with a gamepad, A speeds the scene up and must not press one of them
            _focus = UI.Stretch(_root, "focus");
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            MenuFocus.Push(_focus, Leave);
        }

        void BuildBar()
        {
            _bar = UI.Rect(_root, "bar", Vector2.zero, Vector2.zero, new Vector2(0, -BarHeight), Vector2.zero);
            _bar.anchorMax = new Vector2(1, 0);
            _bar.sizeDelta = new Vector2(0, BarHeight);
            var back = _bar.gameObject.AddComponent<Image>();
            back.color = new Color(MenuKit.Ink.r, MenuKit.Ink.g, MenuKit.Ink.b, 0.92f);
            PromptBar.Create(_bar, new Vector2(0, 0.5f), new Vector2(48, 0), 26, MenuKit.Cream).Show(
                new PromptBar.Prompt("key_space", "pad_ok", Loc.T("credits.fast")), new PromptBar.Prompt("key_l", "pad_y", Loc.T("licences.title")),
                new PromptBar.Prompt("key_esc", "pad_back", Loc.T("ui.back")));
            _planks = new[] { Plank(Loc.T("licences.title"), OpenLicences, -48 - 240 - 16 - 120), Plank(Loc.T("ui.back"), Leave, -48 - 120) };

            var corner = MenuStage.Create(_set, "corner");
            var box = MenuKit.Block(corner, "fast", new Color(MenuKit.Ink.r, MenuKit.Ink.g, MenuKit.Ink.b, 0.88f), 1664, 36, 220, 96);
            for (int i = 0; i < 2; i++)
                for (int k = 0; k < 6; k++)
                    MenuKit.Block(box.transform, "arrow", MenuKit.Orange, 30 + i * 42 + k * 6, 18 + k * 5, 6, 60 - k * 10);
            MenuKit.Inked(MenuKit.Label(box.transform, "x3", 52, MenuKit.Cream, TextAnchor.MiddleLeft, 124, 8, 90, 76), 5f);
            _fast = box.gameObject;
            _fast.SetActive(false);
        }

        GameObject Plank(string label, Action onClick, float x)
        {
            var b = MenuKit.Plank(_bar, label, onClick, 0, 0, 240, 54, 30);
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1, 0.5f);
            rt.anchoredPosition = new Vector2(x, 0); // held by its middle, see MenuKit
            return b.gameObject;
        }

        /// <summary>A round of this radius shows the whole screen, wherever its centre is.</summary>
        float Whole()
        {
            float s = Mathf.Max(0.01f, _stage.localScale.x), w = _root.rect.width / s, h = _root.rect.height / s;
            return Mathf.Sqrt(w * w + h * h) + 40f;
        }

        static float Ease(float u)
        {
            u = Mathf.Clamp01(u);
            return u * u * (3f - 2f * u);
        }

        // ---------------------------------------------------------------- Playing

        void Go(Step step)
        {
            _step = step;
            _t = 0f;
        }

        void Update()
        {
            // a slow image (the film has just been built) must not jump over a gag
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _t += dt;
            switch (_step)
            {
                case Step.Closing:
                    _iris.Set(_sign, Whole() * (1f - Ease(_t / CloseTime)));
                    AudioFx.MusicLevel = 1f - Mathf.Clamp01(_t / CloseTime);
                    if (_t >= CloseTime) Begin();
                    break;
                case Step.Film:
                    Play(dt);
                    break;
                case Step.Leaving:
                    _iris.Set(new Vector2(MenuStage.Width, MenuStage.Height) * 0.5f, Whole() * 0.5f * (1f - Ease(_t / LeaveTime)));
                    AudioFx.MusicLevel = Mathf.Min(AudioFx.MusicLevel, 1f - Mathf.Clamp01(_t / LeaveTime));
                    if (_t >= LeaveTime) End();
                    break;
                case Step.Opening:
                    _iris.Set(_sign, Whole() * Ease(_t / OpenTime));
                    AudioFx.MusicLevel = Mathf.Clamp01(_t / OpenTime);
                    if (_t >= OpenTime) Destroy(gameObject);
                    break;
            }
            MoveBar(dt);
        }

        /// <summary>The screen is black: the scene takes the place of the menu.</summary>
        void Begin()
        {
            var stage = MenuStage.Create(_set, "stage");
            stage.SetAsFirstSibling();
            // above the page, on the screens taller than it
            var sky = _set.gameObject.AddComponent<Image>();
            sky.color = new Color(222 / 255f, 198 / 255f, 160 / 255f);
            sky.raycastTarget = false;
            _film = CreditsFilm.Create(stage);
            var music = Resources.Load<AudioClip>("Menu/Credits/drunken_sailor");
            if (music != null) AudioFx.Music(music);
            _time = 0f;
            _barUntil = Time.unscaledTime + CloseTime + BarStay;
            Go(Step.Film);
        }

        void Play(float dt)
        {
            bool waiting = _licences != null;
            AudioFx.MusicLevel = CreditsFilm.MusicLevel(_time) * (waiting ? 0.5f : 1f);
            if (waiting) return;
            bool mine = MenuFocus.IsTop(_focus), fast = mine && FastHeld();
            if (_fast.activeSelf != fast) _fast.SetActive(fast);
            float before = _time;
            _time += dt * (fast ? Fast : 1f);
            if (before < CreditsFilm.MusicBack && _time >= CreditsFilm.MusicBack) AudioFx.RestartMusic();
            CreditsFilm.PlayBetween(before == 0f ? -1f : before, _time);
            _film.Evaluate(Mathf.Min(_time, CreditsFilm.Length - 0.01f));
            _iris.gameObject.SetActive(CreditsFilm.Round(_time, Whole(), out var centre, out float radius));
            if (_iris.gameObject.activeSelf) _iris.Set(centre, radius);
            if (_time >= CreditsFilm.Length) End();
            else if (mine && LicencesPressed()) OpenLicences();
        }

        static bool FastHeld()
        {
            var k = Keyboard.current;
            var g = Gamepad.current;
            return k != null && k.spaceKey.isPressed || g != null && PadStyle.Confirm(g).isPressed;
        }

        static bool LicencesPressed()
        {
            var k = Keyboard.current;
            var g = Gamepad.current;
            return k != null && k.lKey.wasPressedThisFrame || g != null && g.buttonNorth.wasPressedThisFrame;
        }

        /// <summary>Escape, B or the button: the round closes at once.</summary>
        void Leave()
        {
            if (_step != Step.Film || _licences != null) return;
            _iris.gameObject.SetActive(true);
            _fast.SetActive(false);
            Go(Step.Leaving);
        }

        /// <summary>The screen is black: the menu comes back.</summary>
        void End()
        {
            _iris.gameObject.SetActive(true);
            _iris.Set(_sign, 0f);
            Destroy(_set.gameObject);
            AudioFx.MusicLevel = 0f;
            AudioFx.Music(GameDatabase.I.sfx.music);
            Go(Step.Opening);
        }

        // ---------------------------------------------------------------- The bar

        void MoveBar(float dt)
        {
            bool film = _step == Step.Film && _licences == null;
            if (film && PlayerMoved()) _barUntil = Time.unscaledTime + BarStay;
            // the last joke is played without it
            bool show = film && Time.unscaledTime < _barUntil && _time < 22.4f && !_fast.activeSelf;
            _barShown = Mathf.MoveTowards(_barShown, show ? 1f : 0f, dt / 0.3f);
            _bar.anchoredPosition = new Vector2(0, -BarHeight * (1f - Ease(_barShown)));
            // these are for the mouse: a gamepad has its buttons written on the left
            foreach (var p in _planks) if (p.activeSelf == MenuFocus.UsingGamepad) p.SetActive(!MenuFocus.UsingGamepad);
            Cursor.visible = !film || show;
        }

        static bool PlayerMoved()
        {
            var m = Mouse.current;
            if (m != null && (m.delta.ReadValue().sqrMagnitude > 1f || m.leftButton.wasPressedThisFrame)) return true;
            var k = Keyboard.current;
            if (k != null && k.anyKey.wasPressedThisFrame && !k.spaceKey.wasPressedThisFrame) return true;
            var g = Gamepad.current;
            return g != null && (g.leftStick.ReadValue().sqrMagnitude > 0.25f || g.dpad.ReadValue().sqrMagnitude > 0.25f
                                 || g.buttonWest.wasPressedThisFrame || g.startButton.wasPressedThisFrame || g.selectButton.wasPressedThisFrame);
        }

        void OnDestroy()
        {
            Cursor.visible = true;
            // also when the menu itself goes away (another scene): the music must not stay silent
            AudioFx.MusicLevel = 1f;
        }

        // ---------------------------------------------------------------- Licences

        void OpenLicences()
        {
            if (_step != Step.Film || _licences != null || _time < 0.55f || _time > 22.4f) return;
            _fast.SetActive(false);
            _licences = LicencesPage.Open(_root, () =>
            {
                _licences = null;
                // nothing stays selected: A would press it while it speeds the scene up
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                _barUntil = Time.unscaledTime + 1.5f;
            });
        }
    }
}
