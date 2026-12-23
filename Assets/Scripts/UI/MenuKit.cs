using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// Building blocks of the main menu: parchment frames, wooden planks, cards, and the pictures of
    /// Resources/Menu. Positions are given from the top left corner of the parent, like in the mockups
    /// (a 1920 x 1080 page, see <see cref="MenuStage"/>).
    /// </summary>
    public static class MenuKit
    {
        public static readonly Color Ink = Hex(0x33313f), Cream = Hex(0xfbedd6), Orange = Hex(0xffa040), Parchment = Hex(0xf3e2bd),
            Sand = Hex(0xe4cb9c), SandLine = Hex(0xb99a6c), Edge = Hex(0xd9bd8c), Wood = Hex(0xa9674f), WoodLight = Hex(0xc58d71), WoodDark = Hex(0x8a4a47), Alert = Hex(0xb03a24), Brown = Hex(0x5d4a4a), Field = Hex(0xfff8e6), Focus = Hex(0xfff2a0);

        /// <summary>One source pixel of the sprites is this many units of the page.</summary>
        public const float Pixel = 3f;

        static readonly Vector2 TopLeft = new Vector2(0f, 1f);
        static GameDatabase Db => GameDatabase.I;

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        // ---------------------------------------------------------------- Pictures

        /// <summary>A picture of Resources/Menu (null if it does not exist).</summary>
        public static Sprite Art(string name) => Resources.Load<Sprite>("Menu/" + name);

        static readonly Dictionary<string, SpriteAnim> _sheets = new Dictionary<string, SpriteAnim>();

        /// <summary>An animation of Resources/Menu: <paramref name="count"/> frames side by side in one picture.</summary>
        public static SpriteAnim Sheet(string name, int count, float fps)
        {
            // the frames are created while playing: they can be gone when the menu opens again
            if (_sheets.TryGetValue(name, out var known) && known.frames[0] != null) return known;
            var tex = Resources.Load<Texture2D>("Menu/" + name);
            if (tex == null) { Debug.LogWarning("[PanicOnBoard] Image de menu introuvable : Resources/Menu/" + name); return null; }
            float w = tex.width / (float)count;
            var frames = new Sprite[count];
            for (int i = 0; i < count; i++)
                frames[i] = Sprite.Create(tex, new Rect(i * w, 0, w, tex.height), new Vector2(0.5f, 0.5f), 64f, 0, SpriteMeshType.FullRect);
            return _sheets[name] = new SpriteAnim { name = name, frames = frames, fps = fps, loop = true };
        }

        // ---------------------------------------------------------------- Shapes

        public static RectTransform Group(Transform parent, string name, float x, float y, float w, float h)
            => UI.Rect(parent, name, TopLeft, TopLeft, new Vector2(x, -y), new Vector2(w, h));

        public static Image Picture(Transform parent, string name, Sprite sprite, float x, float y, float w, float h)
        {
            var img = UI.Image(parent, name, sprite, Color.white, TopLeft, TopLeft, new Vector2(x, -y), new Vector2(w, h));
            img.preserveAspect = false;
            img.enabled = sprite != null;
            return img;
        }

        /// <summary>Animated picture, its size taken from the sheet.</summary>
        public static Image Animated(Transform parent, SpriteAnim anim, float x, float y, float scale = Pixel)
        {
            bool ok = anim != null && anim.IsValid;
            var size = ok ? anim.frames[0].rect.size * scale : Vector2.zero;
            var img = Picture(parent, ok ? anim.name : "missing", ok ? anim.frames[0] : null, x, y, size.x, size.y);
            if (ok) Animate(img, anim);
            return img;
        }

        public static void Animate(Image img, SpriteAnim anim)
        {
            var a = img.GetComponent<SpriteAnimator>();
            if (a == null)
            {
                a = img.gameObject.AddComponent<SpriteAnimator>();
                a.image = img;
                a.unscaledTime = true;
            }
            a.Play(anim, true);
        }

        public static Image Block(Transform parent, string name, Color color, float x, float y, float w, float h)
        {
            var img = Picture(parent, name, Db.white, x, y, w, h);
            img.color = color;
            return img;
        }

        /// <summary>Parchment panel with a dark border and a shadow.</summary>
        public static RectTransform Frame(Transform parent, string name, float x, float y, float w, float h)
        {
            Block(parent, name + "-shadow", new Color(Ink.r, Ink.g, Ink.b, 0.5f), x, y + 12, w, h);
            var line = Block(parent, name, Ink, x, y, w, h);
            line.raycastTarget = true;
            Block(line.transform, "fill", Parchment, 6, 6, w - 12, h - 12);
            Block(line.transform, "edge", Edge, 6, h - 15, w - 12, 9);
            return line.rectTransform;
        }

        // ---------------------------------------------------------------- Text

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor align, float x, float y, float w, float h, bool bold = true)
            => UI.Text(parent, text, size, color, align, TopLeft, TopLeft, new Vector2(x, -y), new Vector2(w, h), bold, false);

        /// <summary>Thick dark outline, to read the text over the scenery.</summary>
        public static Text Inked(Text text, float px = 4f, float drop = 0f)
        {
            var o = text.gameObject.AddComponent<InkOutline>();
            o.color = Ink;
            o.width = px;
            if (drop > 0f)
            {
                var s = text.gameObject.AddComponent<Shadow>();
                s.effectColor = Ink;
                s.effectDistance = new Vector2(0, -drop);
                s.useGraphicAlpha = false;
            }
            return text;
        }

        // ---------------------------------------------------------------- Buttons

        /// <summary>Makes <paramref name="img"/> a button: click sound, grow under the mouse, bright frame with a gamepad.</summary>
        static Button MakeButton(Image img, Action onClick)
        {
            img.raycastTarget = true;
            // same place, but held by its middle: it grows on every side under the mouse, not from its top left corner
            var rt = img.rectTransform;
            rt.anchoredPosition += Vector2.Scale(rt.sizeDelta, new Vector2(0.5f, 0.5f) - rt.pivot);
            rt.pivot = new Vector2(0.5f, 0.5f);
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var cb = b.colors;
            cb.normalColor = cb.selectedColor = cb.highlightedColor = Color.white;
            cb.pressedColor = new Color(0.85f, 0.85f, 0.85f);
            cb.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.75f);
            cb.colorMultiplier = 1f;
            b.colors = cb;
            b.onClick.AddListener(() =>
            {
                AudioFx.Play(Db.sfx.uiClick, 0.8f);
                onClick?.Invoke();
            });
            img.gameObject.AddComponent<MenuHover>();
            return b;
        }

        /// <summary>A picture that is a button.</summary>
        public static Button PictureButton(Transform parent, string name, Sprite sprite, Action onClick, float x, float y, float w, float h)
            => MakeButton(Picture(parent, name, sprite, x, y, w, h), onClick);

        /// <summary>Wooden plank; the main action of a panel is <paramref name="primary"/> (orange).</summary>
        public static Button Plank(Transform parent, string label, Action onClick, float x, float y, float w, float h, int fontSize, bool primary = false)
        {
            var img = Picture(parent, "plank-" + label, Art(primary ? "plank_big_on" : "plank"), x, y, w, h);
            var b = MakeButton(img, onClick);
            Label(img.transform, label, fontSize, primary ? Ink : Cream, TextAnchor.MiddleCenter, 0, 0, w, h - 6);
            return b;
        }

        /// <summary>Small square wooden button ("+", "<").</summary>
        public static Button Knob(Transform parent, string label, Action onClick, float x, float y, float w, float h, int fontSize = 30)
        {
            var img = Block(parent, "knob-" + label, Ink, x, y, w, h);
            var b = MakeButton(img, onClick);
            Block(img.transform, "wood", Wood, 5, 5, w - 10, h - 10);
            Block(img.transform, "light", WoodLight, 5, 5, w - 10, 3);
            Block(img.transform, "shade", WoodDark, 5, h - 10, w - 10, 5);
            Label(img.transform, label, fontSize, Cream, TextAnchor.MiddleCenter, 0, 0, w, h - 2);
            return b;
        }

        /// <summary>Flat card to choose something: orange when it is the current choice.</summary>
        public class Card
        {
            public Button button;
            public Image line, fill;

            public Transform Root => line.transform;

            public void SetOn(bool on)
            {
                line.color = on ? Ink : SandLine;
                fill.color = on ? Orange : Sand;
            }
        }

        public static Card MakeCard(Transform parent, string name, Action onClick, float x, float y, float w, float h)
        {
            var c = new Card { line = Block(parent, name, SandLine, x, y, w, h) };
            c.button = MakeButton(c.line, onClick);
            c.fill = Block(c.line.transform, "fill", Sand, 6, 6, w - 12, h - 12);
            return c;
        }

        /// <summary>Text field on parchment.</summary>
        public static TextField Input(Transform parent, string placeholder, string value, int limit, float x, float y, float w, float h, int fontSize,
            TextAnchor align = TextAnchor.MiddleLeft, bool upperCase = false)
        {
            var bg = Block(parent, "input", Ink, x, y, w, h);
            bg.raycastTarget = true;
            var fill = Block(bg.transform, "fill", Field, 4, 4, w - 8, h - 8);
            var txt = Label(bg.transform, value, fontSize, Ink, align, 18, 4, w - 36, h - 8);
            txt.supportRichText = false;
            // a long text gets smaller instead of leaving the field
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            txt.resizeTextForBestFit = true;
            txt.resizeTextMinSize = Mathf.Min(20, fontSize);
            txt.resizeTextMaxSize = fontSize;
            var ph = Label(bg.transform, placeholder, fontSize, new Color(Brown.r, Brown.g, Brown.b, 0.45f), align, 18, 4, w - 36, h - 8);
            var f = bg.gameObject.AddComponent<TextField>();
            f.label = txt;
            f.placeholder = ph;
            f.background = fill;
            f.idleColor = Field;
            f.focusColor = Color.white;
            f.characterLimit = limit;
            f.upperCase = upperCase;
            f.text = value;
            // reachable with a gamepad like a button; A edits (the mouse keeps using the field's own click)
            var sel = bg.gameObject.AddComponent<Button>();
            sel.transition = Selectable.Transition.None;
            sel.targetGraphic = bg;
            sel.onClick.AddListener(() => { if (MenuFocus.UsingGamepad) f.FocusFromGamepad(); });
            bg.gameObject.AddComponent<MenuHover>().grow = 1f;
            return f;
        }
    }
}
