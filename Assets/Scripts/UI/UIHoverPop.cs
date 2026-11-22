using UnityEngine;
using UnityEngine.EventSystems;

namespace PirateBomb
{
    /// <summary>Petit grossissement au survol des boutons.</summary>
    public class UIHoverPop : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public RectTransform target;
        float _goal = 1f;

        public void OnPointerEnter(PointerEventData e)
        {
            _goal = 1.06f;
            AudioFx.Play(GameDatabase.I.sfx.uiHover, 0.4f);
        }

        public void OnPointerExit(PointerEventData e) => _goal = 1f;

        void Update()
        {
            if (target == null) return;
            float s = Mathf.Lerp(target.localScale.x, _goal, 1f - Mathf.Exp(-20f * Time.unscaledDeltaTime));
            target.localScale = new Vector3(s, s, 1f);
        }
    }
}
