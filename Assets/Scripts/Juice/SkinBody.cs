using System.Collections.Generic;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Where a character is in its own pictures: they all have some empty space around it, and not the same for each.
    /// Needs readable textures, like <see cref="SkinPalette"/>.
    /// </summary>
    public static class SkinBody
    {
        static readonly Dictionary<SpriteAnim, RectInt> Known = new Dictionary<SpriteAnim, RectInt>();

        /// <summary>What the character covers in the first picture of the animation (it moves around that), in pixels, from the bottom left corner.</summary>
        public static RectInt Of(SpriteAnim anim)
        {
            if (Known.TryGetValue(anim, out var body)) return body;
            var sprite = anim.frames[0];
            Rect r = sprite.rect;
            int x0 = Mathf.RoundToInt(r.x), y0 = Mathf.RoundToInt(r.y), w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
            body = new RectInt(0, 0, w, h);
            if (sprite.texture.isReadable)
            {
                var pixels = sprite.texture.GetPixels32();
                int row = sprite.texture.width, left = w, bottom = h, right = -1, top = -1;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        if (pixels[(y0 + y) * row + x0 + x].a == 0) continue;
                        left = Mathf.Min(left, x);
                        right = Mathf.Max(right, x);
                        bottom = Mathf.Min(bottom, y);
                        top = y;
                    }
                if (right >= 0) body = new RectInt(left, bottom, right - left + 1, top - bottom + 1);
            }
            return Known[anim] = body;
        }
    }
}
