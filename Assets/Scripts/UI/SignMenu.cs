using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PirateBomb
{
    /// <summary>
    /// The title screen's menu: wooden signs, one of them always selected and marked by a lit bomb. The mouse,
    /// the arrow keys and a gamepad all move the same selection.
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
        int _current = -1;

        /// <summary>The selected sign.</summary>
        public Selectable Current => _current >= 0 ? _signs[_current].button : null;

        /// <param name="screen">The screen this menu belongs to, as given to <see cref="MenuFocus.Push"/>.</param>
        public static SignMenu Create(RectTransform screen, Transform parent)
        {
            var m = MenuKit.Group(parent, "signs", 0, 0, MenuStage.Width, MenuStage.Height).gameObject.AddComponent<SignMenu>();
            m._screen = screen;
            return m;
        }

        /// <summary>Adds a sign. <paramref name="arrow"/>: pointing right, on a post, with the bomb at its tip; else hanging, bomb on the left.</summary>
        public void Add(string label, Action onClick, float x, float y, float w, float h, int fontSize, bool big, bool arrow)
        {
            string art = (arrow ? "sign_" : "plank") + (arrow ? (big ? "big" : "mid") : (big ? "_big" : ""));
            var s = new Sign { off = MenuKit.Art(art), on = MenuKit.Art(art + "_on"), pos = new Vector2(x, -y), shift = arrow ? 24f : 0f };
            s.image = MenuKit.Picture(transform, "sign-" + label, s.off, x, y, w, h);
            s.image.raycastTarget = true;
            s.button = s.image.gameObject.AddComponent<Button>();
            s.button.transition = Selectable.Transition.None;
            s.button.targetGraphic = s.image;
            s.button.onClick.AddListener(() =>
            {
                AudioFx.Play(GameDatabase.I.sfx.uiClick, 0.8f);
                onClick?.Invoke();
            });
            s.text = MenuKit.Label(s.image.transform, label, fontSize, MenuKit.Cream, arrow ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, arrow ? 48 : 0, 0, arrow ? w - 48 : w, h - 6);
            MenuKit.Inked(s.text);
            s.outline = s.text.GetComponent<InkOutline>();
            // the bomb's body, in the lower part of its picture, is level with the middle of the sign
            s.bomb = MenuKit.Animated(s.image.transform, MenuKit.Sheet("bomb", 10, 16f), arrow ? w + 16 : -96, h * 0.5f - 75f, 2f);
            s.bomb.gameObject.SetActive(false);
            int index = _signs.Count;
            s.image.gameObject.AddComponent<SignTarget>().selected = () => SetCurrent(index);
            _signs.Add(s);
            if (index == 0) SetCurrent(0);
        }

        void SetCurrent(int index)
        {
            if (index == _current) return;
            if (_current >= 0) AudioFx.Play(GameDatabase.I.sfx.uiHover, 0.4f);
            _current = index;
            for (int i = 0; i < _signs.Count; i++)
            {
                var s = _signs[i];
                bool on = i == index;
                s.image.sprite = on ? s.on : s.off;
                s.text.color = on ? MenuKit.Ink : MenuKit.Cream;
                s.outline.enabled = !on;
                s.bomb.gameObject.SetActive(on);
            }
        }

        void Update()
        {
            foreach (var s in _signs)
            {
                var goal = s.pos + new Vector2(s == _signs[Mathf.Max(0, _current)] ? s.shift : 0f, 0f);
                var rt = s.image.rectTransform;
                rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, goal, 1f - Mathf.Exp(-22f * Time.unscaledDeltaTime));
            }
            // a click beside the signs, or a change of device, clears Unity's selection: give it back, or the arrow keys would do nothing
            var es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject == null && _current >= 0 && MenuFocus.IsTop(_screen))
                es.SetSelectedGameObject(_signs[_current].button.gameObject);
        }
    }

    /// <summary>Tells a <see cref="SignMenu"/> that its sign is selected; the mouse selects by passing over it.</summary>
    public class SignTarget : MonoBehaviour, IPointerEnterHandler, ISelectHandler
    {
        public Action selected;

        public void OnPointerEnter(PointerEventData e)
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(gameObject);
        }

        public void OnSelect(BaseEventData e) => selected?.Invoke();
    }
}
