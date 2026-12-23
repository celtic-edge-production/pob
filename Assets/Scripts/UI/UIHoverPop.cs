using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// Buttons come alive: a small grow under the mouse, and with a gamepad a bigger grow and a bright frame on the
    /// selected button, so the player always sees where he is.
    /// </summary>
    public class UIHoverPop : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        public RectTransform target;
        bool _hovered, _selected;
        Outline _frame;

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

        void Update()
        {
            if (target == null) return;
            bool focused = _selected && MenuFocus.UsingGamepad;
            float goal = focused ? 1.1f : _hovered ? 1.06f : 1f;
            float s = Mathf.Lerp(target.localScale.x, goal, 1f - Mathf.Exp(-20f * Time.unscaledDeltaTime));
            target.localScale = new Vector3(s, s, 1f);
            if (_frame == null)
            {
                _frame = target.gameObject.AddComponent<Outline>();
                _frame.effectColor = new Color(1f, 0.95f, 0.6f, 1f);
                _frame.effectDistance = new Vector2(4f, -4f);
            }
            if (_frame.enabled != focused) _frame.enabled = focused;
        }
    }
}
