using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// A row of input prompts: icons of the keys or buttons, then what they do ("[A] Poser   [RB] Tourner").
    /// Shows the keyboard and mouse icons or the gamepad ones, after the device the player uses
    /// (<see cref="MenuFocus.UsingGamepad"/>), and switches when the player does.
    /// </summary>
    public class PromptBar : MonoBehaviour
    {
        public struct Prompt
        {
            public string[] keyboard, gamepad;
            public string label;

            /// <param name="keyboard">Icon names for keyboard and mouse, separated by spaces ("mouse_left", "key_r mouse_right").</param>
            /// <param name="gamepad">Icon names for the gamepad ("pad_a").</param>
            public Prompt(string keyboard, string gamepad, string label)
            {
                this.keyboard = string.IsNullOrEmpty(keyboard) ? new string[0] : keyboard.Split(' ');
                this.gamepad = string.IsNullOrEmpty(gamepad) ? new string[0] : gamepad.Split(' ');
                this.label = label;
            }
        }

        /// <summary>Which icons to show. Both: a local game with a keyboard and gamepads.</summary>
        public enum Icons { InUse, Keyboard, Gamepad, Both }

        Icons _icons;
        /// <summary>InUse (default): the device the player uses. In a local game several are used at the same time: the HUD sets the others.</summary>
        public Icons Shown
        {
            get => _icons;
            set { if (_icons == value) return; _icons = value; Rebuild(); }
        }

        bool ForGamepad => _icons == Icons.InUse ? MenuFocus.UsingGamepad : _icons == Icons.Gamepad;

        const float IconHeight = 40f;
        int _fontSize = 24;
        Color _color = Color.white;
        readonly List<Prompt> _prompts = new List<Prompt>();
        bool _builtForGamepad;
        PadKind _builtKind;
        string _signature;

        /// <summary>Creates an empty bar centred at <paramref name="pos"/> (anchor and pivot at <paramref name="anchor"/>).</summary>
        public static PromptBar Create(Transform parent, Vector2 anchor, Vector2 pos, int fontSize = 24, Color? color = null)
        {
            var rt = UI.Rect(parent, "prompts", anchor, anchor, pos, new Vector2(10, IconHeight));
            var row = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 8f;
            row.childAlignment = TextAnchor.MiddleCenter;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            var fit = rt.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            var bar = rt.gameObject.AddComponent<PromptBar>();
            bar._fontSize = fontSize;
            bar._color = color ?? UI.Paper;
            return bar;
        }

        /// <summary>Shows these prompts (rebuilt only when they change).</summary>
        public void Show(params Prompt[] prompts)
        {
            var sig = new System.Text.StringBuilder();
            foreach (var p in prompts) sig.Append(string.Join(" ", p.keyboard)).Append('|').Append(string.Join(" ", p.gamepad)).Append('|').Append(p.label).Append('#');
            if (sig.ToString() == _signature && _builtForGamepad == ForGamepad) return;
            _signature = sig.ToString();
            _prompts.Clear();
            _prompts.AddRange(prompts);
            Rebuild();
        }

        public void Clear() => Show();

        void OnEnable()
        {
            MenuFocus.DeviceChanged += OnDeviceChanged;
            // the player took another device while this page was closed
            if (_prompts.Count > 0 && (_builtForGamepad != ForGamepad || _builtKind != PadStyle.Shown)) Rebuild();
        }

        void OnDisable() => MenuFocus.DeviceChanged -= OnDeviceChanged;
        void OnDeviceChanged() { if (_icons != Icons.Keyboard) Rebuild(); }

        void Rebuild()
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
            _builtForGamepad = ForGamepad;
            _builtKind = PadStyle.Shown;
            var db = GameDatabase.I;
            bool any = false;
            foreach (var p in _prompts)
            {
                var icons = _builtForGamepad ? p.gamepad : p.keyboard;
                var others = _builtForGamepad ? p.keyboard : p.gamepad;
                if (icons.Length == 0 && others.Length > 0 && _icons != Icons.Both) continue; // only meant for the other device
                if (any) Label("    ");
                any = true;
                Row(icons, db);
                if (_icons == Icons.Both && others.Length > 0)
                {
                    if (icons.Length > 0) Label("/");
                    Row(others, db);
                }
                if (!string.IsNullOrEmpty(p.label)) Label(p.label);
            }
        }

        void Row(string[] icons, GameDatabase db)
        {
            foreach (var name in icons)
            {
                var sprite = name.StartsWith("#") ? null : db.Prompt(name);
                // no icon: the key's name ("#Name" from InputBindings.Icon), rather than nothing
                if (sprite == null) { Label("[" + (name.StartsWith("#") ? name.Substring(1) : name) + "]"); continue; }
                var img = UI.Image(transform, name, sprite, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                var le = img.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = IconHeight;
                le.preferredWidth = IconHeight * sprite.rect.width / Mathf.Max(1f, sprite.rect.height);
            }
        }

        void Label(string text)
        {
            var t = UI.Text(transform, text, _fontSize, _color, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10, IconHeight));
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
        }
    }
}
