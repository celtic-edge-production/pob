using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// A player at the top of the screen: the face of his character in a ring of his colour, then his score and his hearts on a plank, and his name
    /// under it. The pictures are those of Resources/Menu/Hud, one pixel being <see cref="Px"/> units.
    /// </summary>
    public class PlayerMedal
    {
        const float Px = 3f, Middle = Width * 0.5f, PlankY = 138f;

        /// <summary>Place of one player, and the height taken at the top of the screen.</summary>
        public const float Width = 210f, Step = 222f, Height = 206f;

        static readonly Color Lost = new Color(1f, 0.55f, 0.47f);

        public readonly PlayerState p;
        public readonly RectTransform rt;
        readonly Image _ring, _face, _plank, _bomb, _crown;
        readonly Image[] _hearts;
        readonly Text _name, _score;
        readonly Sprite _full, _empty, _wood, _woodYou;
        float _shown, _punch, _heartPunch;
        int _last = int.MinValue;

        public PlayerMedal(Transform parent, PlayerState player, int hearts, SpriteAnim bomb)
        {
            p = player;
            rt = UI.Rect(parent, "medal", new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(Width, Height));
            const float x = Middle - 66f, size = 132f; // the ring: 44 pixels
            MenuKit.Picture(rt, "ink", Art("rond_encre"), x, 24, size, size);
            _ring = MenuKit.Picture(rt, "ring", Art("rond_couleur"), x, 24, size, size);
            MenuKit.Picture(rt, "light", Art("rond_lumiere"), x, 24, size, size);
            _face = MenuKit.Picture(rt, "face", null, Middle - MedalFace.Width * Px * 0.5f, 0, MedalFace.Width * Px, MedalFace.Height * Px);
            _wood = Art("planche");
            _woodYou = Art("planche_toi");
            _plank = MenuKit.Picture(rt, "plank", _wood, Middle - 87f, PlankY, 174, 39);
            _score = MenuKit.Inked(MenuKit.Label(rt, "", 32, MenuKit.Cream, TextAnchor.MiddleCenter, Middle - 87f, PlankY - 2, 78, 39));
            _full = Art("coeur");
            _empty = Art("coeur_vide");
            _hearts = new Image[hearts];
            float step = Mathf.Min(30f, 90f / Mathf.Max(1, hearts));
            for (int i = 0; i < hearts; i++) _hearts[i] = Centred(MenuKit.Picture(rt, "heart", _full, Middle - 10f + i * step, PlankY + 6, 27, 27));
            _name = MenuKit.Inked(MenuKit.Label(rt, "", 26, MenuKit.Cream, TextAnchor.MiddleCenter, Middle - 104f, PlankY + 38, 208, 32), 5f);
            _name.verticalOverflow = VerticalWrapMode.Truncate;
            _name.resizeTextForBestFit = true;
            _name.resizeTextMinSize = 14;
            _name.resizeTextMaxSize = 26;
            // a lot of empty space around it in its picture: the bomb itself is a third of this
            _bomb = Centred(MenuKit.Picture(rt, "bomb", bomb != null && bomb.IsValid ? bomb.frames[0] : null, Middle - 28f, -34, 192, 216));
            _bomb.preserveAspect = true;
            _crown = Centred(MenuKit.Picture(rt, "crown", GameDatabase.I.crown, Middle - 21f, -6, 42, 30));
            _crown.preserveAspect = true;
            _shown = p.Score.Value;
        }

        /// <summary>Only the face in its ring, 88 units wide, around this place of its parent.</summary>
        public static void Small(Transform parent, int skin, int variant, Color color, float x, float y)
        {
            const float px = 2f, half = 22f * px;
            MenuKit.Picture(parent, "ink", Art("rond_encre"), x - half, y - half, half * 2f, half * 2f);
            MenuKit.Picture(parent, "ring", Art("rond_couleur"), x - half, y - half, half * 2f, half * 2f).color = color;
            MenuKit.Picture(parent, "light", Art("rond_lumiere"), x - half, y - half, half * 2f, half * 2f);
            MenuKit.Picture(parent, "face", MedalFace.Of(skin, variant), x - 30f * px, y - 30f * px, MedalFace.Width * px, MedalFace.Height * px).color = GameDatabase.I.Variant(variant).tint;
        }

        static Sprite Art(string name) => MenuKit.Art("Hud/" + name);

        /// <summary>Held by its middle, to grow and to turn in place.</summary>
        static Image Centred(Image img)
        {
            var r = img.rectTransform;
            r.anchoredPosition += Vector2.Scale(r.sizeDelta, new Vector2(0.5f, 0.5f) - r.pivot);
            r.pivot = new Vector2(0.5f, 0.5f);
            return img;
        }

        /// <summary>His hearts changed.</summary>
        public void HeartPop() => _heartPunch = 1f;

        /// <param name="leads">Has the best score, and somebody has less.</param>
        public void Update(bool leads)
        {
            float dt = Time.unscaledDeltaTime, now = Time.unscaledTime;
            var db = GameDatabase.I;
            if (_name.text != p.Name) _name.text = p.Name;
            // a little lighter than the ring, to be read on any scenery
            _name.color = Color.Lerp(p.Color, Color.white, 0.15f);
            _ring.color = p.Color;
            _face.sprite = MedalFace.Of(p.Skin.Value, p.Variant.Value);
            _face.enabled = _face.sprite != null;
            _face.color = db.Variant(p.Variant.Value).tint;
            _plank.sprite = p.IsYou ? _woodYou : _wood;

            int score = p.Score.Value;
            if (_last != int.MinValue && score != _last) _punch = 1f;
            _last = score;
            _shown = Mathf.MoveTowards(_shown, score, dt * 40f);
            string text = Mathf.RoundToInt(_shown).ToString();
            if (_score.text != text) _score.text = text;
            _score.color = score <= 20 ? Color.Lerp(MenuKit.Cream, Lost, Mathf.PingPong(now * 3f, 1f)) : MenuKit.Cream;
            _punch = Mathf.MoveTowards(_punch, 0, dt * 3f);
            _score.rectTransform.localScale = Vector3.one * (1f + _punch * 0.4f);

            _heartPunch = Mathf.MoveTowards(_heartPunch, 0, dt * 3f);
            for (int i = 0; i < _hearts.Length; i++)
            {
                _hearts[i].sprite = i < p.Hearts.Value ? _full : _empty;
                _hearts[i].rectTransform.localScale = Vector3.one * (1f + _heartPunch * 0.5f);
            }

            bool owner = p.IsBombOwner;
            _bomb.enabled = _bomb.sprite != null && (p.IsHolder || owner);
            _bomb.color = owner ? new Color(1f, 1f, 1f, 0.45f + 0.55f * Mathf.PingPong(now * 3f, 1f)) : Color.white;
            if (_bomb.enabled) _bomb.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(now * 12f) * 10f);
            _crown.enabled = leads && _crown.sprite != null;
        }
    }

    /// <summary>
    /// The face of a character, cut out of his first idle picture to fit in the ring of a <see cref="PlayerMedal"/>: the head may stand out of the
    /// top of the ring, the rest stays inside. Needs readable textures, like <see cref="SkinPalette"/>.
    /// </summary>
    public static class MedalFace
    {
        /// <summary>Size of the picture, and the ring in it: its centre and the radius of its inside.</summary>
        public const int Width = 60, Height = 54;
        const int CentreX = 30, CentreY = 30;
        const float Inside = 17f;

        /// <summary>In pixels from the top left corner of the body, looking to the right.</summary>
        struct Cut
        {
            public int left, right, middle, chin;
            public bool whole; // nothing stands out of the ring

            public Cut(int left, int right, int middle, int chin, bool whole = false)
            {
                this.left = left;
                this.right = right;
                this.middle = middle;
                this.chin = chin;
                this.whole = whole;
            }
        }

        // by hand, by name of the asset: a hat, a bag or an arm beside the head would move an automatic framing
        static readonly Dictionary<string, Cut> Cuts = new Dictionary<string, Cut>
        {
            { "1-Player-Bomb Guy", new Cut(13, 48, 33, 31) },
            { "2-Enemy-Bald Pirate", new Cut(6, 40, 23, 34) },
            { "3-Enemy-Cucumber", new Cut(4, 31, 18, 28) },
            { "4-Enemy-Big Guy", new Cut(13, 45, 29, 35) },
            { "5-Enemy-Captain", new Cut(4, 48, 27, 36) },
            { "6-Enemy-Whale", new Cut(0, 999, 47, 29, true) }, // all face: like at a porthole
        };

        static readonly Dictionary<Sprite, Sprite> Known = new Dictionary<Sprite, Sprite>();

        public static Sprite Of(int skin, int variant)
        {
            var anim = SkinPalette.Get(skin, variant, AnimKey.Idle);
            if (anim == null || !anim.IsValid) return null;
            var source = anim.frames[0];
            // made while playing: it can be gone after a change of scene
            if (Known.TryGetValue(source, out var face) && face != null) return face;
            if (!source.texture.isReadable) return null;
            return Known[source] = Make(source, SkinBody.Of(anim), GameDatabase.I.Skin(skin));
        }

        static Sprite Make(Sprite source, RectInt body, SkinData skin)
        {
            if (!Cuts.TryGetValue(skin.name, out var cut)) cut = new Cut(0, 999, body.width / 2, Mathf.Min(body.height, 32), true);
            var pixels = source.texture.GetPixels32();
            int row = source.texture.width, x0 = Mathf.RoundToInt(source.rect.x) + body.x, top = Mathf.RoundToInt(source.rect.y) + body.y + body.height - 1;
            int moveX = CentreX - cut.middle, moveY = CentreY + 10 - cut.chin;
            var face = new Color32[Width * Height];
            for (int y = 0; y < body.height; y++)
                for (int x = 0; x < body.width; x++)
                {
                    int toX = x + moveX, toY = y + moveY;
                    if (toX < 0 || toX >= Width || toY < 0 || toY >= Height) continue;
                    if (y < cut.chin && (x < cut.left || x > cut.right)) continue;
                    if (cut.whole || y >= cut.chin || toY > CentreY + 2)
                    {
                        float dx = toX - CentreX + 0.5f, dy = toY - CentreY + 0.5f;
                        if (dx * dx + dy * dy >= Inside * Inside) continue;
                    }
                    face[(Height - 1 - toY) * Width + toX] = pixels[(top - y) * row + x0 + (skin.facesRight ? x : body.width - 1 - x)];
                }
            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = skin.name + "_face" };
            tex.SetPixels32(face);
            tex.Apply(false, false);
            return Sprite.Create(tex, new Rect(0, 0, Width, Height), new Vector2(0.5f, 0.5f), 64f, 0, SpriteMeshType.FullRect);
        }
    }
}
