using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// A 1920 x 1080 page laid on the bottom of its parent (or in its middle, for a window) and scaled to fit in it, whatever the shape of the screen
    /// (16:9, 16:10 of the Steam Deck, ultra-wide). The scenery is drawn larger than the page to fill what is left.
    /// </summary>
    public class MenuStage : MonoBehaviour
    {
        public const float Width = 1920f, Height = 1080f;

        public static RectTransform Create(Transform parent, string name, bool centred = false)
        {
            var at = new Vector2(0.5f, centred ? 0.5f : 0f);
            var rt = UI.Rect(parent, name, at, at, Vector2.zero, new Vector2(Width, Height));
            rt.gameObject.AddComponent<MenuStage>().Fit();
            return rt;
        }

        void Update() => Fit();

        void Fit()
        {
            var parent = transform.parent as RectTransform;
            if (parent == null || parent.rect.width < 1f || parent.rect.height < 1f) return;
            float s = Mathf.Min(parent.rect.width / Width, parent.rect.height / Height);
            if (Mathf.Abs(transform.localScale.x - s) > 0.0001f) transform.localScale = new Vector3(s, s, 1f);
        }
    }
}
