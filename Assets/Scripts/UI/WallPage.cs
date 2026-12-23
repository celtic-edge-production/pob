using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// A screen of <see cref="MenuUI"/> made of posters nailed to the wall of the hold: a big one on the left, small ones on the right.
    /// It arrives and leaves in motion: the wall, then the posters one after the other.
    /// </summary>
    public abstract class WallPage : MonoBehaviour
    {
        /// <summary>Where the right side of the page is.</summary>
        protected const float Left = 870f, Width = 966f;
        protected const float SheetWidth = 640f, SheetHeight = 948f;
        protected static readonly Color Paper = new Color(0.925f, 0.839f, 0.651f), PaperLine = new Color(0.788f, 0.647f, 0.4f), PaperDark = new Color(0.812f, 0.663f, 0.427f);
        static readonly Color NailHead = new Color(0.43f, 0.44f, 0.56f);
        static readonly Vector2 SheetRest = new Vector2(452, -42);
        static readonly float[] Tilts = { 1.2f, -0.8f, 0.6f, -1f, 0.8f, -1.2f };

        /// <summary>A small poster.</summary>
        protected class Nailed
        {
            public GameObject root;
            public Vector2 rest;
            /// <summary>When it is nailed, and when it was last touched (it swings).</summary>
            public float nailed, swung = -10f;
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
        /// <summary>What comes from the top and from the bottom; <see cref="Foot"/> may be missing.</summary>
        protected RectTransform Head, Foot;
        RectTransform _sheet, _wall;
        /// <summary>When the big poster was last touched.</summary>
        protected float SheetSwung = -10f;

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

        /// <summary>The big poster, still blank. It is held by its nail, at the top, and swings around it.</summary>
        protected Transform MakeSheet(Transform page)
        {
            const float w = SheetWidth, h = SheetHeight;
            _sheet = UI.Rect(page, "sheet", new Vector2(0, 1), new Vector2(0.5f, 1), SheetRest, new Vector2(w, h + 14));
            MenuKit.Block(_sheet, "poster-shadow", new Color(0.08f, 0.07f, 0.1f, 0.5f), 0, 14, w, h);
            var paper = MenuKit.Block(_sheet, "poster", MenuKit.Ink, 0, 0, w, h).transform;
            MenuKit.Block(paper, "fill", Paper, 6, 6, w - 12, h - 12);
            MenuKit.Block(paper, "line", PaperLine, 15, 15, w - 30, h - 30);
            MenuKit.Block(paper, "inside", Paper, 19, 19, w - 38, h - 38);
            Nail(paper, w * 0.5f, 15f, 18f);
            return paper;
        }

        protected void MakeHead(Transform stage, string title)
        {
            Head = MenuKit.Group(stage, "head", 0, 0, MenuStage.Width, 140);
            MenuKit.Inked(MenuKit.Label(Head, title, 72, MenuKit.Cream, TextAnchor.MiddleLeft, Left, 38, 560, 80));
        }

        /// <summary>The place of a small poster, tilted around its middle, with its shadow.</summary>
        protected RectTransform Hang(Transform stage, Nailed poster, string name, float x, float y, float w, float h, float shadow)
        {
            var root = UI.Rect(stage, name, new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(x + w * 0.5f, -(y + h * 0.5f)), new Vector2(w, h));
            MenuKit.Block(root, "shadow", new Color(0.08f, 0.07f, 0.1f, 0.45f), 0, shadow, w, h);
            poster.root = root.gameObject;
            poster.rest = root.anchoredPosition;
            _nails.Add(poster);
            return root;
        }

        /// <summary>A nail with its middle at (x, y).</summary>
        protected static void Nail(Transform paper, float x, float y, float size)
        {
            float head = size > 12f ? 10f : size * 0.5f;
            MenuKit.Block(paper, "nail", MenuKit.Ink, x - size * 0.5f, y - size * 0.5f, size, size);
            MenuKit.Block(paper, "nail-head", NailHead, x - head * 0.5f, y - head * 0.5f, head, head);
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

        /// <summary>LB / RB turn the pages.</summary>
        protected void TurnWithPad(Pager pager)
        {
            var pad = Gamepad.current;
            if (pad == null || _motion != Motion.None || pager.count < 2 || TextField.Editing) return;
            int by = (pad.rightShoulder.wasPressedThisFrame ? 1 : 0) - (pad.leftShoulder.wasPressedThisFrame ? 1 : 0);
            if (by != 0) Turn(pager, by);
        }

        // ---------------------------------------------------------------- Arriving and leaving

        enum Motion { None, Enter, Leave }

        // seconds
        const float WallDown = 0.42f, SheetDown = 0.72f, FirstNail = 0.82f, EnterTime = 1.5f, WallUp = 0.24f, LeaveTime = 0.66f;
        /// <summary>The first time takes its time; after that, the player knows it.</summary>
        const float Again = 1.5f;
        /// <summary>Further than the edge of any screen.</summary>
        const float Out = 1700f;

        Motion _motion;
        float _t, _speed = 1f;
        int _frame, _heard;
        bool _ending, _seen, _covered;
        Action _cover, _arrived;

        /// <summary>Covers the screen while it moves: nothing can be clicked under it.</summary>
        public RectTransform Blocker { get; private set; }

        /// <param name="wall">What comes down behind the posters (null: it does not move).</param>
        public void Prepare(RectTransform screen, RectTransform wall)
        {
            _wall = wall;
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
                SheetSwung = -10f;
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
            SheetSwung = -10f;
            _t = 100f;
            Place();
            // the buttons only come back on the next image: the key that skips must not press one of them
            _ending = true;
            _frame = Time.frameCount;
        }

        /// <summary>Nails the small posters one after the other.</summary>
        protected void NailAll(float from, float step)
        {
            for (int i = 0; i < _nails.Count; i++)
            {
                _nails[i].nailed = from + i * step;
                _nails[i].swung = -10f;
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

        /// <summary>A poster that has just been touched swings, less and less.</summary>
        static float Swing(float since, float angle) => since < 0f || since > 1.2f ? 0f : angle * Mathf.Exp(-4.5f * since) * Mathf.Sin(15f * since);

        /// <summary>Everything where it must be now.</summary>
        void Place()
        {
            float now = Time.unscaledTime, wall = 0f, head = 0f, foot = 0f, sheet = 0f, spin = 0f, fall = -1f;
            if (_motion == Motion.Enter)
            {
                wall = Out * (1f - MenuVoyage.Accelerate(_t / WallDown));
                if (_t >= WallDown) Cover();
                // the big one falls along the wall and stops on its nail
                sheet = Out * (1f - MenuVoyage.Accelerate((_t - WallDown + 0.04f) / (SheetDown - WallDown - 0.04f)));
                if (_t >= SheetDown && SheetSwung < 0f) SheetSwung = now;
                head = 220f * (1f - MenuVoyage.Land((_t - 0.56f) / 0.34f));
                foot = 420f * (1f - MenuVoyage.Land((_t - 0.95f) / 0.36f));
                if (_t >= FirstNail && _nails[0].nailed == float.MaxValue) NailAll(now, NailStep / _speed);
                if (_wall != null) Hear(1, WallDown, Db.sfx.land, 0.9f, 0.7f);
                Hear(2, SheetDown, Db.sfx.place, 0.9f, 0.75f);
            }
            else if (_motion == Motion.Leave)
            {
                fall = _t;
                if (_t >= WallUp - 0.05f) Cover();
                wall = Out * MenuVoyage.Accelerate((_t - WallUp) / (LeaveTime - WallUp));
                head = 220f * MenuVoyage.Accelerate(_t / 0.24f);
                foot = 420f * MenuVoyage.Accelerate(_t / 0.3f);
                sheet = -Out * MenuVoyage.Accelerate(_t / 0.46f);
                spin = -16f * MenuVoyage.Accelerate(_t / 0.46f);
                Hear(1, 0f, Db.sfx.whoosh, 0.5f, 1f);
            }
            if (_wall != null) _wall.anchoredPosition = new Vector2(0, wall);
            Head.anchoredPosition = new Vector2(0, head);
            if (Foot != null) Foot.anchoredPosition = new Vector2(0, -foot);
            _sheet.anchoredPosition = SheetRest + new Vector2(0, sheet);
            _sheet.localRotation = Quaternion.Euler(0, 0, spin + Swing(now - SheetSwung, _motion == Motion.Enter ? 4.5f : 2f));

            for (int i = 0; i < _nails.Count; i++)
            {
                var p = _nails[i];
                var rt = (RectTransform)p.root.transform;
                float u = Mathf.Clamp01((now - p.nailed) / 0.13f);
                if (u >= 1f && !p.heard)
                {
                    p.heard = true;
                    p.swung = now;
                    // many small ones: not a sound for each
                    if (p.root.activeSelf && i % Mathf.Max(1, Mathf.RoundToInt(0.06f / NailStep)) == 0) AudioFx.Play(Db.sfx.place, 0.45f, 0.03f, 1.05f + 0.3f * i / _nails.Count);
                }
                float drop = 0f, turn = 0f;
                if (fall >= 0f)
                {
                    // each at its own moment, and not all on the same side
                    float g = MenuVoyage.Accelerate((fall - 0.025f * ((i * 2) % 5)) / 0.42f);
                    drop = -Out * g;
                    turn = (i % 2 == 0 ? 38f : -30f) * g;
                }
                rt.anchoredPosition = p.rest + new Vector2(0, drop);
                rt.localScale = u <= 0f ? Vector3.zero : Vector3.one * Mathf.Lerp(1.45f, 1f, u * u);
                rt.localRotation = Quaternion.Euler(0, 0, Tilts[i % Tilts.Length] + turn + (1f - u) * 9f + Swing(now - p.swung, i % 2 == 0 ? 4f : -4f));
            }
        }
    }
}
