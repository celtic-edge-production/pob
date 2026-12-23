using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The scene of the credits: the bomb nobody wants. The names are written on the sail and change each time the bomb does.
    /// Everything is computed from the time since the beginning (<see cref="Evaluate"/>): speeding up, waiting and skipping are only a
    /// matter of which time is asked for. Positions are in pixels of the drawing (a page of 480 x 270), from the top left corner.
    /// </summary>
    public class CreditsFilm : MonoBehaviour
    {
        public const float Length = 25.6f;
        const float Boom = 16.6f, Blackened = Boom + 0.07f, Swallow = 14.5f, SecondBomb = 20.35f;

        /// <summary>One pixel of the drawing, in units of the menu's page.</summary>
        public const float P = 4f;
        const float PageWidth = 480f, Floor = 231f, Middle = 236f;
        /// <summary>Out of the screen, on the left (the opposite: on the right), however wide it is.</summary>
        const float Out = -1000f;

        /// <summary>Where the round closes at the end: on Bomb Guy and his bomb. In units of the menu's page.</summary>
        public static readonly Vector2 LastLook = new Vector2(77f * P, 200f * P), FirstLook = new Vector2(240f * P, 166f * P);

        // ---------------------------------------------------------------- The crew

        class Move
        {
            public float from, to, x0, x1;
            public string anim;
            /// <summary>1: looks to the right. Once: played one time, and held on its last picture.</summary>
            public int look;
            public bool once;
        }

        /// <summary>One of the pirates: a sheet with all his pictures (looking to the right), another one covered in soot, and what he does.</summary>
        class Pirate
        {
            public string sheet;
            public int width, height, columns = 20, rows;
            public float jump = 40f;
            public Dictionary<string, (int first, int count)> anims;
            public Move[] moves;

            public Texture clean, soot;
            public RawImage image;
            public Image bubble;
        }

        static Move M(float from, float to, float x0, float x1, string anim, int look, bool once = false)
            => new Move { from = from, to = to, x0 = x0, x1 = x1, anim = anim, look = look, once = once || anim == "hit" };

        readonly Pirate _captain = new Pirate
        {
            sheet = "cap", width = 80, height = 72, rows = 4,
            anims = new Dictionary<string, (int, int)> { ["idle"] = (0, 32), ["run"] = (32, 14), ["scare"] = (46, 12), ["hit"] = (58, 8) },
            moves = new[]
            {
                M(9.5f, 10.5f, -Out, 387, "run", -1), M(10.5f, 11.05f, 387, 387, "idle", -1), M(11.05f, 11.6f, 387, 267, "scare", -1),
                M(11.6f, 12.9f, 267, -Out, "scare", 1), M(15.3f, 16.1f, -Out, 337, "run", -1), M(16.1f, Boom, 337, 337, "idle", -1),
                M(Boom, 17.3f, 337, 349, "hit", -1), M(17.3f, 21.15f, 349, 349, "idle", -1), M(21.15f, 22.2f, 349, -Out, "scare", 1),
            },
        };

        readonly Pirate _bald = new Pirate
        {
            sheet = "bald", width = 63, height = 67, rows = 4, jump = 45f,
            anims = new Dictionary<string, (int, int)> { ["idle"] = (0, 34), ["run"] = (34, 14), ["kick"] = (48, 12), ["hit"] = (60, 8) },
            moves = new[]
            {
                M(2.7f, 3.35f, Out, 95, "run", 1), M(3.35f, 3.95f, 95, 95, "idle", 1), M(3.95f, 4.55f, 95, 95, "kick", 1, true),
                M(4.55f, 5f, 95, 95, "idle", 1), M(5f, 5.8f, 95, Out, "run", -1), M(15f, 15.8f, Out, 117, "run", 1), M(15.8f, Boom, 117, 117, "idle", 1),
                M(Boom, 17.3f, 117, 127, "hit", 1), M(17.3f, 21.25f, 127, 127, "idle", 1), M(21.25f, 22.7f, 127, -Out, "run", 1),
            },
        };

        readonly Pirate _cucumber = new Pirate
        {
            sheet = "cuc", width = 64, height = 68, rows = 4,
            anims = new Dictionary<string, (int, int)> { ["idle"] = (0, 36), ["run"] = (36, 12), ["blow"] = (48, 11), ["hit"] = (59, 8) },
            moves = new[]
            {
                M(6.3f, 7.3f, Out, 170, "run", 1), M(7.3f, 8.55f, 170, 170, "idle", 1), M(8.55f, 9.25f, 170, 170, "blow", 1, true),
                M(9.25f, 10.75f, 170, 170, "idle", 1), M(10.75f, 11.75f, 170, Out, "run", -1), M(15.2f, 16.1f, Out, 164, "run", 1),
                M(16.1f, Boom, 164, 164, "idle", 1), M(Boom, 17.3f, 164, 170, "hit", 1), M(17.3f, 21.3f, 170, 170, "idle", 1), M(21.3f, 22.65f, 170, -Out, "run", 1),
            },
        };

        readonly Pirate _bigGuy = new Pirate
        {
            sheet = "big", width = 77, height = 74, rows = 5,
            anims = new Dictionary<string, (int, int)>
            {
                ["idle"] = (0, 38), ["run"] = (38, 16), ["pick"] = (54, 8), ["hold"] = (62, 1), ["carry"] = (63, 16), ["throw"] = (79, 11), ["hit"] = (90, 8),
            },
            moves = new[]
            {
                M(2.4f, 3.6f, -Out, 314, "run", -1), M(3.6f, 4.75f, 314, 314, "idle", -1), M(4.75f, 5.15f, 314, 314, "pick", -1, true),
                M(5.15f, 5.75f, 314, 314, "hold", -1), M(5.75f, 6.2f, 314, 364, "carry", 1), M(6.2f, 6.75f, 364, 294, "carry", -1),
                M(6.75f, 7.1f, 294, 320, "carry", 1), M(7.1f, 7.65f, 320, 320, "throw", -1, true), M(7.65f, 10.75f, 320, 320, "idle", -1),
                M(10.75f, 11.9f, 320, -Out, "run", 1), M(15.05f, 15.8f, -Out, 380, "run", -1), M(15.8f, Boom, 380, 380, "idle", -1),
                M(Boom, 17.3f, 380, 394, "hit", -1), M(17.3f, 21.2f, 394, 394, "idle", -1), M(21.2f, 22.2f, 394, -Out, "run", 1),
            },
        };

        readonly Pirate _bombGuy = new Pirate
        {
            sheet = "guy", width = 58, height = 58, rows = 3,
            anims = new Dictionary<string, (int, int)> { ["idle"] = (0, 26), ["run"] = (26, 14), ["hit"] = (40, 8) },
            moves = new[]
            {
                M(0f, 1.3f, Out, 122, "run", 1), M(1.3f, 2.1f, 122, 122, "idle", 1), M(2.1f, 2.95f, 122, Out, "run", -1), M(14.9f, 15.5f, Out, 59, "run", 1),
                M(15.5f, Boom, 59, 59, "idle", 1), M(Boom, 17.3f, 59, 59, "hit", 1), M(17.3f, 99f, 59, 59, "idle", 1),
            },
        };

        readonly Pirate _whale = new Pirate
        {
            sheet = "whale", width = 68, height = 46, rows = 6, jump = 49f,
            anims = new Dictionary<string, (int, int)> { ["idle"] = (0, 44), ["run"] = (44, 14), ["eat"] = (58, 10), ["hit"] = (68, 7), ["hot"] = (75, 44) },
            moves = new[]
            {
                M(11.9f, 13.7f, -Out, 255, "run", -1), M(13.7f, 14.25f, 255, 255, "idle", -1), M(14.25f, 14.8f, 255, Middle, "eat", -1, true),
                M(14.8f, Boom, Middle, Middle, "idle", -1), M(Boom, 17.3f, Middle, 240, "hit", -1), M(17.3f, 21.35f, 240, 240, "idle", -1),
                M(21.35f, 22.7f, 240, -Out, "run", 1),
            },
        };

        /// <summary>From the back to the front.</summary>
        Pirate[] _crew;

        (Pirate who, float from, float to, bool question)[] _bubbles;

        // where dust rises: when, x, feet
        static readonly (float at, float x, float y)[] Dust = { (1.98f, 165, Floor), (7.95f, 207, Floor), (8.95f, 204, Floor - 24f), (20.85f, 98, Floor) };

        // ---------------------------------------------------------------- Building

        static GameDatabase Db => GameDatabase.I;
        static Texture2D Load(string name) => Resources.Load<Texture2D>("Menu/Credits/" + name);

        RectTransform _stage, _ship, _sailRoot, _ropes;
        RectTransform[] _banks, _clouds, _glints;
        RectTransform _sea;
        Image[] _glintImages, _shards, _dust;
        SpriteAnim _glint, _flagAnim;
        Image _flag, _flash, _boom;
        RawImage _hull, _barrel, _green, _red, _blue, _cannon;
        Texture _hullClean, _hullBurnt, _bombHot;
        CreditsSail _sail;
        RectTransform _page;
        RectTransform[] _cards;
        Image _bombBehind, _bombFront;
        RawImage _bombRed;
        RawImage[] _smoke, _steam;
        float[] _seeds;

        /// <param name="stage">A page of 1920 x 1080 (<see cref="MenuStage"/>); the scenery goes beyond it.</param>
        public static CreditsFilm Create(RectTransform stage)
        {
            var root = MenuKit.Group(stage, "film", 0, 0, MenuStage.Width, MenuStage.Height);
            var f = root.gameObject.AddComponent<CreditsFilm>();
            f._stage = stage;
            f.Build(root);
            f.Evaluate(0f);
            return f;
        }

        static RawImage Raw(Transform parent, string name, Texture texture)
        {
            var rt = MenuKit.Group(parent, name, 0, 0, 0, 0);
            rt.pivot = new Vector2(0.5f, 0f);
            var r = rt.gameObject.AddComponent<RawImage>();
            r.texture = texture;
            r.raycastTarget = false;
            r.enabled = texture != null;
            return r;
        }

        /// <summary>A whole picture, standing at (x, foot).</summary>
        static RawImage Thing(Transform parent, string name, float x, float foot)
        {
            var r = Raw(parent, name, Load(name));
            if (r.texture == null) return r;
            // held by its middle, to turn in the air
            r.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            r.rectTransform.sizeDelta = new Vector2(r.texture.width, r.texture.height) * P;
            Lay(r, x, foot, 0f);
            return r;
        }

        static void Lay(RawImage r, float x, float foot, float angle)
        {
            r.rectTransform.anchoredPosition = new Vector2(Mathf.Round(x * P), -Mathf.Round(foot * P) + r.rectTransform.sizeDelta.y * 0.5f);
            r.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        static Image Blank(Transform parent, string name)
        {
            var i = MenuKit.Picture(parent, name, null, 0, 0, 0, 0);
            i.rectTransform.pivot = new Vector2(0.5f, 0f);
            return i;
        }

        /// <summary>Shows this picture standing at (x, foot); null hides it.</summary>
        static void Stand(Image image, Sprite sprite, float x, float foot, float scale = P)
        {
            image.enabled = sprite != null;
            if (sprite == null) return;
            image.sprite = sprite;
            image.rectTransform.sizeDelta = sprite.rect.size * scale;
            image.rectTransform.anchoredPosition = new Vector2(Mathf.Round(x * P), -Mathf.Round(foot * P));
        }

        void Build(RectTransform root)
        {
            _crew = new[] { _captain, _bald, _cucumber, _bigGuy, _bombGuy, _whale };
            _bubbles = new[]
            {
                (_bald, 3.35f, 3.95f, true), (_bigGuy, 5.2f, 5.75f, false), (_cucumber, 7.5f, 8.2f, false), (_cucumber, 10.35f, 10.75f, false),
                (_bigGuy, 10.35f, 10.75f, false), (_captain, 10.55f, 11.05f, false), (_whale, 13.7f, 14.2f, true), (_bald, 15.85f, 16.45f, true),
                (_bigGuy, 15.95f, 16.5f, true), (_bald, 20.95f, 21.25f, false), (_bigGuy, 20.95f, 21.2f, false), (_cucumber, 20.95f, 21.3f, false),
                (_captain, 20.95f, 21.15f, false), (_whale, 21f, 21.35f, false), (_bombGuy, 23.75f, 24.75f, false),
            };
            BuildSky(root);
            _ship = MenuKit.Group(root, "ship", 0, 0, MenuStage.Width, MenuStage.Height);
            _flagAnim = MenuKit.Sheet("flag", 9, 10f);
            _flag = Blank(_ship, "flag");
            _red = Thing(_ship, "bottle_red", 379, 186);
            _blue = Thing(_ship, "bottle_blue", 397, 186);
            // wider and taller than the page, for the other shapes of screen: the page is in its middle, at the bottom
            _hullClean = Load("ship");
            _hullBurnt = Load("ship_burnt");
            _hull = Raw(_ship, "hull", _hullClean);
            if (_hullClean != null)
            {
                _hull.rectTransform.sizeDelta = new Vector2(_hullClean.width, _hullClean.height) * P;
                _hull.rectTransform.anchoredPosition = new Vector2(PageWidth * 0.5f * P, -MenuStage.Height);
            }
            _barrel = Thing(_ship, "barrel", 22, Floor);
            _green = Thing(_ship, "bottle_green", 23, Floor - 44f);
            _cannon = Thing(_ship, "cannon", 440, Floor);
            _shards = new Image[12];
            var glass = new[] { new Color(0.37f, 0.55f, 0.5f), new Color(0.59f, 0.77f, 0.7f), new Color(0.23f, 0.36f, 0.35f) };
            for (int i = 0; i < _shards.Length; i++)
            {
                float size = i % 3 == 0 ? 2f * P : P;
                _shards[i] = MenuKit.Block(_ship, "shard", glass[i % glass.Length], 0, 0, size, size);
            }
            BuildSail();

            // the bomb is behind Bomb Guy when it leaves his bag, and in front of Big Guy when he holds it
            foreach (var p in _crew)
            {
                if (p == _bombGuy) _bombBehind = Blank(_ship, "bomb-behind");
                p.clean = Load(p.sheet);
                p.soot = Load(p.sheet + "_soot");
                p.image = Raw(_ship, p.sheet, p.clean);
            }
            _bombFront = Blank(_ship, "bomb");
            _bombHot = Load("bomb_hot");
            _bombRed = Raw(_ship, "bomb-red", _bombHot);
            foreach (var p in _crew) p.bubble = Blank(_ship, "bubble");
            _dust = new Image[Dust.Length];
            for (int i = 0; i < _dust.Length; i++) _dust[i] = Blank(_ship, "dust");
            _boom = Blank(_ship, "explosion");
            var balls = Load("smoke");
            _smoke = new RawImage[46];
            for (int i = 0; i < _smoke.Length; i++) _smoke[i] = Raw(_ship, "smoke", balls);
            _steam = new RawImage[4];
            for (int i = 0; i < _steam.Length; i++) _steam[i] = Raw(_ship, "steam", balls);
            // always the same numbers: the scene must look the same each time
            var random = new System.Random(9);
            _seeds = new float[_smoke.Length * 5];
            for (int i = 0; i < _seeds.Length; i++) _seeds[i] = (float)random.NextDouble();
            _flash = MenuKit.Block(root, "flash", Color.white, -2000, -2000, 6000, 5000);
        }

        void BuildSky(RectTransform root)
        {
            MenuKit.Picture(root, "sky", MenuKit.Art("voyage_sky"), -2000, -80, 6000, 944);
            _banks = new RectTransform[4];
            var bank = MenuKit.Art("voyage_clouds");
            for (int i = 0; i < _banks.Length; i++) _banks[i] = MenuKit.Picture(root, "bank", bank, 0, 0, 448 * P, 75 * P).rectTransform;
            _clouds = new RectTransform[3];
            for (int i = 0; i < _clouds.Length; i++)
            {
                var art = MenuKit.Art("cloud_" + i);
                // these pictures are drawn with blocks of 2 x 2
                var size = art != null ? art.rect.size * (P * 0.5f) : Vector2.zero;
                _clouds[i] = MenuKit.Picture(root, "cloud", art, 0, 0, size.x, size.y).rectTransform;
            }
            _sea = MenuKit.Block(root, "sea", new Color(141 / 255f, 167 / 255f, 205 / 255f), -2000, 0, 6000, 60 * P).rectTransform;
            MenuKit.Block(_sea, "foam", Color.white, 0, 0, 6000, P);
            _glint = MenuKit.Sheet("reflect_big", 4, 8f);
            _glintImages = new Image[8];
            _glints = new RectTransform[_glintImages.Length];
            for (int i = 0; i < _glints.Length; i++)
            {
                _glintImages[i] = MenuKit.Picture(root, "glint", null, 0, 0, 170 * P, 10 * P);
                _glints[i] = _glintImages[i].rectTransform;
            }
        }

        const float SailX = 124f, SailY = 39f, SailWidth = CreditsSail.Columns * P, SailHeight = CreditsSail.Rows * P;

        void BuildSail()
        {
            var ropes = Raw(_ship, "ropes", Load("ropes"));
            _ropes = ropes.rectTransform;
            _ropes.pivot = new Vector2(0f, 1f);
            _ropes.sizeDelta = new Vector2(280, 68) * P;
            _sailRoot = MenuKit.Group(_ship, "sail", SailX * P, SailY * P, SailWidth, SailHeight);
            var cloth = MenuKit.Group(_sailRoot, "cloth", 0, 0, SailWidth, SailHeight);
            _sail = cloth.gameObject.AddComponent<CreditsSail>();
            _sail.raycastTarget = false;
            _sail.texture = Load("sail");
            _sail.pixel = P;
            // a card goes out at the top of the cloth while the next one comes in at the bottom
            var window = MenuKit.Group(_sailRoot, "window", 0, 0, SailWidth, SailHeight);
            window.gameObject.AddComponent<RectMask2D>();
            _page = MenuKit.Group(window, "page", 0, 0, SailWidth, SailHeight);
            _cards = new RectTransform[CreditsText.Cards.Length];
            for (int i = 0; i < _cards.Length; i++) _cards[i] = BuildCard(CreditsText.Cards[i]);
            var yard = Raw(_sailRoot, "yard", Load("yard"));
            yard.rectTransform.pivot = new Vector2(0f, 1f);
            yard.rectTransform.sizeDelta = new Vector2(264, 16) * P;
            yard.rectTransform.anchoredPosition = new Vector2(-15, 10) * P;
        }

        RectTransform BuildCard(CreditsText.Card card)
        {
            const float leading = 1.32f;
            var group = MenuKit.Group(_page, "card", 0, 0, SailWidth, SailHeight);
            var lines = new List<(string text, int size, bool name)>();
            if (!string.IsNullOrEmpty(card.title)) lines.Add((Loc.Or(card.title, card.title), 40, false));
            int count = card.names != null ? card.names.Length : 0;
            for (int i = 0; i < count; i++) lines.Add((Loc.Or(card.names[i], card.names[i]), card.size > 0 ? card.size : count == 1 ? 72 : count == 2 ? 64 : 58, true));
            if (!string.IsNullOrEmpty(card.note)) lines.Add((Loc.Or(card.note, card.note), count > 0 && card.title == null ? 40 : 37, false));
            float height = 0f;
            foreach (var l in lines) height += l.size * leading;
            float y = (SailHeight - height) * 0.5f;
            foreach (var l in lines)
            {
                var text = MenuKit.Label(group, l.text, l.size, l.name ? MenuKit.Ink : new Color(122 / 255f, 84 / 255f, 72 / 255f), TextAnchor.MiddleCenter,
                    40, y, SailWidth - 80, l.size * leading, l.name);
                // a long name gets smaller instead of leaving the sail
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Truncate;
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 18;
                text.resizeTextMaxSize = l.size;
                y += l.size * leading;
            }
            return group;
        }

        // ---------------------------------------------------------------- The scene at a given time

        static float Ease(float u)
        {
            u = Mathf.Clamp01(u);
            return u * u * (3f - 2f * u);
        }

        /// <summary>A throw: from one place to another in a curve of this height. 0 at the beginning, 1 at the end.</summary>
        static Vector2 Arc(float u, float x0, float y0, float x1, float y1, float height)
            => new Vector2(x0 + (x1 - x0) * u, y0 + (y1 - y0) * u + 4f * height * u * (1f - u));

        /// <summary>One bounce of this height, which lasts <paramref name="duration"/>.</summary>
        static float Hop(float t, float height, float duration)
        {
            float u = t / duration;
            return u < 0f || u >= 1f ? 0f : 4f * height * u * (1f - u);
        }

        static Move Now(Pirate p, float t)
        {
            foreach (var m in p.moves) if (t >= m.from && t < m.to) return m;
            return null;
        }

        /// <summary>Half of what the screen shows, in pixels of the drawing (wider than the page on some screens).</summary>
        float HalfScreen()
        {
            var screen = _stage.parent as RectTransform;
            float scale = _stage.localScale.x;
            float half = screen != null && scale > 0.001f ? screen.rect.width / scale * 0.5f / P : 0f;
            return Mathf.Max(PageWidth * 0.5f, half);
        }

        float At(Pirate p, float x)
        {
            float away = HalfScreen() + p.width * 0.5f + 6f, middle = PageWidth * 0.5f;
            return x <= Out ? middle - away : x >= -Out ? middle + away : x;
        }

        float Where(Pirate p, Move m, float t)
        {
            float u = (t - m.from) / (m.to - m.from);
            if (m.anim == "hit") u = 1f - (1f - u) * (1f - u) * (1f - u);
            float x0 = At(p, m.x0);
            return x0 + (At(p, m.x1) - x0) * u;
        }

        public void Evaluate(float t)
        {
            float since = t - Boom;
            bool dirty = t >= Blackened;
            float quake = since >= 0f && since < 0.7f ? 5.4f * (1f - since / 0.7f) : 0f;
            _ship.anchoredPosition = new Vector2(Mathf.Round(quake * Mathf.Sin(t * 90f)), Mathf.Round(quake * Mathf.Cos(t * 73f))) * P;
            Sky(t);
            Sail(t, dirty);
            Things(t, since, dirty);
            foreach (var p in _crew) Show(p, t, since, dirty);
            Bubbles(t);
            Bomb(t);
            for (int i = 0; i < Dust.Length; i++)
                Stand(_dust[i], Frame(Db.fx.jumpDust, t - Dust[i].at, 16f, true), Dust[i].x, Dust[i].y);
            Explosion(t, since);
        }

        /// <summary>Picture of an animation this long after its beginning (null before it, and after its end if it plays <paramref name="once"/>).</summary>
        static Sprite Frame(SpriteAnim anim, float since, float fps, bool once, bool hold = false)
        {
            if (anim == null || !anim.IsValid || since < 0f) return null;
            int i = (int)(since * fps);
            if (once && i >= anim.frames.Length) return hold ? anim.frames[anim.frames.Length - 1] : null;
            return anim.frames[i % anim.frames.Length];
        }

        void Sky(float t)
        {
            float sea = 163f + Mathf.Round(Mathf.Sin(t * 1.4f));
            _sea.anchoredPosition = new Vector2(-2000, -sea * P);
            float shift = Mathf.Repeat(-t * 7.3f, 448f);
            for (int i = 0; i < _banks.Length; i++) _banks[i].anchoredPosition = new Vector2(Mathf.Round((shift + (i - 2) * 448f) * P), -(sea - 71f) * P);
            var clouds = new (float x, float y, float speed)[] { (60, 40, 9), (327, 63, 13), (460, 30, 7) };
            for (int i = 0; i < _clouds.Length; i++)
                _clouds[i].anchoredPosition = new Vector2(Mathf.Round((Mathf.Repeat(clouds[i].x - t * clouds[i].speed + 300f, 1000f) - 300f) * P), -clouds[i].y * P);
            for (int i = 0; i < _glints.Length; i++)
            {
                _glintImages[i].sprite = Frame(_glint, t + i * 0.25f, 8f, false);
                _glintImages[i].enabled = _glintImages[i].sprite != null;
                _glints[i].anchoredPosition = new Vector2(Mathf.Round((Mathf.Repeat(i * 110f - t * 20f, 880f) - 250f) * P), -(sea + 6f + i % 2 * 11f) * P);
            }
        }

        void Sail(float t, bool dirty)
        {
            float roll = Mathf.Round(0.67f * Mathf.Sin(t * 1.4f + 1f));
            float sag = 2.4f + (t >= Boom ? 9f * Mathf.Exp(-3f * (t - Boom)) : 0f);
            _sailRoot.anchoredPosition = new Vector2(SailX, -SailY - roll) * P;
            _ropes.anchoredPosition = new Vector2(100f, -123f - roll) * P;
            _sail.Set(t, sag, dirty);
            // the names move with the cloth, but in one piece: they stay easy to read
            _page.anchoredPosition = new Vector2(0, -P * Mathf.Max(0f, Mathf.Round(sag * 0.45f * (1f + 0.55f * Mathf.Sin(t * 2.1f + 2.3f)))));
            const float turn = 0.28f;
            var cards = CreditsText.Cards;
            for (int i = 0; i < cards.Length; i++)
            {
                float from = cards[i].at, to = i + 1 < cards.Length ? cards[i + 1].at : 999f;
                bool on = t >= from && t < to + turn;
                if (_cards[i].gameObject.activeSelf != on) _cards[i].gameObject.SetActive(on);
                if (!on) continue;
                float y = 0f;
                if (t >= to) { float u = 1f - (t - to) / turn; y = SailHeight * (1f - u * u); }
                else if (i > 0 && t < from + turn) { float u = 1f - (t - from) / turn; y = -SailHeight * u * u; }
                _cards[i].anchoredPosition = new Vector2(0, Mathf.Round(y));
            }
        }

        static readonly Color Sooty = new Color(0.7f, 0.68f, 0.72f);

        void Things(float t, float since, bool dirty)
        {
            bool after = since >= 0f;
            var tint = dirty ? Sooty : Color.white;
            _hull.texture = dirty ? _hullBurnt : _hullClean;
            Stand(_flag, Frame(_flagAnim, t, dirty && since < 1.5f ? 16f : 10f, false), 400, 196, P * 0.5f);
            _flag.color = tint;
            _barrel.color = _cannon.color = tint;
            // the barrel turns in the air and falls back behind Bomb Guy
            Lay(_barrel, 22f + (since > 0.85f ? 4f : 0f), Floor - Hop(since, 52f, 0.85f) - Hop(since - 0.85f, 9f, 0.3f),
                after && since < 0.85f ? 14f * Mathf.Sin(since * 9f) : 0f);
            Lay(_cannon, 440f + (after ? 5f * Mathf.Min(1f, since / 0.4f) : 0f), Floor - Hop(since, 16f, 0.4f) - Hop(since - 0.4f, 4f, 0.18f), 0f);
            // the green bottle breaks on the deck, the others fall overboard
            const float broken = 0.975f;
            _green.enabled = since < broken && _green.texture != null;
            if (after) Lay(_green, 23f + 46f * since, 170f - 230f * since + 300f * since * since, -700f * since);
            else Lay(_green, 23f, Floor - 44f, 0f);
            Overboard(_red, 379f, 34f, -500f, since);
            Overboard(_blue, 397f, 22f, -380f, since);
            for (int i = 0; i < _shards.Length; i++)
            {
                float w = since - broken;
                float x = 80f + (_seeds[i] - 0.5f) * 84f * w, y = Floor - 1f - (40f + 75f * _seeds[i + 20]) * w + 230f * w * w;
                _shards[i].enabled = w >= 0f && y < Floor;
                _shards[i].rectTransform.anchoredPosition = new Vector2(Mathf.Round(x), -Mathf.Round(y)) * P;
            }
        }

        static void Overboard(RawImage bottle, float x, float speed, float spin, float since)
        {
            bool gone = since > 1.6f;
            bottle.enabled = !gone && bottle.texture != null;
            if (gone) return;
            float v = Mathf.Max(0f, since);
            Lay(bottle, x + speed * v, 186f - 150f * v + 260f * v * v, spin * v);
        }

        void Show(Pirate p, float t, float since, bool dirty)
        {
            var m = Now(p, t);
            p.image.enabled = m != null && p.clean != null;
            if (!p.image.enabled) return;
            string anim = m.anim;
            float sx = 1f, sy = 1f, foot = Floor;
            if (anim == "hit") foot -= Mathf.Round(Hop(since, p.jump, 0.7f));
            if (p == _whale && t >= 14.8f && t < Boom)
            {
                // she swells, trembles and turns red
                float g = Mathf.Clamp01((t - 15.5f) / 1.1f);
                sx = 1f + 0.42f * g + 0.05f * Mathf.Sin(t * (14f + 40f * g)) * (t > 15.5f ? 1f : 0.5f);
                sy = 1f + 0.6f * g;
                if (t > 15.7f && (int)(t * 14f) % 2 == 1) anim = "hot";
            }
            var (first, count) = p.anims[anim];
            int i = (int)((t - m.from) * (anim == "scare" ? 24f : 20f));
            i = first + (m.once ? Mathf.Min(i, count - 1) : i % count);
            p.image.texture = dirty && p.soot != null ? p.soot : p.clean;
            p.image.uvRect = new Rect(i % p.columns / (float)p.columns, 1f - (i / p.columns + 1) / (float)p.rows, 1f / p.columns, 1f / p.rows);
            var rt = p.image.rectTransform;
            rt.sizeDelta = new Vector2(p.width, p.height) * P;
            rt.localScale = new Vector3(sx * m.look, sy, 1f);
            rt.anchoredPosition = new Vector2(Mathf.Round(Where(p, m, t) * P), -foot * P);
        }

        void Bubbles(float t)
        {
            foreach (var p in _crew) p.bubble.enabled = false;
            foreach (var b in _bubbles)
            {
                if (t < b.from || t >= b.to) continue;
                var m = Now(b.who, t);
                if (m == null) continue;
                var anim = b.question ? Db.fx.interrogation : Db.fx.exclamation;
                Stand(b.who.bubble, Frame(anim, t - b.from, 18f, true, true), Where(b.who, m, t) + 3f, Floor + 6f - b.who.height - (b.who == _whale ? 5f : 0f));
            }
        }

        // ---------------------------------------------------------------- The bomb

        /// <summary>Where the bomb is: x, and how high above the deck. False: there is none.</summary>
        bool BombAt(float t, out Vector2 at)
        {
            at = Vector2.zero;
            if (t < 1.45f) return false;
            if (t < 1.98f) at = Arc((t - 1.45f) / 0.53f, 107, 19, 165, 0, 55);
            else if (t < 2.13f) at = Arc((t - 1.98f) / 0.15f, 165, 0, 160, 0, 4);
            else if (t < 4.17f) at = new Vector2(160, 0);
            else if (t < 4.85f) at = Arc((t - 4.17f) / 0.68f, 160, 0, 299, 17, 63);
            else if (t < 7.25f)
            {
                var m = Now(_bigGuy, t);
                at = new Vector2(Where(_bigGuy, m, t) + m.look * 15f, 15f + (m.anim == "carry" ? 1.7f * Mathf.Abs(Mathf.Sin(t * 22f)) : 0f));
            }
            else if (t < 7.95f) at = Arc((t - 7.25f) / 0.7f, 298, 23, 209, 0, 57);
            else if (t < 8.25f) at = Arc((t - 7.95f) / 0.3f, 209, 0, 204, 0, 7);
            else if (t < 14.36f) at = new Vector2(204, 0);
            else if (t < Swallow) at = Arc((t - 14.36f) / (Swallow - 14.36f), 204, 0, 233, 0, 7); // the whale sucks it in
            else if (t < SecondBomb) return false;
            else if (t < 20.85f) at = Arc((t - SecondBomb) / 0.5f, 44, 19, 98, 0, 55);
            else if (t < 21f) at = Arc((t - 20.85f) / 0.15f, 98, 0, 95, 0, 4);
            else at = new Vector2(95, 0);
            return true;
        }

        void Bomb(float t)
        {
            bool there = BombAt(t, out var at);
            bool behind = t < 1.6f || (t >= 4.85f && t < 7.25f) || (t >= SecondBomb && t < 20.5f);
            bool red = false;
            float scale = 1f;
            if (t >= 22f)
            {
                // the last one blinks faster and faster, and swells once the round has closed on it
                float g = Mathf.Clamp01((t - 23.6f) / 1.3f);
                if (g > 0f) scale = 1f + 0.22f * g + 0.03f * Mathf.Sin(t * (18f + 34f * g));
                at.x += 3.3f * g;
                red = Blinks(t) % 1f > 0.5f;
            }
            bool lit = t < 8.95f || t >= 10.3f;
            var anim = lit ? Db.fx.bombOn : Db.fx.bombOff;
            var sprite = there && anim != null && anim.IsValid ? anim.frames[(int)(t * 12f) % anim.frames.Length] : null;
            // under the bomb, its picture has 20 empty pixels
            const float under = 20f;
            float x = at.x - 1f, foot = Floor - at.y + under * scale;
            Stand(_bombBehind, behind ? sprite : null, x, foot, P * scale);
            Stand(_bombFront, behind || red ? null : sprite, x, foot, P * scale);
            _bombRed.enabled = there && red && _bombHot != null;
            if (!_bombRed.enabled) return;
            const int frames = 10;
            _bombRed.uvRect = new Rect((int)(t * 12f) % frames / (float)frames, 0f, 1f / frames, 1f);
            _bombRed.rectTransform.sizeDelta = new Vector2(_bombHot.width / (float)frames, _bombHot.height) * (P * scale);
            _bombRed.rectTransform.anchoredPosition = new Vector2(Mathf.Round(x * P), -Mathf.Round(foot * P));
        }

        /// <summary>How many times the last bomb has blinked: it is red during the second half of each turn.</summary>
        static float Blinks(float t) => 2f * (t - 22f) + 0.9f * (t - 22f) * (t - 22f);

        // ---------------------------------------------------------------- The explosion

        /// <summary>A ball of smoke; its sheet has one picture for each radius, from 1 to 19.</summary>
        static void Ball(RawImage image, float x, float y, float radius, float grey)
        {
            const int sizes = 19;
            int r = Mathf.Min(sizes, (int)radius);
            image.enabled = r > 0 && image.texture != null;
            if (!image.enabled) return;
            image.uvRect = new Rect((r - 1) / (float)sizes, 0f, 1f / sizes, 1f);
            image.color = new Color(grey, grey * 0.98f, grey * 1.02f);
            image.rectTransform.sizeDelta = new Vector2(39, 39) * P;
            image.rectTransform.anchoredPosition = new Vector2(Mathf.Round(x), -Mathf.Round(y + 19.5f)) * P;
        }

        void Explosion(float t, float since)
        {
            Stand(_boom, Frame(Db.fx.explosion, since, 14f, true), Middle, Floor + 18f, P * 2f);
            float light = since >= 0f ? 1f - since / 0.22f : 0f;
            _flash.enabled = light > 0f;
            _flash.color = new Color(1f, 0.98f, 0.92f, Mathf.Clamp01(light));
            // a cloud of soot covers everybody, then rises and thins out
            for (int i = 0; i < _smoke.Length; i++)
            {
                float side = _seeds[i * 5] * 2f - 1f, up = _seeds[i * 5 + 1], life = 0.75f + 0.7f * _seeds[i * 5 + 4];
                float u = (since - 0.04f) / life;
                if (u <= 0f || u >= 1f) { _smoke[i].enabled = false; continue; }
                float spread = 1f - Mathf.Min(1f, u * 1.6f);
                float size = 9.5f + 3.3f * (int)(_seeds[i * 5 + 2] * 3.99f), grey = 0.22f + 0.07f * (int)(_seeds[i * 5 + 3] * 3.99f);
                Ball(_smoke[i], Middle + side * (77f + 143f * (1f - spread * spread * spread)), 223f - up * 50f - 30f * u, size * (1f - u * u), grey);
            }
            // the whale keeps smoking
            for (int i = 0; i < _steam.Length; i++)
            {
                if (t < 17.4f || t > 20.5f) { _steam[i].enabled = false; continue; }
                float u = Mathf.Repeat(t * 0.7f + i / 4f, 1f);
                Ball(_steam[i], 227f - 20f * u * (1 + i % 2) + 2.7f * Mathf.Sin(u * 9f), 206f - 50f * u, 2f + 4.7f * u, 0.95f - 0.25f * u);
            }
        }

        // ---------------------------------------------------------------- Sounds

        /// <summary>How loud the music is: it stops dead when the whale swallows the bomb, starts again after the explosion, and fades out at the end.</summary>
        public static float MusicLevel(float t)
        {
            if (t < 14.38f) return 1f;
            if (t < MusicBack) return Mathf.Clamp01(1f - (t - 14.38f) / 0.12f);
            return 1f - Mathf.Clamp01((t - 22.7f) / 1.7f);
        }

        /// <summary>The music starts again from its beginning.</summary>
        public const float MusicBack = 17.2f;

        static (float at, Func<SfxLibrary, AudioClip> clip, float volume, float pitch)[] _cues;

        static (float, Func<SfxLibrary, AudioClip>, float, float)[] Cues()
        {
            var c = new List<(float, Func<SfxLibrary, AudioClip>, float, float)>
            {
                (1.45f, s => s.jump, 0.4f, 1f), (1.98f, s => s.land, 0.7f, 1f), (3.35f, s => s.pick, 0.3f, 1f), (4.1f, s => s.swing, 0.4f, 1f),
                (4.17f, s => s.punch, 0.6f, 1f), (4.85f, s => s.pickup, 0.5f, 1f), (5.2f, s => s.denied, 0.35f, 1f), (7.25f, s => s.throwBomb, 0.5f, 1f),
                (7.95f, s => s.land, 0.7f, 1f), (8.25f, s => s.land, 0.4f, 1f), (8.8f, s => s.dash, 0.3f, 0.8f), (8.97f, s => s.pass, 0.3f, 1f),
                (9.35f, s => s.heal, 0.35f, 1f), (10.3f, s => s.charge, 0.5f, 1f), (10.4f, s => s.denied, 0.4f, 1f), (11.05f, s => s.taunt, 0.5f, 1f),
                (11.6f, s => s.whoosh, 0.35f, 1f), (14.48f, s => s.gulp, 0.9f, 1f), (15f, s => s.tick, 0.5f, 1f), (15.6f, s => s.tick, 0.5f, 1f),
                (Boom, s => s.explosion, 1f, 1f), (17f, s => s.land, 0.35f, 0.8f), (17.3f, s => s.land, 0.6f, 1f), (17.45f, s => s.land, 0.45f, 0.7f),
                (17.575f, s => s.glass, 0.4f, 1f), (SecondBomb, s => s.jump, 0.45f, 1f), (20.85f, s => s.land, 0.7f, 1f), (20.95f, s => s.denied, 0.45f, 1f),
                (21.15f, s => s.whoosh, 0.4f, 1f), (23.75f, s => s.denied, 0.4f, 1f),
            };
            for (int i = 0; i < 7; i++) c.Add((5.3f + i * 0.27f, s => s.tickHot, 0.3f, 1f));
            for (int i = 0; i < 7; i++) c.Add((15.75f + i * 0.13f, s => s.tickHot, 0.3f + 0.05f * i, 1f + 0.06f * i));
            // one tick each time the last bomb turns red, higher and higher, until the picture is black
            for (int i = 0; i < 20; i++)
            {
                float at = 22f + (Mathf.Sqrt(4f + 3.6f * (i + 0.5f)) - 2f) / 1.8f;
                if (at < 24.95f) c.Add((at, s => s.tickHot, 0.16f + 0.02f * i, 1f + 0.045f * i));
            }
            return c.ToArray();
        }

        /// <summary>Plays what is heard between these two times.</summary>
        public static void PlayBetween(float from, float to)
        {
            if (_cues == null) _cues = Cues();
            foreach (var c in _cues)
                if (c.at > from && c.at <= to) AudioFx.Play(c.clip(Db.sfx), c.volume, 0f, c.pitch);
        }

        /// <summary>The round at this time, in units of the page. False: the whole picture is seen.</summary>
        /// <param name="whole">Radius that shows the whole screen.</param>
        public static bool Round(float t, float whole, out Vector2 centre, out float radius)
        {
            const float held = 160f * P / 3f;
            centre = LastLook;
            radius = whole;
            if (t < 0.55f) { centre = FirstLook; radius = whole * Ease(t / 0.55f); return true; }
            if (t < 22.75f) return false;
            float left = 1f - Ease((t - 22.75f) / 1f);
            if (t < 24.75f) radius = held + (whole - held) * Mathf.Pow(left, 1.6f);
            else radius = held * (1f - Ease((t - 24.75f) / 0.28f));
            return true;
        }
    }
}
