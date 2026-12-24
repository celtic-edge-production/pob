using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The scenery of the main menu on the ship: the deck from the stern to the bow, the crew, and the hold under it. The title is written on the
    /// mainsail; "Jouer" hangs from the foremast, further right, and the player's pirate runs there. When a room is chosen, the trapdoor under
    /// him opens and the picture closes on the hole (<see cref="Trip.Depart"/>). The pages of the hold make the camera go down (<see cref="Sink"/>).
    /// The pictures are in Resources/Menu/Bateau; positions are in pixels of the drawing, 4 units of the page each.
    /// </summary>
    public class MenuShip : MenuTrip
    {
        /// <summary>One pixel of the drawing, in units of the page.</summary>
        public const float Px = 4f;
        /// <summary>The title shows the ship from its pixel 480, "Jouer" from its pixel 960; the hold is 290 pixels lower.</summary>
        const float HomeX = 480f, Leg = 480f * Px, Hold = 290f * Px;
        const float Deck = 223f, Horizon = 655f;
        // where the pirate stands on the title, on "Jouer", and the middle of the trapdoor
        const float TitleSpot = 798f, PlaySpot = 1062f, TrapX = 1194f;
        const float GoTime = 1.15f, BackTime = 1.15f, DepartTime = 1.85f, ComeBackTime = 1.4f;
        /// <summary>When the trapdoor opens, and how fast he falls (units per second, each second).</summary>
        const float Opens = 1.15f, Gravity = 1840f;

        /// <summary>The round that closes on the hole: its middle on the page, and its size when everything can be seen.</summary>
        static readonly Vector2 Hole = new Vector2((TrapX - 960f) * Px, 930f);
        const float Wide = 1500f;

        /// <summary>The crew on the deck. The one the player has chosen leaves his place to Bomb Guy.</summary>
        static readonly (int skin, float x, bool left)[] Crew = { (5, 926f, true), (2, 672f, false), (4, 868f, true), (3, 998f, false), (1, 732f, false) };

        class Drifting
        {
            public RectTransform rect;
            public float x, y, speed, follow, wave;
        }

        readonly List<Drifting> _drifting = new List<Drifting>();
        readonly List<Image> _crew = new List<Image>();
        RectTransform _world, _sky, _far, _bank, _sea, _ship, _title, _carrier, _page;
        CreditsIris _iris;
        GameObject _hole, _patch, _lid;
        RectTransform[] _flaps;
        Image _pirate, _ask;
        SpriteAnim _idle, _run, _jump, _fall, _current;
        float _look = 1f, _height, _cameraX, _hoist, _sunk;
        bool _heardOpen, _heardJump, _heardLand;

        public override Image Pirate => _pirate;
        public override RectTransform PirateSpot => _carrier;

        // ---------------------------------------------------------------- Scenery

        public static MenuShip Create(Transform parent)
        {
            var root = UI.Stretch(parent, "voyage");
            var s = root.gameObject.AddComponent<MenuShip>();
            s.Build(root);
            return s;
        }

        /// <summary>A picture of Resources/Menu/Bateau, in units of the page.</summary>
        public static Image Piece(Transform parent, string art, float x, float y)
        {
            var sprite = MenuKit.Art("Bateau/" + art);
            var size = sprite != null ? sprite.rect.size * Px : Vector2.zero;
            return MenuKit.Picture(parent, art, sprite, x, y, size.x, size.y);
        }

        /// <summary>From a pixel of the ship to a place in the layer of the ship.</summary>
        static float At(float x) => (x - HomeX) * Px;

        void Build(RectTransform root)
        {
            _world = MenuStage.Create(root, "world");
            BuildSea();

            _ship = MenuKit.Group(_world, "ship", 0, 0, MenuStage.Width, MenuStage.Height);
            Piece(_ship, "greement", At(0), -130f * Px);
            Piece(_ship, "navire", At(0), 0);
            // the trapdoor: the hole, the planks that hide it, the lid
            _hole = Piece(_ship, "trou", At(960), 222f * Px).gameObject;
            _patch = Piece(_ship, "pont", At(1150), 222f * Px).gameObject;
            _lid = Piece(_ship, "trappe", At(1158), 222f * Px).gameObject;
            _flaps = new[] { Flap(At(1158)), Flap(At(1224)) };

            _title = BuildSail(_ship);
            HomeLand = MenuKit.Group(_ship, "home-land", 0, 0, MenuStage.Width, MenuStage.Height);
            Piece(HomeLand, "bome", -40, 32);
            Piece(HomeLand, "cordes", 92, 72);

            for (int i = 0; i < Crew.Length; i++) _crew.Add(MenuKit.Picture(_ship, "crew", null, 0, 0, 0, 0));
            _carrier = MenuKit.Group(_ship, "pirate-spot", 0, 0, 0, 0);
            _pirate = MenuKit.Picture(_carrier, "pirate", null, 0, 0, 0, 0);
            _ask = MenuKit.Animated(_carrier, GameDatabase.I.fx.interrogation, 0, 0, Px);
            _ask.gameObject.SetActive(false);

            // the black of the loading screen, which takes over
            _iris = MenuKit.Group(_world, "iris", 0, 0, MenuStage.Width, MenuStage.Height).gameObject.AddComponent<CreditsIris>();
            _iris.color = new Color(0.05f, 0.045f, 0.07f);
            _iris.raycastTarget = false;
            _iris.gameObject.SetActive(false);

            MakeBlocker(root);
            Evaluate();
        }

        void BuildSea()
        {
            // no detail from left to right: stretched, the sky and the sea fill any screen
            _sky = MenuKit.Group(_world, "sky", 0, 0, MenuStage.Width, MenuStage.Height);
            MenuKit.Picture(_sky, "ciel", MenuKit.Art("Bateau/ciel"), -960, -130, 3840, 796);
            _far = MenuKit.Group(_world, "far", 0, 0, MenuStage.Width, MenuStage.Height);
            _bank = MenuKit.Group(_far, "bank", 0, 0, MenuStage.Width, MenuStage.Height);
            for (int i = -1; i < 4; i++) Piece(_bank, "nuages", i * BankWidth, Horizon - 284f);
            Drift(Piece(_far, "nuage_0", 0, 0), 300, 70, -12, 0.175f);
            Drift(Piece(_far, "nuage_1", 0, 0), 1500, 120, -18, 0.175f);
            Drift(Piece(_far, "nuage_2", 0, 0), 2500, 30, -10, 0.175f);
            _sea = MenuKit.Group(_far, "sea", 0, Horizon, MenuStage.Width, MenuStage.Height);
            MenuKit.Block(_sea, "water", new Color(143 / 255f, 170 / 255f, 206 / 255f), -960, 0, 3840, 1700);
            MenuKit.Block(_sea, "line", new Color(236 / 255f, 242 / 255f, 246 / 255f), -960, 0, 3840, 4);
            var glints = MenuKit.Sheet("Bateau/reflets", 4, 5f);
            for (int i = 0; i < 12; i++) Drift(MenuKit.Animated(_sea, SeaBackdrop.Shifted(glints, i & 3), 0, 0, Px), i * 331, 18 + i * 37 % 74, 0, 0.3f);
            var gull = MenuKit.Sheet("Bateau/mouette", 4, 6f);
            for (int i = 0; i < 3; i++) Drift(MenuKit.Animated(_far, SeaBackdrop.Shifted(gull, i), 0, 0, Px), new[] { 1100, 1340, 420 }[i], new[] { 60, 110, 150 }[i], 38, 0.5f, 20);
        }

        const float BankWidth = 448f * Px, Range = 3900f;

        void Drift(Image img, float x, float y, float speed, float follow, float wave = 0f)
            => _drifting.Add(new Drifting { rect = img.rectTransform, x = x, y = y, speed = speed, follow = follow, wave = wave });

        /// <summary>The mainsail, with the title of the game. Returns what holds the title: it moves with the cloth.</summary>
        static RectTransform BuildSail(Transform ship)
        {
            const float x = 692f, y = 80f;
            Piece(ship, "ecoutes", x - 120, y);
            Piece(ship, "voile", x, y).gameObject.AddComponent<SailWave>();
            var title = MenuKit.Group(ship, "title", 0, 0, MenuStage.Width, 460);
            MenuKit.Inked(MenuKit.Label(title, "Panic", 208, MenuKit.Cream, TextAnchor.MiddleCenter, x + 4, 56, 1160, 256), 10f, 12f);
            MenuKit.Inked(MenuKit.Label(title, "on Board!", 150, MenuKit.Orange, TextAnchor.MiddleCenter, x + 4, 246, 1160, 196), 9f, 10f);
            Piece(ship, "vergue", x - 52, y - 36);
            return title;
        }

        /// <summary>Half of the trapdoor, hanging in the hole.</summary>
        RectTransform Flap(float x)
        {
            var flap = MenuKit.Block(_ship, "flap", MenuKit.Ink, x, 222f * Px, 24, 144).rectTransform;
            MenuKit.Block(flap, "wood", new Color(176 / 255f, 104 / 255f, 82 / 255f), 4, 0, 16, 140);
            MenuKit.Block(flap, "light", new Color(217 / 255f, 152 / 255f, 112 / 255f), 4, 0, 4, 140);
            return flap;
        }

        public override void Dress(int skin, int variant)
        {
            _look = GameDatabase.I.Skin(skin).facesRight ? 1f : -1f;
            _idle = SkinPalette.Get(skin, variant, AnimKey.Idle);
            _run = SkinPalette.Get(skin, variant, AnimKey.Run);
            _jump = SkinPalette.Get(skin, variant, AnimKey.Jump);
            _fall = SkinPalette.Get(skin, variant, AnimKey.Fall);
            Pose(_current = _idle);
            _height = _pirate.rectTransform.sizeDelta.y;
            _pirate.rectTransform.localScale = new Vector3(_look, 1f, 1f);
            for (int i = 0; i < Crew.Length; i++)
            {
                var (who, x, left) = Crew[i];
                if (who == skin) who = 0;
                bool known = who < GameDatabase.I.skins.Length;
                _crew[i].gameObject.SetActive(known);
                if (!known) continue;
                MenuUI.Dress(_crew[i], who, 0, At(x), Deck * Px, Px);
                if (left) _crew[i].rectTransform.localScale = Vector3.Scale(_crew[i].rectTransform.localScale, new Vector3(-1f, 1f, 1f));
            }
        }

        void Pose(SpriteAnim anim)
        {
            // a character without this animation keeps the one it has
            if (anim == null || !anim.IsValid) anim = _idle;
            _pirate.enabled = anim != null && anim.IsValid;
            if (!_pirate.enabled) return;
            _pirate.rectTransform.pivot = new Vector2(0.5f, 0f);
            _pirate.rectTransform.sizeDelta = anim.frames[0].rect.size * Px;
            MenuKit.Animate(_pirate, anim);
        }

        /// <summary>"Jouer" is hung on the ship: it moves with it.</summary>
        public void Carry(RectTransform page) => _page = page;

        /// <summary>The camera goes down into the hold: 0 the deck, 1 the hold.</summary>
        public void Sink(float how)
        {
            _sunk = how;
            Apply();
        }

        // ---------------------------------------------------------------- Movement

        protected override void Started() => _heardOpen = _heardJump = _heardLand = false;

        protected override float Length(Trip trip)
        {
            switch (trip)
            {
                case Trip.HomeToPlay: return GoTime;
                case Trip.PlayToHome: return BackTime;
                case Trip.Depart: return DepartTime;
                default: return ComeBackTime;
            }
        }

        protected override void Evaluate()
        {
            float t = _t, x = _stop == Stop.Play ? PlaySpot : TitleSpot, drop = 0f, look = 1f, open = -1f, round = Wide;
            bool trap = false, puzzled = false;
            _cameraX = _stop == Stop.Play ? Leg : 0f;
            _hoist = 0f;
            var pose = _idle;
            switch (_trip)
            {
                case Trip.HomeToPlay:
                case Trip.PlayToHome:
                {
                    float camera = Curve(t / 1.1f), run = Mathf.Clamp01((t - 0.05f) / 0.9f);
                    bool back = _trip == Trip.PlayToHome;
                    _cameraX = Leg * (back ? 1f - camera : camera);
                    x = Mathf.Lerp(TitleSpot, PlaySpot, back ? 1f - run : run);
                    if (run > 0f && run < 1f) { pose = _run; if (back) look = -1f; }
                    break;
                }
                case Trip.Depart:
                {
                    // the panels go up, he runs to the right... and stops on the wrong planks
                    float run = Mathf.Clamp01((t - 0.2f) / 0.6f);
                    _hoist = Accelerate(t / 0.55f);
                    x = Mathf.Lerp(PlaySpot, TrapX, run);
                    if (run > 0f && run < 1f) pose = _run;
                    trap = true;
                    open = t - Opens;
                    puzzled = t > 0.84f && open < 0.08f;
                    if (open > 0f)
                    {
                        drop = Gravity * open * open;
                        pose = _fall;
                        round = Wide * (1f - Smooth((open - 0.08f) / 0.57f));
                    }
                    Hear(ref _heardOpen, open >= 0f && t < DepartTime, GameDatabase.I.sfx.land, 0.8f, 0.7f);
                    Hear(ref _heardJump, open >= 0.1f && t < DepartTime, GameDatabase.I.sfx.whoosh, 0.5f, 0.9f);
                    break;
                }
                case Trip.ComeBack:
                {
                    // the picture opens again, he jumps out of the hole and runs to his place
                    float jump = Mathf.Clamp01((t - 0.45f) / 0.4f), run = Mathf.Clamp01((t - 0.88f) / 0.45f);
                    round = Wide * Smooth(t / 0.6f);
                    _hoist = 1f - Land((t - 0.6f) / 0.5f);
                    x = Mathf.Lerp(TrapX, PlaySpot, run);
                    drop = jump <= 0f ? Hold : jump < 1f ? Mathf.Lerp(260f, 0f, jump) - 260f * Mathf.Sin(jump * Mathf.PI) : 0f;
                    if (jump < 1f) pose = jump < 0.55f ? _jump : _fall;
                    else if (run < 1f) { pose = _run; look = -1f; }
                    trap = t < ComeBackTime;
                    open = jump < 0.8f ? 1f : -1f;
                    Hear(ref _heardJump, jump > 0f && jump < 1f, GameDatabase.I.sfx.jump, 0.5f, 1f);
                    Hear(ref _heardLand, jump >= 1f, GameDatabase.I.sfx.land, 0.6f, 1f);
                    break;
                }
            }
            if (pose != _current) { _current = pose; Pose(pose); }
            _carrier.anchoredPosition = new Vector2(At(x), -(Deck + 1f) * Px - drop);
            _pirate.rectTransform.localScale = new Vector3(_look * look, 1f, 1f);
            _hole.SetActive(trap);
            _patch.SetActive(trap && open < 0f);
            _lid.SetActive(open < 0f);
            foreach (var flap in _flaps)
            {
                flap.gameObject.SetActive(open >= 0f);
                flap.localScale = new Vector3(1f, Mathf.Clamp01(open / 0.1f), 1f);
            }
            if (_ask.gameObject.activeSelf != puzzled)
            {
                _ask.gameObject.SetActive(puzzled);
                if (puzzled) MenuKit.Animate(_ask, GameDatabase.I.fx.interrogation);
            }
            // above his name
            _ask.rectTransform.anchoredPosition = new Vector2(-40f, _height + 206f);
            bool closing = round < Wide;
            if (_iris.gameObject.activeSelf != closing) _iris.gameObject.SetActive(closing);
            if (closing) _iris.Set(Hole, round);
            foreach (var d in _drops) Place(d, DropAt(d, t));
            Apply();
        }

        protected override void Apply()
        {
            float time = Time.unscaledTime, down = _sunk * Hold;
            // the title follows the cloth under it, by whole pixels of the drawing (see SailWave)
            _title.anchoredPosition = new Vector2(0, -Px * Whole(2.2f * (1f + 0.5f * Mathf.Sin(time * 1.9f + 3.2f))));
            _ship.anchoredPosition = new Vector2(-_cameraX, down);
            _far.anchoredPosition = new Vector2(0, down);
            _sky.anchoredPosition = new Vector2(0, Whole(down / 3f));
            _bank.anchoredPosition = new Vector2(-Whole(Mathf.Repeat(time * 16f + _cameraX * 0.275f, BankWidth)), 0);
            _sea.anchoredPosition = new Vector2(0, -Horizon - Whole(4f * Mathf.Sin(time * 1.3f)));
            foreach (var d in _drifting)
                d.rect.anchoredPosition = new Vector2(Whole(Mathf.Repeat(d.x + time * d.speed - _cameraX * d.follow, Range) - 1000f), -Whole(d.y + d.wave * Mathf.Sin(time * 1.2f + d.x)));
            if (_page == null) return;
            float s = _page.localScale.x;
            _page.anchoredPosition = new Vector2((Leg - _cameraX) * s, (down + _hoist * 1200f) * s);
        }

        static float Smooth(float x) => Mathf.SmoothStep(0f, 1f, x);

        // whole units: thin pixel outlines would shimmer on fractions
        static float Whole(float x) => Mathf.Round(x);

        /// <summary>Plays a sound once, when its moment has come.</summary>
        static void Hear(ref bool heard, bool now, AudioClip clip, float volume, float pitch)
        {
            if (!now || heard) return;
            heard = true;
            AudioFx.Play(clip, volume, 0f, pitch);
        }
    }
}
