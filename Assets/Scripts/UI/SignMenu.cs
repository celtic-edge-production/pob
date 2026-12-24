using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The title screen's menu: wooden signs, one of them always selected and marked by a lit bomb. The mouse,
    /// the arrow keys and a gamepad all move the same selection. With <see cref="tabs"/>, the signs of the options: the orange one
    /// is the open page and only changes with a click; the bomb shows the gamepad's selection. On the ship (<see cref="AddHung"/>), no bomb: orange and moved to the right is enough.
    /// </summary>
    public class SignMenu : MonoBehaviour
    {
        class Sign
        {
            public Button button;
            public Image image, bomb;
            public Sprite off, on;
            public Text text;
            public InkOutline outline;
            public Vector2 pos;
            public float shift;
        }

        readonly List<Sign> _signs = new List<Sign>();
        RectTransform _screen;
        int _current = -1, _hovered = -1;

        /// <summary>The signs choose a page: see the class.</summary>
        public bool tabs;

        /// <summary>The selected sign.</summary>
        public Selectable Current => _current >= 0 ? _signs[_current].button : null;

        /// <param name="screen">The screen this menu belongs to, as given to <see cref="MenuFocus.Push"/> (null: the menu itself).</param>
        public static SignMenu Create(RectTransform screen, Transform parent)
        {
            var m = MenuKit.Group(parent, "signs", 0, 0, MenuStage.Width, MenuStage.Height).gameObject.AddComponent<SignMenu>();
            m._screen = screen != null ? screen : (RectTransform)m.transform;
            return m;
        }

        /// <summary>
        /// Adds a sign. <paramref name="arrow"/>: pointing right, on a post, with the bomb at its tip; else hanging, bomb on the left.
        /// <paramref name="page"/>: with <see cref="tabs"/>, false for a sign that opens no page (the orange one does not change).
        /// </summary>
        public void Add(string label, Action onClick, float x, float y, float w, float h, int fontSize, bool big, bool arrow, bool page = true)
        {
            string art = (arrow ? "sign_" : "plank") + (arrow ? (big ? "big" : "mid") : (big ? "_big" : ""));
            var s = Make(label, onClick, art, x, y, w, h, arrow ? 24f : 0f, page);
            Write(s, label, fontSize, arrow ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, arrow ? 48 : 0, arrow ? w - 48 : w, h - 6);
            // the bomb's body, in the lower part of its picture, is level with the middle of the sign
            s.bomb = MenuKit.Animated(s.image.transform, MenuKit.Sheet("bomb", 10, 16f), arrow ? w + 16 : -96, h * 0.5f - 75f, 2f);
            s.bomb.gameObject.SetActive(false);
            Added(s);
        }

        /// <summary>A plank hung under the others. Its picture, in pixels of the ship, has its shadow (3 pixels) on the right and below.</summary>
        public void AddHung(string label, Action onClick, string art, float x, float y, int fontSize)
        {
            var sprite = MenuKit.Art(art);
            var size = sprite != null ? sprite.rect.size * MenuShip.Px : new Vector2(484, 124);
            var s = Make(label, onClick, art, x, y, size.x, size.y, 24f, true);
            Write(s, label, fontSize, TextAnchor.MiddleLeft, 56, size.x - 80, size.y - 16);
            Added(s);
        }

        Sign Make(string label, Action onClick, string art, float x, float y, float w, float h, float shift, bool page)
        {
            var s = new Sign { off = MenuKit.Art(art), on = MenuKit.Art(art + "_on"), pos = new Vector2(x, -y), shift = shift };
            s.image = MenuKit.Picture(transform, "sign-" + label, s.off, x, y, w, h);
            s.image.raycastTarget = true;
            s.button = s.image.gameObject.AddComponent<Button>();
            s.button.transition = Selectable.Transition.None;
            s.button.targetGraphic = s.image;
            int index = _signs.Count;
            s.button.onClick.AddListener(() =>
            {
                if (tabs && page) SetCurrent(index);
                AudioFx.Play(GameDatabase.I.sfx.uiClick, 0.8f);
                onClick?.Invoke();
            });
            var target = s.image.gameObject.AddComponent<SignTarget>();
            target.selectOnHover = !tabs;
            target.selected = () => { if (!tabs) SetCurrent(index); };
            target.hovered = on => _hovered = on ? index : _hovered == index ? -1 : _hovered;
            return s;
        }

        static void Write(Sign s, string label, int fontSize, TextAnchor align, float x, float w, float h)
        {
            s.text = MenuKit.Label(s.image.transform, label, fontSize, MenuKit.Cream, align, x, 0, w, h);
            MenuKit.Inked(s.text);
            s.outline = s.text.GetComponent<InkOutline>();
        }

        void Added(Sign s)
        {
            _signs.Add(s);
            if (_signs.Count == 1) SetCurrent(0);
        }

        /// <summary>As if this sign was clicked.</summary>
        public void Press(int index) => _signs[index].button.onClick.Invoke();

        void SetCurrent(int index)
        {
            if (index == _current) return;
            if (_current >= 0 && !tabs) AudioFx.Play(GameDatabase.I.sfx.uiHover, 0.4f);
            _current = index;
            for (int i = 0; i < _signs.Count; i++)
            {
                var s = _signs[i];
                bool on = i == index;
                s.image.sprite = on ? s.on : s.off;
                s.text.color = on ? MenuKit.Ink : MenuKit.Cream;
                s.outline.enabled = !on;
                if (s.bomb != null) s.bomb.gameObject.SetActive(on && !tabs);
            }
        }

        void Update()
        {
            var es = EventSystem.current;
            for (int i = 0; i < _signs.Count; i++)
            {
                var s = _signs[i];
                bool aimed = tabs && MenuFocus.UsingGamepad && es != null && es.currentSelectedGameObject == s.button.gameObject;
                if (tabs && s.bomb != null && s.bomb.gameObject.activeSelf != aimed) s.bomb.gameObject.SetActive(aimed);
                var goal = s.pos + new Vector2(i == _current ? s.shift : aimed || (tabs && i == _hovered) ? s.shift * 0.5f : 0f, 0f);
                var rt = s.image.rectTransform;
                rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, goal, 1f - Mathf.Exp(-22f * Time.unscaledDeltaTime));
            }
            // a click beside the signs, or a change of device, clears Unity's selection: give it back, or the arrow keys would do nothing
            if (!tabs && es != null && es.currentSelectedGameObject == null && _current >= 0 && MenuFocus.IsTop(_screen))
                es.SetSelectedGameObject(_signs[_current].button.gameObject);
        }
    }

    /// <summary>Tells a <see cref="SignMenu"/> that its sign is selected; the mouse selects by passing over it.</summary>
    public class SignTarget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler
    {
        public Action selected;
        public Action<bool> hovered;
        public bool selectOnHover = true;

        public void OnPointerEnter(PointerEventData e)
        {
            hovered?.Invoke(true);
            if (!selectOnHover) AudioFx.Play(GameDatabase.I.sfx.uiHover, 0.4f);
            else if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(gameObject);
        }

        public void OnPointerExit(PointerEventData e) => hovered?.Invoke(false);

        void OnDisable() => hovered?.Invoke(false);

        public void OnSelect(BaseEventData e) => selected?.Invoke();
    }
}
