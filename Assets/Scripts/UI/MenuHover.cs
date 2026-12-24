using UnityEngine;
using UnityEngine.EventSystems;

namespace PanicOnBoard
{
    /// <summary>
    /// The main menu's version of <see cref="UIHoverPop"/>: a small grow under the mouse, and with a gamepad four
    /// bright corners around the selected button, which breathe a little. They hold whatever the shape of the button is: a sign, a poster, a key.
    /// </summary>
    public class MenuHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        /// <summary>One pixel of the corners, in units of the page: like the wood of the hold.</summary>
        const float Px = 4f;
        /// <summary>Seconds between two moves of the corners.</summary>
        const float Beat = 0.45f;

        [Tooltip("Taille sous la souris (1 = pas de changement).")]
        public float grow = 1.03f;
        /// <summary>Part of the picture, on the right and at the bottom, that is only its shadow: outside of the corners.</summary>
        public float shadow;
        /// <summary>False: the button shows by itself that it is selected.</summary>
        public bool framed = true;
        bool _hovered, _selected;
        RectTransform _frame;
        RectTransform[] _corners;
        float _since;

        public void OnPointerEnter(PointerEventData e)
        {
            _hovered = true;
            AudioFx.Play(GameDatabase.I.sfx.uiHover, 0.4f);
        }

        public void OnPointerExit(PointerEventData e) => _hovered = false;

        public void OnSelect(BaseEventData e)
        {
            _selected = true;
            if (MenuFocus.UsingGamepad) AudioFx.Play(GameDatabase.I.sfx.uiHover, 0.4f);
        }

        public void OnDeselect(BaseEventData e) => _selected = false;

        void OnDisable()
        {
            _hovered = _selected = false;
            transform.localScale = Vector3.one;
        }

        void Update()
        {
            bool focused = _selected && MenuFocus.UsingGamepad;
            float s = Mathf.Lerp(transform.localScale.x, focused || _hovered ? grow : 1f, 1f - Mathf.Exp(-20f * Time.unscaledDeltaTime));
            transform.localScale = new Vector3(s, s, 1f);
            bool shown = focused && framed;
            if (shown && _frame == null) MakeCorners();
            if (_frame == null) return;
            if (_frame.gameObject.activeSelf != shown)
            {
                _frame.gameObject.SetActive(shown);
                _since = Time.unscaledTime;
            }
            if (shown) Spread(Mathf.Repeat(Time.unscaledTime - _since, Beat * 2f) < Beat ? 1f : 0f);
        }

        void MakeCorners()
        {
            var size = ((RectTransform)transform).sizeDelta;
            _frame = MenuKit.Group(transform, "focus", 0, 0, size.x - shadow, size.y - shadow);
            // short on a key, longer on a sign
            float arm = Px * Mathf.Clamp(Mathf.Round(Mathf.Min(size.x, size.y) * 0.22f / Px), 4f, 6f);
            _corners = new RectTransform[4];
            for (int i = 0; i < 4; i++)
            {
                bool right = i % 2 == 1, low = i > 1;
                var c = _corners[i] = MenuKit.Group(_frame, "corner", 0, 0, arm + Px * 2f, arm + Px * 2f);
                // a dark line all around, then the light: it shows on wood and on parchment
                Arms(c, MenuKit.Ink, 0f, arm + Px * 2f, Px * 4f, right, low);
                Arms(c, MenuKit.Focus, Px, arm, Px * 2f, right, low);
            }
            _since = Time.unscaledTime;
        }

        static void Arms(RectTransform corner, Color color, float inset, float length, float thick, bool right, bool low)
        {
            float far = corner.sizeDelta.x - inset - thick;
            MenuKit.Block(corner, "flat", color, inset, low ? far : inset, length, thick);
            MenuKit.Block(corner, "upright", color, right ? far : inset, inset, thick, length);
        }

        /// <summary>Puts the corners around the button, <paramref name="further"/> pixels further.</summary>
        void Spread(float further)
        {
            var size = _frame.sizeDelta;
            float gap = Px * (2f + further), side = _corners[0].sizeDelta.x;
            for (int i = 0; i < 4; i++)
                _corners[i].anchoredPosition = new Vector2(i % 2 == 1 ? size.x + gap - side : -gap, -(i > 1 ? size.y + gap - side : -gap));
        }
    }
}
