using System.Collections.Generic;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Chromas : remplacement exact de la palette des vêtements (le pack n'utilise qu'une dizaine de couleurs),
    /// ombres et reflets conservés. Les sprites recolorés sont générés à la demande puis mis en cache.
    /// Nécessite des textures lisibles (Read/Write activé par l'import automatique sur les personnages).
    /// </summary>
    public static class SkinPalette
    {
        static readonly Dictionary<(SpriteAnim, int, int), SpriteAnim> Anims = new Dictionary<(SpriteAnim, int, int), SpriteAnim>();
        static readonly Dictionary<(int, int, int), Sprite> Frames = new Dictionary<(int, int, int), Sprite>();
        static readonly Dictionary<(int, int), Dictionary<int, Color32>> Maps = new Dictionary<(int, int), Dictionary<int, Color32>>();
        static bool _warned;

        static GameDatabase Db => GameDatabase.I;

        public static SpriteAnim Get(int skin, int variant, AnimKey key) => Recolor(Db.Skin(skin).Get(key), skin, variant);

        public static Sprite Portrait(int skin, int variant)
        {
            var a = Get(skin, variant, AnimKey.Idle);
            return a != null && a.IsValid ? a.frames[0] : null;
        }

        public static SpriteAnim Recolor(SpriteAnim anim, int skin, int variant)
        {
            if (anim == null || !anim.IsValid) return anim;
            var map = Map(skin, variant);
            if (map == null) return anim;
            var key = (anim, skin, variant);
            if (Anims.TryGetValue(key, out var cached)) return cached;
            var frames = new Sprite[anim.frames.Length];
            for (int i = 0; i < frames.Length; i++) frames[i] = Frame(anim.frames[i], skin, variant, map);
            var result = new SpriteAnim { name = anim.name, frames = frames, fps = anim.fps, loop = anim.loop };
            Anims[key] = result;
            return result;
        }

        static int Pack(Color32 c) => (c.r << 16) | (c.g << 8) | c.b;

        static Dictionary<int, Color32> Map(int skin, int variant)
        {
            var v = Db.Variant(variant);
            if (v == null || v.targets == null || v.targets.Length == 0) return null;
            var mk = (skin, variant);
            if (Maps.TryGetValue(mk, out var m)) return m;
            m = new Dictionary<int, Color32>();
            var sd = Db.Skin(skin);
            int slots = Mathf.Min(sd.palette != null ? sd.palette.Length : 0, v.targets.Length);
            for (int s = 0; s < slots; s++)
            {
                var src = sd.palette[s].colors;
                if (src == null || src.Length == 0) continue;
                // référence = couleur la plus claire de l'emplacement
                Color32 refC = src[0];
                float refV = 0f;
                foreach (var c in src)
                {
                    Color.RGBToHSV(c, out _, out _, out float vv);
                    if (vv > refV) { refV = vv; refC = c; }
                }
                Color.RGBToHSV(refC, out _, out float refS, out _);
                Color.RGBToHSV(v.targets[s], out float th, out float ts, out float tv);
                foreach (var c in src)
                {
                    Color.RGBToHSV(c, out _, out float cs, out float cv);
                    float ns = refS > 0.05f ? Mathf.Clamp01(cs * ts / refS) : ts * 0.6f;
                    float nv = Mathf.Clamp01(cv * tv / Mathf.Max(refV, 0.05f));
                    Color32 o = Color.HSVToRGB(th, ns, nv);
                    m[Pack(c)] = o;
                }
            }
            Maps[mk] = m;
            return m;
        }

        static Sprite Frame(Sprite sprite, int skin, int variant, Dictionary<int, Color32> map)
        {
            if (sprite == null) return null;
            var key = (sprite.GetInstanceID(), skin, variant);
            if (Frames.TryGetValue(key, out var cached)) return cached;
            var tex = sprite.texture;
            if (!tex.isReadable)
            {
                if (!_warned) { _warned = true; Debug.LogWarning("[PirateBomb] Textures des personnages non lisibles : relance le setup (Read/Write) pour activer les chromas."); }
                return sprite;
            }
            Rect r = sprite.textureRect;
            int x = Mathf.RoundToInt(r.x), y = Mathf.RoundToInt(r.y), w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
            var src = tex.GetPixels(x, y, w, h);
            var px = new Color32[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                Color32 c = src[i];
                if (c.a > 0 && map.TryGetValue(Pack(c), out var n)) { n.a = c.a; c = n; }
                px[i] = c;
            }
            var nt = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = sprite.name + "_chroma" };
            nt.SetPixels32(px);
            nt.Apply(false, false);
            var pivot = new Vector2(sprite.pivot.x / w, sprite.pivot.y / h);
            var result = Sprite.Create(nt, new Rect(0, 0, w, h), pivot, sprite.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            result.name = sprite.name;
            Frames[key] = result;
            return result;
        }
    }
}
