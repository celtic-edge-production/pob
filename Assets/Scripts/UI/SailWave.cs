using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>The wind in the sail of the title: its bottom edge swells, and folds of shadow run along it. The picture is cut in columns of one of its pixels.</summary>
    [RequireComponent(typeof(Image))]
    public class SailWave : BaseMeshEffect
    {
        /// <summary>How far the bottom goes down, in pixels of the picture.</summary>
        const float Swell = 5f;
        const float Pixel = MenuShip.Px, Step = 1f / 15f;

        float _next;

        void Update()
        {
            // like a drawn animation: a few pictures per second are enough
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + Step;
            if (graphic != null) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || graphic == null) return;
            var rect = graphic.rectTransform.rect;
            int columns = Mathf.RoundToInt(rect.width / Pixel);
            if (columns < 2) return;
            float t = Time.unscaledTime;
            vh.Clear();
            for (int i = 0; i < columns; i++)
            {
                float u = i / (float)columns, v = (i + 1f) / columns;
                // the two edges are held by the ropes
                float swell = Mathf.Round(Swell * Mathf.Sin((u + v) * 0.5f * Mathf.PI) * (1f + 0.5f * Mathf.Sin(t * 1.9f + i / 45f)));
                float shade = 1f - (Mathf.Sin(i / 16f - t * 2.2f) * 0.5f + 0.5f) * 0.1f;
                Color32 color = new Color(shade, shade, shade, 1f) * graphic.color;
                float left = rect.xMin + i * Pixel, right = left + Pixel, bottom = rect.yMin - Mathf.Max(0f, swell) * Pixel;
                int n = i * 4;
                vh.AddVert(new Vector3(left, bottom), color, new Vector2(u, 0f));
                vh.AddVert(new Vector3(left, rect.yMax), color, new Vector2(u, 1f));
                vh.AddVert(new Vector3(right, rect.yMax), color, new Vector2(v, 1f));
                vh.AddVert(new Vector3(right, bottom), color, new Vector2(v, 0f));
                vh.AddTriangle(n, n + 1, n + 2);
                vh.AddTriangle(n + 2, n + 3, n);
            }
        }
    }
}
