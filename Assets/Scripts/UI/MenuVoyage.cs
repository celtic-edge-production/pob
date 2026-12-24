using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The scenery of the main menu with the islands: one wide place, and a camera that travels between its two stops: the title on its
    /// island, and the open sea on the right. For "Jouer" the player's pirate jumps in
    /// his boat and leaves the island; the boat stays on the left of the page, and crosses the screen when a room is chosen (<see cref="Depart"/>). Far things move less than near ones. Pressing a
    /// key, a button or the mouse during a trip ends it at once.
    /// The trips themselves: <see cref="MenuTrip"/>.
    /// </summary>
    public class MenuVoyage : MenuTrip
    {
        /// <summary>Distance between two stops, in units of the page.</summary>
        const float Leg = 2100f;
        // the pirate on his island (feet), how far the boat's deck is from there, and how far the boat sails in the world
        const float PirateX = 1275f, PirateFeet = 651f, DeckX = 218f, DeckY = 216f, Sail = 778f;
        const float BoatX = 1412f, BoatY = 843f, BoatWidth = 480f, BoatHeight = 156f, OtherX = -920f;

        // how long each trip lasts, titles and pages included
        const float JumpTime = 0.42f, GoTime = 1.47f, BackTime = 1.42f, DepartTime = 1.7f, ComeBackTime = 1.3f;

        readonly List<(RectTransform rect, float factor)> _layers = new List<(RectTransform, float)>();
        RectTransform _root, _world, _other, _ship, _foamShip, _carrier;
        RectTransform[] _hulls;
        SeaBackdrop _backdrop;
        Image[] _foam;
        Image _pirate;
        SpriteAnim _idle, _jump, _fall;
        float _look = 1f;

        float _camera, _away;
        bool _jumped, _landed;

        public override Image Pirate => _pirate;
        public override RectTransform PirateSpot => _carrier;

        // ---------------------------------------------------------------- Scenery

        public static MenuVoyage Create(Transform parent)
        {
            var root = UI.Stretch(parent, "voyage");
            var v = root.gameObject.AddComponent<MenuVoyage>();
            v._root = root;
            v.Build();
            return v;
        }

        void Build()
        {
            _world = MenuStage.Create(_root, "world");
            _backdrop = SeaBackdrop.Create(_world);

            var land = Layer("land", 1f);
            // another boat, far on the left (only very wide screens see it)
            var other = _other = MenuKit.Group(land, "other-boat", OtherX, BoatY, BoatWidth, BoatHeight);
            MenuKit.Animated(other, MenuKit.Sheet("sail", 8, 9f), 174, -282);
            MenuKit.Animated(other, MenuKit.Sheet("boat", 6, 8f), 0, 0);
            MenuKit.Animated(land, MenuKit.Sheet("flag", 9, 10f), 858, 93);
            MenuKit.Picture(land, "home-island", MenuKit.Art("isle_home"), 0, 0, 1920, 1080);
            HomeLand = MenuKit.Group(land, "home-land", 0, 0, MenuStage.Width, MenuStage.Height);

            // the pirate stands between the sail and the hull, and the sea is in front of all of them
            var ship = Layer("ship", 1f);
            _ship = MenuKit.Group(ship, "ship", 0, 0, MenuStage.Width, MenuStage.Height);
            var mast = Hull(_ship);
            MenuKit.Animated(mast, MenuKit.Sheet("sail", 8, 9f), 174, -282);
            _carrier = MenuKit.Group(_ship, "pirate-spot", PirateX, PirateFeet, 0, 0);
            _pirate = MenuKit.Picture(_carrier, "pirate", null, 0, 0, 0, 0);
            var hull = Hull(_ship);
            MenuKit.Animated(hull, MenuKit.Sheet("boat", 6, 8f), 0, 0);

            var water = Layer("water", 1.15f);
            for (int i = -6; i < 10; i++) MenuKit.Animated(water, MenuKit.Sheet("water", 4, 5f), i * 576, 954);

            _foamShip = MenuKit.Group(Layer("foam", 1f), "foam", 0, 0, MenuStage.Width, MenuStage.Height);
            var wake = Hull(_foamShip);
            _foam = new[]
            {
                MenuKit.Block(wake, "foam", MenuKit.Field, -96, 111, 90, 6), MenuKit.Block(wake, "foam", MenuKit.Field, -186, 123, 66, 6),
                MenuKit.Block(wake, "foam", MenuKit.Field, -42, 129, 60, 6),
            };
            _hulls = new[] { mast, hull, wake };

            MakeBlocker(_root);
            Evaluate();
        }

        /// <summary>A plane of the scenery; <paramref name="factor"/>: how much it moves with the camera (1: the islands).</summary>
        RectTransform Layer(string name, float factor)
        {
            var rt = MenuKit.Group(_world, name, 0, 0, MenuStage.Width, MenuStage.Height);
            _layers.Add((rt, factor));
            return rt;
        }

        /// <summary>A part of the boat, held by its middle so that it can turn around.</summary>
        static RectTransform Hull(Transform parent)
        {
            var rt = MenuKit.Group(parent, "hull", BoatX + BoatWidth * 0.5f, BoatY, BoatWidth, BoatHeight);
            rt.pivot = new Vector2(0.5f, 1f);
            return rt;
        }

        /// <summary>The player's character and outfit.</summary>
        public override void Dress(int skin, int variant)
        {
            _look = GameDatabase.I.Skin(skin).facesRight ? 1f : -1f;
            _idle = SkinPalette.Get(skin, variant, AnimKey.Idle);
            _jump = SkinPalette.Get(skin, variant, AnimKey.Jump);
            _fall = SkinPalette.Get(skin, variant, AnimKey.Fall);
            Pose(_current = _idle);
            _pirate.rectTransform.localScale = new Vector3(_look, 1f, 1f); // on his island, he looks at the sea
        }

        void Pose(SpriteAnim anim)
        {
            // a character without this animation keeps the one it has
            if (anim == null || !anim.IsValid) anim = _idle;
            _pirate.enabled = anim != null && anim.IsValid;
            if (!_pirate.enabled) return;
            _pirate.rectTransform.pivot = new Vector2(0.5f, 0f);
            _pirate.rectTransform.sizeDelta = anim.frames[0].rect.size * MenuKit.Pixel;
            MenuKit.Animate(_pirate, anim);
        }

        protected override void Started() => _jumped = _landed = false;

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

        // ---------------------------------------------------------------- Movement

        /// <summary>Places everything for the time <see cref="_t"/> of the current trip.</summary>
        protected override void Evaluate()
        {
            float t = _t, sail = 0f, onBoard = 0f, rise = 0f, hullLook = 1f, look = 1f, dip = 0f, foam = 0f;
            _away = 0f;
            var pose = _idle;
            switch (_trip)
            {
                case Trip.HomeToPlay:
                {
                    float jump = Mathf.Clamp01((t - 0.08f) / JumpTime), trip = Curve((t - 0.42f) / 1.05f);
                    _camera = Leg * trip;
                    sail = trip;
                    onBoard = jump;
                    rise = Jump(jump, 0.42f, 105f, 0f, -DeckY);
                    if (jump > 0f && jump < 1f) pose = jump < 0.45f ? _jump : _fall;
                    dip = Dip((t - 0.5f) / 0.3f);
                    foam = Fade((t - 0.42f) / 1.05f);
                    Sounds(t >= 0.08f, t >= 0.5f);
                    break;
                }
                case Trip.PlayToHome:
                {
                    float jump = Mathf.Clamp01((t - 0.96f) / JumpTime), trip = 1f - Curve((t - 0.08f) / 0.95f);
                    _camera = Leg * trip;
                    sail = trip;
                    onBoard = 1f - jump;
                    rise = Jump(jump, 0.58f, 75f, -DeckY, 0f);
                    if (jump > 0f && jump < 1f) pose = jump < 0.6f ? _jump : _fall;
                    // he turns the boat around to come back, and once more when he is out of it
                    hullLook = Turn(t / 0.14f, (t - 1.16f) / 0.26f);
                    look = Turn(t / 0.11f, (t - 1.38f) / 0.04f);
                    foam = Fade((t - 0.08f) / 0.95f);
                    Sounds(t >= 0.96f, t >= 1.38f);
                    break;
                }
                case Trip.Depart:
                {
                    float k = Mathf.Clamp01((t - 0.25f) / (DepartTime - 0.25f));
                    _camera = Leg;
                    sail = onBoard = 1f;
                    rise = -DeckY;
                    _away = k * k * Offing();
                    foam = Mathf.Clamp01(k * 4f);
                    break;
                }
                case Trip.ComeBack:
                {
                    float k = 1f - Mathf.Clamp01(t / 1.1f);
                    _camera = Leg;
                    sail = onBoard = 1f;
                    rise = -DeckY;
                    _away = k * k * Offing();
                    hullLook = look = Turn(1f, (t - 1.1f) / 0.2f);
                    foam = Mathf.Clamp01(k * 4f);
                    break;
                }
            }
            if (pose != _current) { _current = pose; Pose(pose); }
            _shipX = sail * Sail + _away;
            _carrierAt = new Vector2(PirateX + onBoard * DeckX, -PirateFeet + rise);
            _onBoard = onBoard >= 1f;
            _dip = dip;
            foreach (var h in _hulls) h.localScale = new Vector3(hullLook, 1f, 1f);
            _pirate.rectTransform.localScale = new Vector3(_look * look, 1f, 1f);
            foreach (var f in _foam) { var c = f.color; c.a = foam; f.color = c; }
            foreach (var d in _drops) Place(d, DropAt(d, t));
            Apply();
        }

        SpriteAnim _current;
        float _shipX, _dip;
        bool _onBoard;
        Vector2 _carrierAt = new Vector2(PirateX, -PirateFeet);

        /// <summary>Puts the planes, the boat and the pirate where they are now; the boat always rocks a little.</summary>
        protected override void Apply()
        {
            _backdrop.Camera = _camera;
            foreach (var (rect, factor) in _layers) rect.anchoredPosition = new Vector2(-_camera * factor, 0);
            float rock = -(Mathf.Sin(Time.unscaledTime * 2.6f) + 1f) * 3f - _dip * 15f;
            // the one of the options has its own rhythm, and pulls on its anchor
            float time = Time.unscaledTime;
            _other.anchoredPosition = new Vector2(OtherX + Mathf.Sin(time * 0.7f) * 21f, -BoatY - (Mathf.Sin(time * 2.1f + 1.3f) + 1f) * 4.5f);
            _ship.anchoredPosition = _foamShip.anchoredPosition = new Vector2(_shipX, 0);
            _hulls[0].anchoredPosition = _hulls[1].anchoredPosition = new Vector2(BoatX + BoatWidth * 0.5f, -BoatY + rock);
            _carrier.anchoredPosition = _carrierAt + new Vector2(0, _onBoard ? rock : 0f);
        }

        /// <summary>How far the boat must go to leave the screen, whatever its shape.</summary>
        float Offing()
        {
            float scale = Mathf.Max(0.01f, _world.localScale.x);
            return MenuStage.Width * 0.5f + _root.rect.width / scale * 0.5f - (BoatX + Sail - Leg) + 130f; // and the name with it
        }

        protected override float DropAt(Drop d, float t)
        {
            bool leaves = _trip == Trip.Depart || d.stop != _stop;
            // what was not there stays away
            if (leaves) return d.stop == From() ? 1f - Accelerate(t / 0.32f) : 0f;
            return Land((t - DropDelay(d)) / d.duration);
        }

        // on the way back from the sea, the title waits for the flag to have passed
        protected override float DropDelay(Drop d) => _trip == Trip.PlayToHome ? d.delay + 0.28f : _trip == Trip.ComeBack ? 0.3f : d.delay;

        void Sounds(bool jumped, bool landed)
        {
            // skipping goes straight to the landing
            if (jumped && !_jumped && !landed) AudioFx.Play(GameDatabase.I.sfx.jump, 0.5f);
            if (landed && !_landed) AudioFx.Play(GameDatabase.I.sfx.land, 0.6f);
            _jumped |= jumped;
            _landed |= landed;
        }

        // ---------------------------------------------------------------- Curves, all from 0 to 1

        /// <summary>Height during a jump that peaks at <paramref name="top"/> (0-1) and goes from one ground to another.</summary>
        static float Jump(float x, float top, float height, float from, float to)
        {
            float k = x < top ? 1f - x / top : (x - top) / (1f - top);
            return Mathf.Lerp(height, x < top ? from : to, k * k);
        }

        static float Dip(float x) => x <= 0f || x >= 1f ? 0f : Mathf.Sin(x * Mathf.PI);

        static float Fade(float x) => Mathf.Clamp01(Mathf.Min(x * 5f, (1f - x) * 4f));

        /// <summary>1 looking right, -1 looking left: turns to the left, then back, like a paper figure.</summary>
        static float Turn(float left, float right) => Mathf.Lerp(Mathf.Lerp(1f, -1f, left), 1f, right);
    }
}
