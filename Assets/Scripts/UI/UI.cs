using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>uGUI factory in code (no interface prefab to maintain).</summary>
    public static class UI
    {
        public static readonly Color Ink = new Color(0.08f, 0.07f, 0.11f, 0.92f);
        public static readonly Color Paper = new Color(0.98f, 0.93f, 0.84f);
        public static readonly Color Accent = new Color(1f, 0.62f, 0.25f);
        public static readonly Color Muted = new Color(0.7f, 0.66f, 0.72f);

        static GameDatabase Db => GameDatabase.I;

        public static Canvas Canvas(string name, int order)
        {
            EnsureEventSystem();
            var go = new GameObject(name, typeof(RectTransform));
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = order;
            c.pixelPerfect = false;
            var s = go.AddComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920, 1080);
            s.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            return c;
        }

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null || UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule), typeof(MenuFocus));
            // default UI actions (click, navigation): needed when the module is created in code
            // They confirm with the button on the right of a Switch gamepad (A), and with the one at the bottom of the others: see PadStyle.Confirm
            go.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            UnityEngine.Object.DontDestroyOnLoad(go);
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Stretch(Transform parent, string name, float inset = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
            return rt;
        }

        public static Image Image(Transform parent, string name, Sprite sprite, Color color, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, bool sliced = false)
        {
            var rt = Rect(parent, name, anchor, pivot, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            if (sliced && sprite != null)
            {
                img.type = UnityEngine.UI.Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 0.6f;
            }
            else img.preserveAspect = sprite != null && sprite != Db.white;
            return img;
        }

        public static Image Panel(Transform parent, string name, Color color, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
            => Image(parent, name, Db.panel, color, anchor, pivot, pos, size, true);

        public static Text Text(Transform parent, string text, int size, Color color, TextAnchor align, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 rectSize, bool bold = false, bool outline = true)
        {
            var rt = Rect(parent, "txt", anchor, pivot, pos, rectSize);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = bold && Db.fontBold != null ? Db.fontBold : Db.font;
            if (t.font == null) t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.supportRichText = true;
            if (outline)
            {
                var o = rt.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(0.05f, 0.04f, 0.08f, 0.95f);
                o.effectDistance = new Vector2(2f, -2f);
            }
            return t;
        }

        public static Button Button(Transform parent, string label, Action onClick, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color? color = null, int fontSize = 30)
        {
            var img = Image(parent, "btn-" + label, Db.panel, color ?? Accent, anchor, pivot, pos, size, true);
            img.raycastTarget = true;
            var b = img.gameObject.AddComponent<Button>();
            var cb = b.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f);
            cb.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            cb.selectedColor = new Color(1.1f, 1.1f, 1.1f);
            cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.7f);
            cb.colorMultiplier = 1.2f;
            b.colors = cb;
            b.targetGraphic = img;
            var t = Text(img.transform, label, fontSize, Ink, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size, true, false);
            t.color = new Color(0.12f, 0.08f, 0.1f);
            b.onClick.AddListener(() =>
            {
                AudioFx.Play(Db.sfx.uiClick, 0.8f);
                onClick?.Invoke();
            });
            var hover = img.gameObject.AddComponent<UIHoverPop>();
            hover.target = img.rectTransform;
            return b;
        }

        public static TextField Input(Transform parent, string placeholder, string value, int limit, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, bool upperCase = false)
        {
            var bg = Image(parent, "input", Db.panel, new Color(0.16f, 0.14f, 0.2f), anchor, pivot, pos, size, true);
            bg.raycastTarget = true;
            var f = bg.gameObject.AddComponent<TextField>();
            var txt = Text(bg.transform, value, 30, Paper, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(32, 8), false, false);
            txt.supportRichText = false;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            var ph = Text(bg.transform, placeholder, 30, new Color(1, 1, 1, 0.3f), TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(32, 8), false, false);
            f.label = txt;
            f.placeholder = ph;
            f.background = bg;
            f.characterLimit = limit;
            f.upperCase = upperCase;
            f.text = value;
            // reachable with a gamepad like a button; A edits (the mouse keeps using the field's own click)
            var sel = bg.gameObject.AddComponent<Button>();
            sel.transition = Selectable.Transition.None;
            sel.targetGraphic = bg;
            sel.onClick.AddListener(() => { if (MenuFocus.UsingGamepad) f.FocusFromGamepad(); });
            bg.gameObject.AddComponent<UIHoverPop>().target = bg.rectTransform;
            return f;
        }
    }
}
