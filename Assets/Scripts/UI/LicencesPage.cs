using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The licences of what the game uses and did not make: one sign for each file of Resources/Licences (list in <see cref="CreditsText"/>).
    /// In these files, "# " is a name, "## " its author, "### " the licence, and the rest its text. The page comes down over the credits.
    /// </summary>
    public class LicencesPage : MonoBehaviour
    {
        const float SheetX = 576f, SheetY = 60f, SheetWidth = 1260f, SheetHeight = 890f, TextWidth = 1090f, ViewHeight = 806f;
        const float DownTime = 0.45f, UpTime = 0.35f, BarHeight = 66f, ScrollSpeed = 1100f;
        static readonly Color Veil = new Color(MenuKit.Ink.r, MenuKit.Ink.g, MenuKit.Ink.b, 0.59f);

        readonly List<ScrollRect> _sheets = new List<ScrollRect>();
        RectTransform _root, _page, _bar;
        Image _veil;
        SignMenu _signs;
        Action _closed;
        int _current;
        float _t;
        bool _leaving;

        public static LicencesPage Open(RectTransform screen, Action closed)
        {
            var root = UI.Stretch(screen, "licences");
            var p = root.gameObject.AddComponent<LicencesPage>();
            p._root = root;
            p._closed = closed;
            p.Build();
            return p;
        }

        void Build()
        {
            _veil = _root.gameObject.AddComponent<Image>();
            _veil.color = Color.clear;
            _veil.raycastTarget = true;
            var stage = MenuStage.Create(_root, "stage");
            _page = MenuKit.Group(stage, "page", 0, 0, MenuStage.Width, MenuStage.Height);
            MenuKit.Inked(MenuKit.Label(_page, Loc.T("licences.title"), 96, MenuKit.Cream, TextAnchor.MiddleLeft, 84, 44, 480, 104), 6f);
            _signs = SignMenu.Create(_root, _page);
            _signs.tabs = true;
            for (int i = 0; i < CreditsText.Licences.Length; i++)
            {
                int index = i;
                _signs.Add(Loc.Or(CreditsText.Licences[i].sign, CreditsText.Licences[i].sign), () => Show(index), 84, 222 + i * 96, 420, 78, 42, false, true);
                _sheets.Add(Sheet(CreditsText.Licences[i].file));
            }

            _bar = UI.Rect(_root, "bar", Vector2.zero, Vector2.zero, new Vector2(0, -BarHeight), Vector2.zero);
            _bar.anchorMax = new Vector2(1, 0);
            _bar.sizeDelta = new Vector2(0, BarHeight);
            _bar.gameObject.AddComponent<Image>().color = new Color(MenuKit.Ink.r, MenuKit.Ink.g, MenuKit.Ink.b, 0.92f);
            PromptBar.Create(_bar, new Vector2(0, 0.5f), new Vector2(48, 0), 26, MenuKit.Cream).Show(
                new PromptBar.Prompt("key_left key_right", "pad_lb pad_rb", Loc.T("ui.page")), new PromptBar.Prompt("key_up key_down", "pad_stick_r", Loc.T("licences.scroll")),
                new PromptBar.Prompt("key_esc", "pad_back", Loc.T("ui.back")));
            var back = (RectTransform)MenuKit.Plank(_bar, Loc.T("ui.back"), Close, 0, 0, 240, 54, 30).transform;
            back.anchorMin = back.anchorMax = new Vector2(1, 0.5f);
            back.anchoredPosition = new Vector2(-48 - 120, 0); // held by its middle, see MenuKit

            Show(0);
            Place(0f);
            MenuFocus.Push(_root, Close, _signs.Current);
        }

        void Show(int index)
        {
            _current = index;
            for (int i = 0; i < _sheets.Count; i++) _sheets[i].gameObject.SetActive(i == index);
        }

        // ---------------------------------------------------------------- A sheet

        ScrollRect Sheet(string file)
        {
            var group = MenuKit.Group(_page, "sheet-" + file, SheetX, SheetY, SheetWidth, SheetHeight);
            var frame = MenuKit.Frame(group, "sheet", 0, 0, SheetWidth, SheetHeight);
            var view = MenuKit.Group(frame, "view", 60, 36, TextWidth, ViewHeight);
            view.gameObject.AddComponent<RectMask2D>();
            // the wheel and the mouse are felt everywhere on the text
            var touch = view.gameObject.AddComponent<Image>();
            touch.color = Color.clear;
            touch.raycastTarget = true;
            var content = MenuKit.Group(view, "text", 0, 0, TextWidth, 0);
            float height = Write(content, file);
            content.sizeDelta = new Vector2(TextWidth, height);

            var scroll = group.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = false;
            scroll.scrollSensitivity = 60f;
            if (height <= ViewHeight) return scroll;

            var line = MenuKit.Block(frame, "track", MenuKit.Ink, 1194, 36, 30, ViewHeight);
            var track = MenuKit.Block(line.transform, "groove", MenuKit.Edge, 6, 6, 18, ViewHeight - 12);
            track.raycastTarget = true;
            var handle = UI.Stretch(track.transform, "handle").gameObject.AddComponent<Image>();
            handle.sprite = GameDatabase.I.white;
            handle.color = MenuKit.Orange;
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.targetGraphic = handle;
            bar.handleRect = handle.rectTransform;
            bar.direction = Scrollbar.Direction.BottomToTop;
            // the arrows of a gamepad go from sign to sign, never on it
            var none = bar.navigation;
            none.mode = Navigation.Mode.None;
            bar.navigation = none;
            scroll.verticalScrollbar = bar;
            return scroll;
        }

        /// <summary>Lays the text of a file on the sheet. Returns its height.</summary>
        static float Write(RectTransform content, string file)
        {
            var asset = Resources.Load<TextAsset>("Licences/" + file + "_" + Loc.Language);
            if (asset == null) asset = Resources.Load<TextAsset>("Licences/" + file);
            if (asset == null) { Debug.LogWarning("[PanicOnBoard] Licence introuvable : Resources/Licences/" + file); return 0f; }
            float y = 0f;
            var body = new StringBuilder();

            void Line(string text, int size, Color color, bool bold, float after)
            {
                var label = MenuKit.Label(content, text, size, color, TextAnchor.UpperLeft, 0, y, TextWidth, 0, bold);
                label.supportRichText = false;
                float h = label.preferredHeight;
                label.rectTransform.sizeDelta = new Vector2(TextWidth, h);
                y += h + after;
            }

            void EndBody()
            {
                string text = body.ToString().Trim();
                body.Clear();
                if (text.Length > 0) Line(text, 26, MenuKit.Ink, false, 44f);
            }

            foreach (string raw in asset.text.Replace("\r", "").Split('\n'))
            {
                if (raw.StartsWith("### ")) { EndBody(); y += 10f; Line(Loc.Or("licence." + raw.Substring(4), raw.Substring(4)), 30, MenuKit.Ink, true, 16f); }
                else if (raw.StartsWith("## ")) { EndBody(); Line(raw.StartsWith("## par ") ? Loc.T("licences.by", raw.Substring(7)) : raw.Substring(3), 30, MenuKit.Brown, false, 0f); }
                else if (raw.StartsWith("# ")) { EndBody(); Line(raw.Substring(2), 48, MenuKit.Ink, true, 0f); }
                else body.Append(raw).Append('\n');
            }
            EndBody();
            return y;
        }

        // ---------------------------------------------------------------- Moving

        void Close()
        {
            if (_leaving) return;
            _leaving = true;
            _t = 0f;
        }

        void Update()
        {
            _t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            Place(_leaving ? 1f - _t / UpTime : _t / DownTime);
            if (_leaving)
            {
                if (_t < UpTime) return;
                _closed?.Invoke();
                Destroy(gameObject);
                return;
            }
            if (!MenuFocus.IsTop(_root)) return;
            var k = Keyboard.current;
            var g = Gamepad.current;
            float move = 0f;
            int turn = 0;
            if (k != null)
            {
                move += (k.downArrowKey.isPressed ? 1f : 0f) - (k.upArrowKey.isPressed ? 1f : 0f);
                turn += (k.rightArrowKey.wasPressedThisFrame ? 1 : 0) - (k.leftArrowKey.wasPressedThisFrame ? 1 : 0);
            }
            if (g != null)
            {
                float stick = g.rightStick.ReadValue().y;
                if (Mathf.Abs(stick) > 0.2f) move -= stick;
                turn += (g.rightShoulder.wasPressedThisFrame ? 1 : 0) - (g.leftShoulder.wasPressedThisFrame ? 1 : 0);
            }
            if (turn != 0) _signs.Press((_current + turn + _sheets.Count) % _sheets.Count);
            if (move == 0f) return;
            var text = _sheets[_current].content;
            float last = Mathf.Max(0f, text.sizeDelta.y - ViewHeight);
            text.anchoredPosition = new Vector2(0, Mathf.Clamp(text.anchoredPosition.y + move * ScrollSpeed * Time.unscaledDeltaTime, 0f, last));
        }

        /// <summary>0: the page is above the screen; 1: it is in place.</summary>
        void Place(float shown)
        {
            shown = Mathf.Clamp01(shown);
            shown = shown * shown * (3f - 2f * shown);
            _page.anchoredPosition = new Vector2(0, Mathf.Round(MenuStage.Height * (1f - shown)));
            _bar.anchoredPosition = new Vector2(0, -BarHeight * (1f - shown));
            _veil.color = new Color(Veil.r, Veil.g, Veil.b, Veil.a * shown);
        }
    }
}
