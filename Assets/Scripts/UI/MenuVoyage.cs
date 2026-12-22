using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PirateBomb
{
    /// <summary>
    /// The scenery of the main menu with the islands: one wide place, and a camera that travels between its three stops. The options are on an
    /// island on the left, the title in the middle, the open sea on the right. For "Jouer" the player's pirate jumps in
    /// his boat and leaves the island; the boat stays on the left of the page, and crosses the screen when a room is chosen (<see cref="Depart"/>). Far things move less than near ones. Pressing a
    /// key, a button or the mouse during a trip ends it at once.
    /// Everything is computed from the time since the trip began (<see cref="Evaluate"/>): skipping is only jumping to the end.
    /// </summary>
    public class MenuVoyage : MonoBehaviour
    {
        public enum Stop { Options = -1, Home = 0, Play = 1 }

        enum Trip { None, HomeToOptions, OptionsToHome, HomeToPlay, PlayToHome, Depart, ComeBack }

        /// <summary>Distance between two stops, in units of the page.</summary>
        const float Leg = 2100f;
        // the pirate on his island (feet), how far the boat's deck is from there, and how far the boat sails in the world
        const float PirateX = 1275f, PirateFeet = 651f, DeckX = 218f, DeckY = 216f, Sail = 778f;
        const float BoatX = 1412f, BoatY = 843f, BoatWidth = 480f, BoatHeight = 156f, OtherX = -920f;

        // how long each trip lasts, titles and pages included
        const float OptionsTime = 0.85f, JumpTime = 0.42f, GoTime = 1.47f, BackTime = 1.42f, DepartTime = 1.7f, ComeBackTime = 1.3f;

        /// <summary>Something that comes down from the top of the screen when the camera arrives at its stop, and goes back up when it leaves.</summary>
        class Drop
        {
            public RectTransform rect;
            public Vector2 rest;
            public Stop stop;
            public float height, delay, duration;
            public Image veil;
            public float veilAlpha, shown;
        }

        readonly List<(RectTransform rect, float factor)> _layers = new List<(RectTransform, float)>();
        readonly List<Drop> _drops = new List<Drop>();
        RectTransform _root, _world, _other, _ship, _foamShip, _carrier;
        RectTransform[] _hulls;
        Image[] _foam;
        Image _pirate;
        SpriteAnim _idle, _jump, _fall;
        float _look = 1f;

        Trip _trip;
        Stop _stop;
        float _t, _camera, _away;
        int _frame;
        bool _ending, _jumped, _landed;
        Action _arrived;
        TaskCompletionSource<bool> _departed;

        /// <summary>Covers the screen during a trip: nothing can be clicked under it.</summary>
        public RectTransform Blocker { get; private set; }

        /// <summary>Where the title's signs are planted (moves with the island).</summary>
        public RectTransform HomeLand { get; private set; }

        /// <summary>Where the options' signs and sheet are (moves with their island).</summary>
        public RectTransform OptionsLand { get; private set; }

        /// <summary>The pirate; his parent is placed at his feet, for the name above his head.</summary>
        public Image Pirate => _pirate;
        public RectTransform PirateSpot => _carrier;

        public bool Moving => _trip != Trip.None;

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
            // the sky has no detail from left to right: stretched, it fills any screen
            MenuKit.Picture(_world, "sky", MenuKit.Art("voyage_sky"), -960, 0, 3840, 708);
            var clouds = Layer("clouds", 0.18f);
            for (int i = -1; i < 2; i++) MenuKit.Picture(clouds, "clouds", MenuKit.Art("voyage_clouds"), -600 + i * 2688, 258, 2688, 450);
            var sea = Layer("sea", 0.7f); // faster than the boat on the screen, or it would seem to go backwards
            for (int i = -1; i < 2; i++)
            {
                // one picture out of two is a mirror image: they join without a seam
                var part = MenuKit.Picture(sea, "sea", MenuKit.Art("voyage_sea"), -1500 + i * 4608 + 2304, 708, 4608, 372).rectTransform;
                part.pivot = new Vector2(0.5f, 1f);
                part.localScale = new Vector3(i == 0 ? 1f : -1f, 1f, 1f);
            }

            var land = Layer("land", 1f);
            // another boat, off the options' island
            var other = _other = MenuKit.Group(land, "other-boat", OtherX, BoatY, BoatWidth, BoatHeight);
            MenuKit.Animated(other, MenuKit.Sheet("sail", 8, 9f), 174, -282);
            MenuKit.Animated(other, MenuKit.Sheet("boat", 6, 8f), 0, 0);
            MenuKit.Picture(land, "options-island", MenuKit.Art("isle_options"), -Leg, 0, 1920, 1080);
            MenuKit.Animated(land, MenuKit.Sheet("palm", 4, 6f), 36 - Leg, 344);
            MenuKit.Animated(land, MenuKit.Sheet("flag", 9, 10f), 738, 93);
            MenuKit.Picture(land, "home-island", MenuKit.Art("isle_home"), 0, 0, 1920, 1080);
            MenuKit.Animated(land, MenuKit.Sheet("palm", 4, 6f), 954, 132);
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

            OptionsLand = MenuKit.Group(Layer("options", 1f), "options-land", -Leg, 0, MenuStage.Width, MenuStage.Height);

            Blocker = UI.Stretch(_root, "blocker");
            var glass = Blocker.gameObject.AddComponent<Image>();
            glass.color = new Color(0, 0, 0, 0);
            glass.raycastTarget = true;
            Blocker.gameObject.SetActive(false);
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
        public void Dress(int skin, int variant)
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

        /// <summary>
        /// Makes a title or a page come down when the camera arrives at <paramref name="stop"/>. <paramref name="veil"/>: what darkens the scenery behind it.
        /// </summary>
        public void AddDrop(RectTransform rect, Stop stop, float height, float delay, float duration, Image veil = null)
        {
            var d = new Drop { rect = rect, rest = rect.anchoredPosition, stop = stop, height = height, delay = delay, duration = duration, veil = veil };
            if (veil != null) d.veilAlpha = veil.color.a;
            _drops.Add(d);
            Place(d, stop == _stop ? 1f : 0f);
        }

        static void Place(Drop d, float shown)
        {
            d.shown = shown;
            d.rect.anchoredPosition = d.rest + new Vector2(0, d.height * (1f - shown));
            if (d.veil == null) return;
            var c = d.veil.color;
            c.a = d.veilAlpha * Mathf.Clamp01(shown);
            d.veil.color = c;
        }

        // ---------------------------------------------------------------- Trips

        /// <summary>Travels to a stop next to the current one; <paramref name="arrived"/> runs at the end.</summary>
        public void Go(Stop to, Action arrived)
        {
            var trip = to == Stop.Options ? Trip.HomeToOptions : to == Stop.Play ? Trip.HomeToPlay : _stop == Stop.Play ? Trip.PlayToHome : Trip.OptionsToHome;
            _stop = to;
            Begin(trip, arrived);
        }

        /// <summary>The page goes up and the pirate sails away. The task ends when he is out of sight (or when the menu is gone).</summary>
        public Task Depart()
        {
            _departed = new TaskCompletionSource<bool>();
            Begin(Trip.Depart, null);
            return _departed.Task;
        }

        /// <summary>The room could not be reached: the pirate and the page come back.</summary>
        public void ComeBack(Action arrived) => Begin(Trip.ComeBack, arrived);

        /// <summary>Ends the trip at once.</summary>
        public void Skip()
        {
            if (!Moving || _ending) return;
            _t = Length(_trip);
            Evaluate();
            // the stop's buttons only come back on the next image: the key that skips must not press one of them
            _ending = true;
            _frame = Time.frameCount;
        }

        void Begin(Trip trip, Action arrived)
        {
            _trip = trip;
            _arrived = arrived;
            _t = 0f;
            _frame = Time.frameCount;
            _ending = _jumped = _landed = false;
            Blocker.gameObject.SetActive(true);
            Evaluate();
        }

        static float Length(Trip trip)
        {
            switch (trip)
            {
                case Trip.HomeToPlay: return GoTime;
                case Trip.PlayToHome: return BackTime;
                case Trip.Depart: return DepartTime;
                case Trip.ComeBack: return ComeBackTime;
                default: return OptionsTime;
            }
        }

        void Update()
        {
            if (_trip == Trip.None) { Apply(); return; }
            if (_ending)
            {
                if (Time.frameCount > _frame) End();
                return;
            }
            // a slow image (a loading) must not eat the trip
            _t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            Evaluate();
            bool last = _t >= Length(_trip) && DropsArrived();
            if (last) End();
            else if (Time.frameCount > _frame && SkipPressed()) Skip();
        }

        void End()
        {
            var trip = _trip;
            _t = 100f;
            Evaluate();
            _trip = Trip.None;
            _ending = false;
            // gone: the screen stays covered until the arena is loaded, or until he comes back
            if (trip == Trip.Depart)
            {
                _departed?.TrySetResult(true);
                return;
            }
            Blocker.gameObject.SetActive(false);
            var done = _arrived;
            _arrived = null;
            done?.Invoke();
        }

        // nobody waits forever for a boat that no longer exists
        void OnDestroy() => _departed?.TrySetResult(false);

        static bool SkipPressed()
        {
            var m = Mouse.current;
            if (m != null && m.leftButton.wasPressedThisFrame) return true;
            var k = Keyboard.current;
            if (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame)) return true;
            var g = Gamepad.current;
            return g != null && g.buttonSouth.wasPressedThisFrame;
        }

        // ---------------------------------------------------------------- Movement

        /// <summary>Places everything for the time <see cref="_t"/> of the current trip.</summary>
        void Evaluate()
        {
            float t = _t, sail = 0f, onBoard = 0f, rise = 0f, hullLook = 1f, look = 1f, dip = 0f, foam = 0f;
            _away = 0f;
            var pose = _idle;
            switch (_trip)
            {
                case Trip.HomeToOptions: _camera = -Leg * Curve(t / OptionsTime); break;
                case Trip.OptionsToHome: _camera = -Leg * (1f - Curve(t / OptionsTime)); break;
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
        void Apply()
        {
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

        // Title or page: 0 above the screen, 1 in place.
        float DropAt(Drop d, float t)
        {
            bool leaves = _trip == Trip.Depart || d.stop != _stop;
            // what was not there stays away
            if (leaves) return d.stop == From() ? 1f - Accelerate(t / 0.32f) : 0f;
            return Land((t - DropDelay(d)) / d.duration);
        }

        // on the way back from the sea, the title waits for the flag to have passed
        float DropDelay(Drop d) => _trip == Trip.PlayToHome ? d.delay + 0.28f : _trip == Trip.ComeBack ? 0.3f : d.delay;

        Stop From()
        {
            switch (_trip)
            {
                case Trip.OptionsToHome: return Stop.Options;
                case Trip.PlayToHome: case Trip.Depart: return Stop.Play;
                default: return Stop.Home;
            }
        }

        bool DropsArrived()
        {
            if (_trip == Trip.Depart) return true;
            foreach (var d in _drops) if (d.stop == _stop && _t < DropDelay(d) + d.duration) return false;
            return true;
        }

        void Sounds(bool jumped, bool landed)
        {
            // skipping goes straight to the landing
            if (jumped && !_jumped && !landed) AudioFx.Play(GameDatabase.I.sfx.jump, 0.5f);
            if (landed && !_landed) AudioFx.Play(GameDatabase.I.sfx.land, 0.6f);
            _jumped |= jumped;
            _landed |= landed;
        }

        // ---------------------------------------------------------------- Curves, all from 0 to 1

        /// <summary>The camera: a gentle start, a long slowing down (cubic-bezier .6, 0, .2, 1).</summary>
        static float Curve(float x)
        {
            x = Mathf.Clamp01(x);
            if (x <= 0f || x >= 1f) return x;
            float low = 0f, high = 1f;
            for (int i = 0; i < 16; i++)
            {
                float s = (low + high) * 0.5f, r = 1f - s;
                if (3f * r * r * s * 0.6f + 3f * r * s * s * 0.2f + s * s * s < x) low = s; else high = s;
            }
            float u = (low + high) * 0.5f;
            return 3f * (1f - u) * u * u + u * u * u;
        }

        static float Accelerate(float x) { x = Mathf.Clamp01(x); return x * x; }

        /// <summary>Comes down fast, goes a hair too far and settles.</summary>
        static float Land(float x)
        {
            x = Mathf.Clamp01(x) - 1f;
            return 1f + 1.9f * x * x * x + 0.9f * x * x;
        }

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
