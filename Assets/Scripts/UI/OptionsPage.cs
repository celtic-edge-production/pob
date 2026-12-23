using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The options of the main menu, on their own island: three signs (sound, picture, keys) and the sheet of the chosen one,
    /// then a fourth sign for the credits. Same settings as
    /// the pause menu's window (<see cref="OptionsPanel"/>).
    /// </summary>
    public class OptionsPage : MonoBehaviour
    {
        const float SheetX = 576f, SheetY = 60f, SheetWidth = 1260f, Margin = 54f;
        const float SignX = 84f, FirstY = 222f, SignStep = 96f, SignWidth = 420f, SignHeight = 78f, CreditsY = FirstY + 5f * SignStep;

        /// <summary>Middle of the "Crédits" sign, on the page of the island.</summary>
        public static readonly Vector2 CreditsSign = new Vector2(SignX + SignWidth * 0.5f, CreditsY + SignHeight * 0.5f);

        readonly List<GameObject> _sheets = new List<GameObject>();
        readonly List<Action> _refresh = new List<Action>();
        RectTransform _screen;
        SignMenu _signs;

        /// <summary>The sign of the open sheet.</summary>
        public Selectable Current => _signs.Current;

        /// <param name="land">The island, a page of 1920 x 1080.</param>
        /// <param name="screen">The whole screen, for the "press a key" window.</param>
        /// <param name="credits">What the "Crédits" sign does.</param>
        /// <param name="language">Changes the language: the menu has to be built again.</param>
        public static OptionsPage Create(RectTransform land, RectTransform screen, Action credits, Action<string> language)
        {
            var p = land.gameObject.AddComponent<OptionsPage>();
            p._language = language;
            p._screen = screen;
            MenuKit.Picture(land, "post", MenuKit.Art("post"), 264, 192, 36, 666);
            p._signs = SignMenu.Create(land, land);
            p._signs.tabs = true;
            string[] names = { Loc.T("options.sound"), Loc.T("options.picture"), Loc.T("keys.title") };
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                p._signs.Add(names[i], () => p.Open(index), SignX, FirstY + i * SignStep, SignWidth, SignHeight, 42, false, true);
            }
            // not a setting: apart, near the ground (two empty places after the last one)
            p._signs.Add(Loc.T("menu.credits"), credits, SignX, CreditsY, SignWidth, SignHeight, 42, false, true, false);
            p.BuildSound(land);
            p.BuildPicture(land);
            p.BuildKeys(land);
            p.Open(0);
            return p;
        }

        Action<string> _language;

        /// <summary>The sheet that holds the language, where the player was before the menu was built again.</summary>
        public void OpenPicture() => _signs.Press(1);

        void Open(int index)
        {
            for (int i = 0; i < _sheets.Count; i++) _sheets[i].SetActive(i == index);
            Refresh();
        }

        /// <summary>Shows the current settings (some change outside of here: the window's size, the pause menu).</summary>
        public void Refresh()
        {
            foreach (var r in _refresh) r();
        }

        RectTransform Sheet(Transform land, string title, float height)
        {
            var group = MenuKit.Group(land, "sheet-" + title, SheetX, SheetY, SheetWidth, height);
            _sheets.Add(group.gameObject);
            var frame = MenuKit.Frame(group, "sheet", 0, 0, SheetWidth, height);
            MenuKit.Label(frame, title, 52, MenuKit.Ink, TextAnchor.MiddleLeft, Margin + 6, 42, 500, 60);
            return frame;
        }

        /// <summary>A square button with a sign on it.</summary>
        static void Small(Transform parent, string label, Action onClick, float x, float y, float size)
        {
            var card = Choice(parent, label, onClick, x, y, size, size, 44);
            card.fill.color = MenuKit.Sand;
        }

        static MenuKit.Card Choice(Transform parent, string label, Action onClick, float x, float y, float w, float h, int fontSize)
        {
            var card = MenuKit.MakeCard(parent, "choice-" + label, onClick, x, y, w, h);
            card.line.color = MenuKit.Ink;
            MenuKit.Label(card.Root, label, fontSize, MenuKit.Ink, TextAnchor.MiddleCenter, 0, 0, w, h - 2);
            return card;
        }

        void Changed()
        {
            Profile.Save();
            Refresh();
        }

        // ---------------------------------------------------------------- Sound

        void BuildSound(Transform land)
        {
            var sheet = Sheet(land, Loc.T("options.sound"), 432);
            var p = Profile.Data;
            Volume(sheet, Loc.T("options.music"), 156, () => p.musicVolume, v => p.musicVolume = v, false);
            Volume(sheet, Loc.T("options.effects"), 282, () => p.sfxVolume, v => p.sfxVolume = v, true);
        }

        void Volume(Transform sheet, string label, float y, Func<float> get, Action<float> set, bool example)
        {
            const int steps = 10;
            const float barX = 440f, barWidth = 47f, barGap = 9f;
            MenuKit.Label(sheet, label, 38, MenuKit.Ink, TextAnchor.MiddleLeft, Margin + 6, y, 260, 72);
            void Change(float d)
            {
                set(OptionsPanel.Step(get(), d));
                // heard at its new volume
                if (example) AudioFx.Play(GameDatabase.I.sfx.uiClick, 1f);
                Changed();
            }
            Small(sheet, "-", () => Change(-0.1f), 344, y, 72);
            var bars = new Image[steps];
            for (int i = 0; i < steps; i++)
            {
                var line = MenuKit.Block(sheet, "bar", MenuKit.Ink, barX + i * (barWidth + barGap), y + 6, barWidth, 60);
                bars[i] = MenuKit.Block(line.transform, "fill", MenuKit.Edge, 4, 4, barWidth - 8, 52);
            }
            float end = barX + steps * (barWidth + barGap) - barGap;
            Small(sheet, "+", () => Change(0.1f), end + 24, y, 72);
            var percent = MenuKit.Label(sheet, "", 34, MenuKit.Ink, TextAnchor.MiddleRight, end + 96, y, SheetWidth - Margin - 6 - end - 96, 72, false);
            _refresh.Add(() =>
            {
                int on = Mathf.RoundToInt(get() * steps);
                for (int i = 0; i < steps; i++) bars[i].color = i < on ? MenuKit.Orange : MenuKit.Edge;
                percent.text = OptionsPanel.Percent(get());
            });
        }

        // ---------------------------------------------------------------- Picture

        void BuildPicture(Transform land)
        {
            var sheet = Sheet(land, Loc.T("options.picture"), 702);
            var p = Profile.Data;
            var shakes = OptionsPanel.ShakeSteps;
            var names = new string[shakes.Length];
            for (int i = 0; i < names.Length; i++) names[i] = shakes[i] >= 0.99f ? Loc.T("options.shake.normal") : shakes[i] <= 0.01f ? Loc.T("options.shake.none") : OptionsPanel.Percent(shakes[i]);
            Choices(sheet, Loc.T("options.shake"), 156, names, () => OptionsPanel.ShakeIndex(p.screenShake), i => p.screenShake = shakes[i]);
            Choices(sheet, Loc.T("options.window"), 288, new[] { Loc.T("options.fullscreen"), Loc.T("options.windowed") }, () => _windowed ? 1 : 0, i =>
            {
                if (_windowed == (i == 1)) return;
                OptionsPanel.ToggleFullScreen();
                _windowed = i == 1;
            });
            const float y = 420f, x = 390f, end = SheetWidth - Margin - 6;
            MenuKit.Label(sheet, Loc.T("options.resolution"), 38, MenuKit.Ink, TextAnchor.MiddleLeft, Margin + 6, y, 330, 78);
            Small(sheet, "<", () => { OptionsPanel.StepResolution(-1); Changed(); }, x, y, 78);
            Small(sheet, ">", () => { OptionsPanel.StepResolution(1); Changed(); }, end - 78, y, 78);
            var box = MenuKit.Block(sheet, "resolution", MenuKit.SandLine, x + 90, y, end - x - 180, 78);
            MenuKit.Block(box.transform, "fill", MenuKit.Field, 6, 6, end - x - 192, 66);
            _resolution = MenuKit.Label(box.transform, "", 36, MenuKit.Ink, TextAnchor.MiddleCenter, 0, 0, end - x - 180, 78);
            // each language under its own name: a player who cannot read this one still finds his
            Choices(sheet, Loc.T("options.language"), 552, Array.ConvertAll(Loc.Languages, l => l.name), () => Loc.IndexOf(Loc.Language), i =>
            {
                if (Loc.Languages[i].code != Loc.Language) _language(Loc.Languages[i].code);
            });
            _seenWindowed = _windowed = Screen.fullScreenMode == FullScreenMode.Windowed;
        }

        Text _resolution;
        bool _windowed;

        void Choices(Transform sheet, string label, float y, string[] names, Func<int> get, Action<int> set)
        {
            const float x = 390f, gap = 12f;
            float w = (SheetWidth - Margin - 6 - x - gap * (names.Length - 1)) / names.Length;
            MenuKit.Label(sheet, label, 38, MenuKit.Ink, TextAnchor.MiddleLeft, Margin + 6, y, 330, 78);
            var cards = new MenuKit.Card[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                cards[i] = Choice(sheet, names[i], () => { set(index); Changed(); }, x + i * (w + gap), y, w, 78, 32);
            }
            _refresh.Add(() => { for (int i = 0; i < cards.Length; i++) cards[i].SetOn(i == get()); });
        }

        void Update()
        {
            // Unity changes the window at the end of the image, and Alt + Enter changes it without asking us
            bool windowed = Screen.fullScreenMode == FullScreenMode.Windowed;
            if (windowed != _seenWindowed) { _seenWindowed = _windowed = windowed; Refresh(); }
            string size = OptionsPanel.ResolutionLabel();
            if (_resolution.text != size) _resolution.text = size;
        }

        bool _seenWindowed;

        // ---------------------------------------------------------------- Keys

        void BuildKeys(Transform land)
        {
            const float keyX = 528f, padX = 876f, width = 324f, top = 114f, step = 54f;
            float under = top + step * InputBindings.Entries.Length;
            var sheet = Sheet(land, Loc.T("keys.title"), under + 108);
            MenuKit.Label(sheet, Loc.T("keys.keyboard"), 28, MenuKit.Brown, TextAnchor.MiddleCenter, keyX, 66, width, 40, false);
            MenuKit.Label(sheet, Loc.T("keys.gamepad"), 28, MenuKit.Brown, TextAnchor.MiddleCenter, padX, 66, width, 40, false);
            var message = MenuKit.Label(sheet, "", 26, MenuKit.Alert, TextAnchor.MiddleLeft, Margin + 6, under + 14, 780, 66, false);
            var (_, refresh) = ControlsPanel.Rows(sheet, _screen, message, Margin + 6, keyX, width, padX, width, top, step);
            MenuKit.Plank(sheet, Loc.T("ui.defaults"), () => { InputBindings.ResetAll(); message.text = Loc.T("keys.reset"); refresh(); }, 900, under + 14, 300, 66, 32);
            _refresh.Add(refresh);
        }
    }
}
