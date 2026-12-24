using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// A screen of <see cref="MenuUI"/> set in the hold of the ship: things hang on its wall, some big, and many small ones.
    /// It arrives and leaves in motion: the wall, then what hangs on it, one after the other.
    /// </summary>
    public abstract class WallPage : MonoBehaviour
    {
        /// <summary>The hold is drawn with pixels of this size, on a page of 1920 x 1080.</summary>
        protected const float Pixel = 4f;

        /// <summary>A small thing on the wall: a poster, a medal.</summary>
        protected class Nailed
        {
            public GameObject root;
            public Vector2 rest;
            /// <summary>When it is put there, and when it was last touched (it hops).</summary>
            public float nailed, touched = -10f;
            public bool heard = true;
        }

        /// <summary>"&lt; 1 / 2 &gt;", only there when there is more than one page.</summary>
        protected class Pager
        {
            public GameObject root;
            public Text label;
            public int page, count;

            public void Turn(int by) => page = ((page + by) % count + count) % count;
        }

        readonly List<Nailed> _nails = new List<Nailed>();
        /// <summary>What comes from the top and from the bottom, and the big poster; each may be missing.</summary>
        protected RectTransform Head, Foot, Sheet;
        RectTransform _wall;
        Vector2 _sheetRest;
        /// <summary>When the big poster was last touched.</summary>
        protected float SheetTouched = -10f;

        protected static GameDatabase Db => GameDatabase.I;

        /// <summary>Seconds between two small posters.</summary>
        protected virtual float NailStep => 0.085f;

        public abstract bool HasPages { get; }

        /// <summary>The first button for the gamepad.</summary>
        public abstract Selectable Current { get; }

        /// <summary>Back on this screen: everything up to date.</summary>
        public abstract void Open();

        /// <summary>Turns the pages of <paramref name="pager"/>, and shows the new one.</summary>
        protected abstract void Turn(Pager pager, int by);

        // ---------------------------------------------------------------- Building

        /// <summary>A picture of Resources/Menu/Cale, in pixels of the hold (its place too: from the top left corner of the page).</summary>
        protected static Image Piece(Transform parent, string art, float x, float y)
        {
            var sprite = MenuKit.Art("Cale/" + art);
            var size = sprite != null ? sprite.rect.size * Pixel : Vector2.zero;
            return MenuKit.Picture(parent, art, sprite, x * Pixel, y * Pixel, size.x, size.y);
        }

        /// <summary>The place of a small thing. It is held by its middle.</summary>
        protected RectTransform Hang(Transform stage, Nailed thing, string name, float x, float y, float w, float h)
        {
            var root = UI.Rect(stage, name, new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(x + w * 0.5f, -(y + h * 0.5f)), new Vector2(w, h));
            thing.root = root.gameObject;
            thing.rest = root.anchoredPosition;
            _nails.Add(thing);
            return root;
        }

        protected Pager MakePager(Transform parent, float x, float y, int items, int perPage)
        {
            var pager = new Pager { count = Mathf.Max(1, (items + perPage - 1) / perPage) };
            var group = MenuKit.Group(parent, "pager", x, y, 270, 60);
            MenuKit.Knob(group, "<", () => Turn(pager, -1), 0, 0, 60, 60, 36);
            pager.label = MenuKit.Inked(MenuKit.Label(group, "", 34, MenuKit.Cream, TextAnchor.MiddleCenter, 60, 0, 150, 58));
            MenuKit.Knob(group, ">", () => Turn(pager, 1), 210, 0, 60, 60, 36);
            pager.root = group.gameObject;
            pager.root.SetActive(pager.count > 1);
            return pager;
        }

        /// <summary>Neither arriving nor leaving.</summary>
        protected bool Still => _motion == Motion.None;

        /// <summary>LB / RB turn the pages.</summary>
        protected void TurnWithPad(Pager pager)
        {
            int by = pager.count < 2 ? 0 : PadStep();
            if (by != 0) Turn(pager, by);
        }

        /// <summary>1 when RB has just been pressed, -1 for LB, else 0.</summary>
        protected int PadStep()
        {
            var pad = Gamepad.current;
            if (pad == null || !Still || TextField.Editing) return 0;
            return (pad.rightShoulder.wasPressedThisFrame ? 1 : 0) - (pad.leftShoulder.wasPressedThisFrame ? 1 : 0);
        }

        // ---------------------------------------------------------------- Arriving and leaving

        enum Motion { None, Enter, Leave }

        // seconds
        const float WallDown = 0.42f, SheetDown = 0.72f, FirstNail = 0.82f, FirstNailAlone = 0.56f, EnterTime = 1.5f, WallUp = 0.24f, LeaveTime = 0.66f;
        /// <summary>The first time takes its time; after that, the player knows it.</summary>
        const float Again = 1.5f;
        /// <summary>Further than the edge of any screen.</summary>
        const float Out = 1700f;
        /// <summary>From there, what comes from the bottom is under the edge of the page.</summary>
        const float Low = 540f;
        /// <summary>What a tall screen (16:10, 4:3) shows above the page.</summary>
        const float Above = 380f;

        Motion _motion;
        float _t, _speed = 1f;
        int _frame, _heard;
        bool _ending, _seen, _covered;
        Action _cover, _arrived;
        Action<float> _sink;

        /// <summary>Covers the screen while it moves: nothing can be clicked under it.</summary>
        public RectTransform Blocker { get; private set; }

        /// <param name="wall">What comes down first (null: it does not move).</param>
        /// <param name="sink">The wall comes from below, because the camera goes down: told how far it is, from 0 to 1.</param>
        public void Prepare(RectTransform screen, RectTransform wall, Action<float> sink = null)
        {
            _wall = wall;
            _sink = sink;
            if (Sheet != null) _sheetRest = Sheet.anchoredPosition;
            Blocker = UI.Stretch(screen, "blocker");
            var glass = Blocker.gameObject.AddComponent<Image>();
            glass.color = Color.clear;
            Blocker.gameObject.SetActive(false);
        }

        /// <param name="covered">The wall hides what was there before.</param>
        public void Enter(Action covered, Action arrived) => Begin(Motion.Enter, covered, arrived);

        /// <param name="uncover">The wall is about to go up: what is behind must be there.</param>
        public void Leave(Action uncover, Action gone) => Begin(Motion.Leave, uncover, gone);

        void Begin(Motion motion, Action cover, Action arrived)
        {
            _motion = motion;
            _cover = cover;
            _arrived = arrived;
            _t = 0f;
            _heard = 0;
            _frame = Time.frameCount;
            _ending = _covered = false;
            _speed = motion == Motion.Enter && _seen ? Again : 1f;
            if (motion == Motion.Enter)
            {
                // not before their turn (the times are set when the first one comes)
                foreach (var p in _nails) p.nailed = float.MaxValue;
                SheetTouched = -10f;
                // without a wall to come down, the title leaves at once
                if (_wall == null) { _t = WallDown; Cover(); }
            }
            else if (_wall == null) Cover();
            _seen = true;
            Blocker.gameObject.SetActive(true);
            Place();
        }

        void Cover()
        {
            if (_covered) return;
            _covered = true;
            _cover?.Invoke();
        }

        /// <summary>Ends the movement at once.</summary>
        public void Skip()
        {
            if (_motion == Motion.None || _ending) return;
            Cover();
            foreach (var p in _nails) { p.nailed = 0f; p.heard = true; }
            _heard = 99;
            SheetTouched = -10f;
            _t = 100f;
            Place();
            // the buttons only come back on the next image: the key that skips must not press one of them
            _ending = true;
            _frame = Time.frameCount;
        }

        /// <summary>Puts the small things in their place, one after the other.</summary>
        protected void NailAll(float from, float step)
        {
            for (int i = 0; i < _nails.Count; i++)
            {
                _nails[i].nailed = from + i * step;
                _nails[i].touched = -10f;
                _nails[i].heard = false;
            }
        }

        /// <summary>To call at every image.</summary>
        protected void Move()
        {
            if (_motion != Motion.None)
            {
                if (_ending)
                {
                    if (Time.frameCount > _frame) { End(); return; }
                }
                else
                {
                    // a slow image must not eat the movement
                    _t += Mathf.Min(Time.unscaledDeltaTime, 0.05f) * _speed;
                    if (_t >= (_motion == Motion.Enter ? EnterTime : LeaveTime)) { End(); return; }
                    if (Time.frameCount > _frame && MenuVoyage.SkipPressed()) { Skip(); return; }
                }
            }
            Place();
        }

        void End()
        {
            bool leaving = _motion == Motion.Leave;
            Cover();
            if (!leaving)
            {
                _motion = Motion.None;
                Place();
            }
            _motion = Motion.None;
            _ending = false;
            if (leaving) _sink?.Invoke(0f);
            Blocker.gameObject.SetActive(false);
            var done = _arrived;
            _arrived = _cover = null;
            done?.Invoke();
        }

        /// <summary>Plays a sound once, when its moment has come.</summary>
        void Hear(int order, float at, AudioClip clip, float volume, float pitch)
        {
            if (_t < at || _heard >= order) return;
            _heard = order;
            AudioFx.Play(clip, volume, 0.04f, pitch);
        }

        /// <summary>What has just been touched hops on its nail. Never a rotation: turned pixels are ugly.</summary>
        static float Hop(float since, float height)
        {
            if (since < 0f || since > 0.3f) return 0f;
            float up = since < 0.18f ? Mathf.Sin(since / 0.18f * Mathf.PI) : 0.3f * Mathf.Sin((since - 0.18f) / 0.12f * Mathf.PI);
            return Mathf.Round(height * up / Pixel) * Pixel;
        }

        /// <summary>There is a big poster, and it is not the one of another page.</summary>
        bool HasSheet => Sheet != null && Sheet.gameObject.activeSelf;

        /// <summary>Everything where it must be now.</summary>
        void Place()
        {
            float now = Time.unscaledTime, wall = 0f, head = 0f, foot = 0f, sheet = 0f, fall = -1f;
            if (_motion == Motion.Enter)
            {
                wall = Out * (1f - MenuVoyage.Accelerate(_t / WallDown));
                if (_t >= WallDown) Cover();
                // the big one falls along the wall and stops on its nail
                sheet = Out * (1f - MenuVoyage.Accelerate((_t - WallDown + 0.04f) / (SheetDown - WallDown - 0.04f)));
                if (_t >= SheetDown && SheetTouched < 0f) SheetTouched = now;
                head = 1f - MenuVoyage.Land((_t - 0.56f) / 0.34f);
                foot = Low * (1f - MenuVoyage.Land((_t - 0.95f) / 0.36f));
                if (_t >= (HasSheet ? FirstNail : FirstNailAlone) && _nails[0].nailed == float.MaxValue) NailAll(now, NailStep / _speed);
                if (_wall != null) Hear(1, WallDown, Db.sfx.land, 0.9f, 0.7f);
                if (HasSheet) Hear(2, SheetDown, Db.sfx.place, 0.9f, 0.75f);
            }
            else if (_motion == Motion.Leave)
            {
                fall = _t;
                if (_t >= WallUp - 0.05f) Cover();
                wall = Out * MenuVoyage.Accelerate((_t - WallUp) / (LeaveTime - WallUp));
                head = MenuVoyage.Accelerate(_t / 0.24f);
                foot = Low * MenuVoyage.Accelerate(_t / 0.3f);
                sheet = -Out * MenuVoyage.Accelerate(_t / 0.46f);
                Hear(1, 0f, Db.sfx.whoosh, 0.5f, 1f);
            }
            if (_sink != null)
            {
                // starts and stops gently, instead of falling
                float low = _motion == Motion.Enter ? 1f - Mathf.Clamp01(_t / WallDown) : wall / Out;
                if (_motion == Motion.Enter) low = low * low * (3f - 2f * low);
                wall = -Out * low;
                if (_motion != Motion.None) _sink(1f - low);
            }
            if (_wall != null) _wall.anchoredPosition = new Vector2(0, wall);
            if (Head != null) Head.anchoredPosition = new Vector2(0, head * (Head.sizeDelta.y + Above));
            if (Foot != null) Foot.anchoredPosition = new Vector2(0, -foot);
            if (Sheet != null) Sheet.anchoredPosition = _sheetRest + new Vector2(0, sheet + Hop(now - SheetTouched, 8f));

            for (int i = 0; i < _nails.Count; i++)
            {
                var p = _nails[i];
                var rt = (RectTransform)p.root.transform;
                float u = Mathf.Clamp01((now - p.nailed) / 0.13f);
                if (u >= 1f && !p.heard)
                {
                    p.heard = true;
                    p.touched = now;
                    // many small ones: not a sound for each
                    if (p.root.activeSelf && i % Mathf.Max(1, Mathf.RoundToInt(0.06f / NailStep)) == 0) AudioFx.Play(Db.sfx.place, 0.45f, 0.03f, 1.05f + 0.3f * i / _nails.Count);
                }
                float drop = 0f;
                if (fall >= 0f)
                {
                    // each at its own moment
                    drop = -Out * MenuVoyage.Accelerate((fall - 0.025f * ((i * 2) % 5)) / 0.42f);
                }
                rt.anchoredPosition = p.rest + new Vector2(0, drop + Hop(now - p.touched, 12f));
                rt.localScale = u <= 0f ? Vector3.zero : Vector3.one * Mathf.Lerp(1.25f, 1f, u * u);
            }
        }
    }
}
