using UnityEngine;
using UnityEngine.EventSystems;

namespace PanicOnBoard
{
    /// <summary>
    /// The main menu's version of <see cref="UIHoverPop"/>: a small grow under the mouse, and with a gamepad a bright
    /// frame around the selected button, drawn outside of it so that it shows on wood, parchment or a picture.
    /// </summary>
    public class MenuHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        const float Thick = 6f;

        [Tooltip("Taille sous la souris (1 = pas de changement).")]
        public float grow = 1.03f;
        /// <summary>Part of the picture, on the right and at the bottom, that is only its shadow: outside of the bright frame.</summary>
        public float shadow;
        bool _hovered, _selected;
        GameObject _frame;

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
            if (focused && _frame == null) _frame = MakeFrame();
            if (_frame != null && _frame.activeSelf != focused) _frame.SetActive(focused);
        }

        GameObject MakeFrame()
        {
            var size = ((RectTransform)transform).sizeDelta;
            float w = size.x - shadow + Thick * 2f, h = size.y - shadow + Thick * 2f;
            var root = MenuKit.Group(transform, "focus", -Thick, -Thick, w, h);
            MenuKit.Block(root, "top", MenuKit.Focus, 0, 0, w, Thick);
            MenuKit.Block(root, "bottom", MenuKit.Focus, 0, h - Thick, w, Thick);
            MenuKit.Block(root, "left", MenuKit.Focus, 0, 0, Thick, h);
            MenuKit.Block(root, "right", MenuKit.Focus, w - Thick, 0, Thick, h);
            return root.gameObject;
        }
    }
}
