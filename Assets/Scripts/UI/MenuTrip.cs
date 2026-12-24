using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// A scenery of the main menu with a camera that travels between the title and "Jouer", and a pirate who leaves when a room is chosen:
    /// the islands (<see cref="MenuVoyage"/>) or the ship (<see cref="MenuShip"/>). Pressing a key, a button or the mouse during a trip ends it at once.
    /// Everything is computed from the time since the trip began (<see cref="Evaluate"/>): skipping is only jumping to the end.
    /// </summary>
    public abstract class MenuTrip : MonoBehaviour
    {
        public enum Stop { Home = 0, Play = 1 }

        protected enum Trip { None, HomeToPlay, PlayToHome, Depart, ComeBack }

        /// <summary>Something that comes down from the top of the screen when the camera arrives at its stop, and goes back up when it leaves.</summary>
        protected class Drop
        {
            public RectTransform rect;
            public Vector2 rest;
            public Stop stop;
            public float height, delay, duration;
        }

        protected readonly List<Drop> _drops = new List<Drop>();
        protected Trip _trip;
        protected Stop _stop;
        /// <summary>Seconds since the trip began.</summary>
        protected float _t;
        int _frame;
        bool _ending;
        Action _arrived;
        TaskCompletionSource<bool> _departed;

        /// <summary>Covers the screen during a trip: nothing can be clicked under it.</summary>
        public RectTransform Blocker { get; private set; }

        /// <summary>Where the title's signs are (moves with the scenery).</summary>
        public RectTransform HomeLand { get; protected set; }

        /// <summary>The pirate; his parent is placed at his feet, for the name above his head.</summary>
        public abstract Image Pirate { get; }
        public abstract RectTransform PirateSpot { get; }

        public bool Moving => _trip != Trip.None;

        /// <summary>The player's character and outfit.</summary>
        public abstract void Dress(int skin, int variant);

        /// <summary>Places everything for the time <see cref="_t"/> of the current trip.</summary>
        protected abstract void Evaluate();

        /// <summary>At every image, trip or not: what always moves.</summary>
        protected abstract void Apply();

        protected abstract float Length(Trip trip);

        /// <summary>A trip begins.</summary>
        protected virtual void Started() { }

        protected void MakeBlocker(Transform parent)
        {
            Blocker = UI.Stretch(parent, "blocker");
            var glass = Blocker.gameObject.AddComponent<Image>();
            glass.color = new Color(0, 0, 0, 0);
            glass.raycastTarget = true;
            Blocker.gameObject.SetActive(false);
        }

        // ---------------------------------------------------------------- Titles and pages

        /// <summary>Makes a title or a page come down when the camera arrives at <paramref name="stop"/>.</summary>
        public void AddDrop(RectTransform rect, Stop stop, float height, float delay, float duration)
        {
            var d = new Drop { rect = rect, rest = rect.anchoredPosition, stop = stop, height = height, delay = delay, duration = duration };
            _drops.Add(d);
            Place(d, stop == _stop ? 1f : 0f);
        }

        /// <summary>Title or page: 0 above the screen, 1 in place.</summary>
        protected virtual float DropAt(Drop d, float t) => 1f;

        protected virtual float DropDelay(Drop d) => d.delay;

        protected static void Place(Drop d, float shown) => d.rect.anchoredPosition = d.rest + new Vector2(0, d.height * (1f - shown));

        protected Stop From()
        {
            switch (_trip)
            {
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

        // ---------------------------------------------------------------- Trips

        /// <summary>Travels to the other stop; <paramref name="arrived"/> runs at the end.</summary>
        public void Go(Stop to, Action arrived)
        {
            var trip = to == Stop.Play ? Trip.HomeToPlay : Trip.PlayToHome;
            _stop = to;
            Begin(trip, arrived);
        }

        /// <summary>The page goes up and the pirate leaves. The task ends when he is out of sight (or when the menu is gone).</summary>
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
            _ending = false;
            Started();
            Blocker.gameObject.SetActive(true);
            Evaluate();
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

        // nobody waits forever for a pirate who no longer exists
        void OnDestroy() => _departed?.TrySetResult(false);

        internal static bool SkipPressed()
        {
            var m = Mouse.current;
            if (m != null && m.leftButton.wasPressedThisFrame) return true;
            var k = Keyboard.current;
            if (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame)) return true;
            var g = Gamepad.current;
            return g != null && PadStyle.Confirm(g).wasPressedThisFrame;
        }

        // ---------------------------------------------------------------- Curves, all from 0 to 1

        /// <summary>The camera: a gentle start, a long slowing down (cubic-bezier .6, 0, .2, 1).</summary>
        protected static float Curve(float x)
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

        internal static float Accelerate(float x) { x = Mathf.Clamp01(x); return x * x; }

        /// <summary>Comes down fast, goes a hair too far and settles.</summary>
        internal static float Land(float x)
        {
            x = Mathf.Clamp01(x) - 1f;
            return 1f + 1.9f * x * x * x + 0.9f * x * x;
        }
    }
}
