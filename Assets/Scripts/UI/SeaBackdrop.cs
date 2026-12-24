using System.Collections.Generic;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// The distance behind the islands of the menu: sky, clouds blown by the wind (the small ones pass in front of the bank on the horizon, and
    /// faster), and a sea with glints that shimmer. Each plane also moves with the camera, the nearer the more.
    /// </summary>
    public class SeaBackdrop : MonoBehaviour
    {
        // how much each plane follows the camera (1: the islands)
        const float BankFactor = 0.18f, CloudFactor = 0.28f;
        /// <summary>Faster than the boat on the screen, or it would seem to go backwards.</summary>
        const float SeaFactor = 0.7f;
        // the wind, in units of the page per second
        const float BankSpeed = 9f, CloudSpeed = 22f;
        const float BankWidth = 2688f, Left = -1500f, Range = 5000f;

        class Cloud
        {
            public RectTransform rect;
            public float x, y, speed;
        }

        readonly List<Cloud> _clouds = new List<Cloud>();
        RectTransform _bank, _sea;

        /// <summary>Where the camera is, in units of the page.</summary>
        public float Camera { get; set; }

        /// <param name="stage">A page of 1920 x 1080; the backdrop goes beyond it to fill wider screens.</param>
        public static SeaBackdrop Create(RectTransform stage)
        {
            var root = MenuKit.Group(stage, "backdrop", 0, 0, MenuStage.Width, MenuStage.Height);
            var b = root.gameObject.AddComponent<SeaBackdrop>();
            b.Build(root);
            return b;
        }

        void Build(RectTransform root)
        {
            // no detail from left to right: stretched, the sky and the sea fill any screen
            MenuKit.Picture(root, "sky", MenuKit.Art("voyage_sky"), -960, 0, 3840, 708);
            _bank = MenuKit.Group(root, "bank", 0, 0, MenuStage.Width, MenuStage.Height);
            for (int i = -2; i < 2; i++) MenuKit.Picture(_bank, "clouds", MenuKit.Art("voyage_clouds"), i * BankWidth, 258, BankWidth, 450);

            // art, start, height (above the bank: they have the same colour), speed: the small ones are farther and slower
            var clouds = new (int art, float x, float y, float speed)[] { (0, 300, 108, 0.8f), (1, 1650, 24, 1f), (0, 2950, 75, 0.7f), (2, 4000, 15, 1.1f) };
            foreach (var c in clouds)
            {
                var art = MenuKit.Art("cloud_" + c.art);
                if (art == null) continue;
                var img = MenuKit.Picture(root, "cloud", art, 0, c.y, art.rect.width * MenuKit.Pixel, art.rect.height * MenuKit.Pixel);
                _clouds.Add(new Cloud { rect = img.rectTransform, x = c.x, y = c.y, speed = c.speed });
            }

            MenuKit.Picture(root, "sea", MenuKit.Art("voyage_sea"), -960, 708, 3840, 372);
            _sea = MenuKit.Group(root, "glints", 0, 0, MenuStage.Width, MenuStage.Height);
            // the pack's own frames, at the speed it gives; the small ones are far, near the horizon
            var heights = new[] { 792f, 738f, 861f, 750f, 828f };
            var glints = new[] { "reflect_big", "reflect_small", "reflect_big", "reflect_small", "reflect_medium" };
            for (int i = -7; i < 11; i++)
            {
                int k = (i + 10) % heights.Length;
                MenuKit.Animated(_sea, Shifted(MenuKit.Sheet(glints[k], 4, 10f), i & 3), i * 520 + k * 70, heights[k]);
            }
            Update();
        }

        /// <summary>The same animation, started later: the glints do not blink together.</summary>
        internal static SpriteAnim Shifted(SpriteAnim anim, int by)
        {
            if (anim == null || !anim.IsValid || by == 0) return anim;
            var frames = new Sprite[anim.frames.Length];
            for (int i = 0; i < frames.Length; i++) frames[i] = anim.frames[(i + by) % frames.Length];
            return new SpriteAnim { name = anim.name, frames = frames, fps = anim.fps, loop = true };
        }

        void Update()
        {
            float t = Time.unscaledTime;
            // the bank repeats: it only ever moves by less than its own width
            _bank.anchoredPosition = new Vector2(Whole(Mathf.Repeat(t * BankSpeed - 600f - Camera * BankFactor, BankWidth)), 0);
            foreach (var c in _clouds)
                c.rect.anchoredPosition = new Vector2(Whole(Left + Mathf.Repeat(c.x + t * CloudSpeed * c.speed - Camera * CloudFactor, Range)), -c.y);
            _sea.anchoredPosition = new Vector2(-Camera * SeaFactor, 0);
        }

        // whole units: thin pixel outlines would shimmer on fractions
        static float Whole(float x) => Mathf.Round(x);
    }
}
