using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The "Mon pirate" screen of <see cref="MenuUI"/>: the player's wanted poster (character, name, level), the crew's posters to choose a character, and the outfits.
    /// Everything comes from the lists of <see cref="GameDatabase"/>, in pages when there is more than fits. A locked character is a black
    /// silhouette without a name. The screen arrives and leaves in motion: a wall, then posters nailed to it one after the other.
    /// </summary>
    public class PiratePage : MonoBehaviour
    {
        const int Columns = 3, Rows = 2, PerPage = Columns * Rows, OutfitsPerPage = 9;
        const float Left = 870f, Width = 966f;
        // the picture of the big poster
        const float PictureWidth = 520f, PictureHeight = 450f, Ground = 36f;
        static readonly Color Paper = new Color(0.925f, 0.839f, 0.651f), PaperLine = new Color(0.788f, 0.647f, 0.4f), PaperDark = new Color(0.812f, 0.663f, 0.427f),
            Chosen = new Color(1f, 0.54f, 0.12f), Gold = new Color(1f, 0.81f, 0.44f), NailHead = new Color(0.43f, 0.44f, 0.56f);
        static readonly Vector2 SheetRest = new Vector2(452, -42);
        static readonly float[] Tilts = { 1.2f, -0.8f, 0.6f, -1f, 0.8f, -1.2f };

        class Poster
        {
            public GameObject root;
            public Vector2 rest;
            public MenuKit.Card card;
            public Image portrait;
            public Text name, level;
            public GameObject badge;
            /// <summary>When it is nailed, and when it was last touched (it swings).</summary>
            public float nailed, swung;
            public bool heard;
        }

        class Outfit
        {
            public MenuKit.Card card;
            public Image[] stripes;
            public Image padlock;
        }

        /// <summary>"&lt; 1 / 2 &gt;", only there when there is more than one page.</summary>
        class Pager
        {
            public GameObject root;
            public Text label;
            public int page, count;

            public void Turn(int by) => page = ((page + by) % count + count) % count;
        }

        readonly List<Poster> _posters = new List<Poster>();
        readonly List<Outfit> _outfits = new List<Outfit>();
        Pager _crew, _wardrobe;
        Image _hero, _xp;
        GameObject _heroLock;
        Text _heroLevel, _outfitName, _level, _stats, _nameHint;
        TextField _name;
        int _skin, _variant;
        RectTransform _sheet, _head, _foot, _wall;
        float _sheetSwung = -10f;

        static GameDatabase Db => GameDatabase.I;

        public bool HasPages => _crew.count > 1;

        /// <summary>The poster of the chosen character, for the gamepad.</summary>
        public Selectable Current => _posters[_skin % PerPage].card.button;

        /// <param name="stage">A page of 1920 x 1080.</param>
        public static PiratePage Create(RectTransform stage)
        {
            var p = stage.gameObject.AddComponent<PiratePage>();
            p.BuildPoster(stage);
            p.BuildCrew(stage);
            p.BuildOutfits(stage);
            p.Open();
            return p;
        }

        /// <summary>Back on this screen: what the player wears, on the pages where it is.</summary>
        public void Open()
        {
            var p = Profile.Data;
            _skin = Profile.IsSkinUnlocked(p.skin) ? Mathf.Clamp(p.skin, 0, Db.skins.Length - 1) : 0;
            _variant = Profile.IsVariantUnlocked(p.variant) ? Mathf.Clamp(p.variant, 0, Db.variants.Length - 1) : 0;
            _crew.page = _skin / PerPage;
            _wardrobe.page = _variant / OutfitsPerPage;
            Refresh();
        }

        // ---------------------------------------------------------------- The player's poster

        void BuildPoster(Transform page)
        {
            // held by its nail, at the top: it swings around it
            _sheet = UI.Rect(page, "sheet", new Vector2(0, 1), new Vector2(0.5f, 1), SheetRest, new Vector2(640, 962));
            Transform stage = _sheet;
            const float w = 640f, h = 948f, x = (w - PictureWidth) * 0.5f, inner = PictureWidth;
            MenuKit.Block(stage, "poster-shadow", new Color(0.08f, 0.07f, 0.1f, 0.5f), 0, 14, w, h);
            var paper = MenuKit.Block(stage, "poster", MenuKit.Ink, 0, 0, w, h).transform;
            MenuKit.Block(paper, "fill", Paper, 6, 6, w - 12, h - 12);
            MenuKit.Block(paper, "line", PaperLine, 15, 15, w - 30, h - 30);
            MenuKit.Block(paper, "inside", Paper, 19, 19, w - 38, h - 38);
            MenuKit.Label(paper, Loc.T("pirate.wanted"), 100, MenuKit.Ink, TextAnchor.MiddleCenter, 20, 30, w - 40, 112);
            MenuKit.Block(paper, "nail", MenuKit.Ink, w * 0.5f - 9, 6, 18, 18);
            MenuKit.Block(paper, "nail-head", NailHead, w * 0.5f - 5, 10, 10, 10);
            MenuKit.Label(paper, Loc.T("pirate.wanted.for"), 28, MenuKit.Brown, TextAnchor.MiddleCenter, 20, 142, w - 40, 38, false);

            var picture = MenuKit.Block(paper, "picture", MenuKit.Ink, x - 6, 190, PictureWidth + 12, PictureHeight + 12).transform;
            MenuKit.Block(picture, "wall", PaperDark, 6, 6, PictureWidth, PictureHeight);
            MenuKit.Block(picture, "ground-line", MenuKit.Ink, 6, 6 + PictureHeight - Ground, PictureWidth, 6);
            MenuKit.Block(picture, "ground", MenuKit.Wood, 6, 12 + PictureHeight - Ground, PictureWidth, Ground - 6);
            _hero = MenuKit.Picture(picture, "hero", null, 0, 0, 0, 0);
            var locked = MenuKit.Block(picture, "locked", MenuKit.Ink, PictureWidth - 176, 18, 170, 46);
            MenuKit.Picture(locked.transform, "lock", Db.lockIcon, 12, 9, 24, 27);
            _heroLevel = MenuKit.Label(locked.transform, "", 28, Gold, TextAnchor.MiddleLeft, 46, 0, 122, 44);
            _heroLock = locked.gameObject;

            _nameHint = MenuKit.Label(paper, "", 25, MenuKit.Brown, TextAnchor.MiddleCenter, 20, 666, w - 40, 32, false);
            _name = MenuKit.Input(paper, Loc.T("pirate.name"), Profile.Data.playerName, NameRules.MaxLength, x, 700, inner, 76, 58, TextAnchor.MiddleCenter);
            // written on the paper itself, over a dashed line
            _name.GetComponent<Image>().color = Color.clear;
            _name.idleColor = Color.clear;
            _name.focusColor = new Color(1f, 0.97f, 0.9f, 0.6f);
            for (float d = 0; d < inner; d += 18) MenuKit.Block(paper, "dash", MenuKit.Wood, x + d, 778, Mathf.Min(11, inner - d), 5);
            _name.EndEdit += v => CommitName();

            _level = MenuKit.Label(paper, "", 34, MenuKit.Ink, TextAnchor.MiddleLeft, x, 812, 200, 44);
            MenuKit.Block(paper, "xp-line", MenuKit.Ink, x + 180, 822, inner - 180, 26);
            MenuKit.Block(paper, "xp-back", PaperLine, x + 184, 826, inner - 188, 18);
            _xp = MenuKit.Block(paper, "xp", new Color(0.31f, 0.6f, 0.23f), x + 184, 826, 0, 18);
            _stats = MenuKit.Label(paper, "", 28, MenuKit.Brown, TextAnchor.MiddleLeft, x, 866, inner, 40, false);
        }

        /// <summary>Keeps what is in the name field, within the rules (a random name if nothing is left).</summary>
        public void CommitName()
        {
            string n = NameRules.Clean(_name.text);
            Profile.Data.playerName = n.Length == 0 ? Profile.RandomName() : n;
            Profile.Save();
            if (_name.text != Profile.Data.playerName) _name.text = Profile.Data.playerName;
        }

        // ---------------------------------------------------------------- The crew

        void BuildCrew(Transform stage)
        {
            _head = MenuKit.Group(stage, "head", 0, 0, MenuStage.Width, 140);
            MenuKit.Inked(MenuKit.Label(_head, Loc.T("menu.pirate"), 72, MenuKit.Cream, TextAnchor.MiddleLeft, Left, 38, 560, 80));
            _crew = MakePager(_head, Left + Width - 270, 48, Db.skins.Length, PerPage);
            const float w = 302f, h = 296f;
            for (int i = 0; i < PerPage; i++)
            {
                int slot = i;
                float x = Left + i % Columns * (w + 30), y = 146 + i / Columns * (h + 24);
                // tilted around its middle, with its shadow
                var root = UI.Rect(stage, "wanted-" + i, new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(x + w * 0.5f, -(y + h * 0.5f)), new Vector2(w, h));
                MenuKit.Block(root, "shadow", new Color(0.08f, 0.07f, 0.1f, 0.45f), 0, 9, w, h);
                var c = new Poster { root = root.gameObject, rest = root.anchoredPosition, nailed = 0f, swung = -10f, heard = true, card = MenuKit.MakeCard(root, "skin-" + i, () => ChooseSkin(_crew.page * PerPage + slot), 0, 0, w, h) };
                c.card.line.color = MenuKit.Ink;
                MenuKit.Block(c.card.Root, "nail", MenuKit.Ink, w * 0.5f - 6, 14, 12, 12);
                MenuKit.Block(c.card.Root, "nail-head", NailHead, w * 0.5f - 3, 17, 6, 6);
                c.portrait = MenuKit.Picture(c.card.Root, "portrait", null, 0, 0, 0, 0);
                c.name = MenuKit.Label(c.card.Root, "", 28, MenuKit.Ink, TextAnchor.MiddleCenter, 10, 244, w - 20, 38);
                c.name.verticalOverflow = VerticalWrapMode.Truncate;
                c.name.resizeTextForBestFit = true;
                c.name.resizeTextMinSize = 16;
                c.name.resizeTextMaxSize = 28;
                var badge = MenuKit.Block(c.card.Root, "badge", MenuKit.Ink, w - 130, 14, 116, 40);
                MenuKit.Picture(badge.transform, "lock", Db.lockIcon, 10, 6, 24, 27);
                c.level = MenuKit.Label(badge.transform, "", 24, MenuKit.Cream, TextAnchor.MiddleLeft, 42, 0, 74, 38, false);
                c.badge = badge.gameObject;
                _posters.Add(c);
            }
        }

        Pager MakePager(Transform parent, float x, float y, int items, int perPage)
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

        // ---------------------------------------------------------------- The outfits

        void BuildOutfits(Transform stage)
        {
            _foot = MenuKit.Group(stage, "foot", 0, 0, MenuStage.Width, MenuStage.Height);
            var frame = MenuKit.Frame(_foot, "outfits", Left, 800, Width, 190);
            MenuKit.Label(frame, Loc.T("pirate.outfit"), 36, MenuKit.Ink, TextAnchor.MiddleLeft, 30, 18, 160, 46);
            _wardrobe = MakePager(frame, 180, 16, Db.variants.Length, OutfitsPerPage);
            _wardrobe.root.transform.localScale = Vector3.one * 0.8f;
            _wardrobe.label.color = MenuKit.Ink;
            _wardrobe.label.GetComponent<InkOutline>().enabled = false;
            _outfitName = MenuKit.Label(frame, "", 28, MenuKit.Brown, TextAnchor.MiddleRight, 420, 18, Width - 450, 46, false);
            const float w = 89f, h = 84f;
            for (int i = 0; i < OutfitsPerPage; i++)
            {
                int slot = i;
                var c = new Outfit { card = MenuKit.MakeCard(frame, "outfit-" + i, () => ChooseVariant(_wardrobe.page * OutfitsPerPage + slot), 30 + i * (w + 13), 78, w, h), stripes = new Image[3] };
                c.stripes[0] = MenuKit.Block(c.card.Root, "main", Color.white, 6, 6, w - 12, 36);
                c.stripes[1] = MenuKit.Block(c.card.Root, "second", Color.white, 6, 42, w - 12, 18);
                c.stripes[2] = MenuKit.Block(c.card.Root, "third", Color.white, 6, 60, w - 12, 18);
                c.padlock = MenuKit.Picture(c.card.Root, "lock", Db.lockIcon, w * 0.5f - 16, 24, 32, 36);
                _outfits.Add(c);
            }
        }

        // ---------------------------------------------------------------- Choosing

        void ChooseSkin(int skin)
        {
            _skin = skin;
            bool ok = Profile.IsSkinUnlocked(skin);
            if (ok) { Profile.Data.skin = skin; Profile.Save(); }
            Refresh();
            _posters[skin % PerPage].swung = _sheetSwung = Time.unscaledTime;
            Bounce(ok);
        }

        void ChooseVariant(int variant)
        {
            _variant = variant;
            bool ok = Profile.IsVariantUnlocked(variant);
            if (ok) { Profile.Data.variant = variant; Profile.Save(); }
            Refresh();
            Bounce(ok);
        }

        void Bounce(bool mine)
        {
            var s = _hero.rectTransform.localScale;
            _hero.rectTransform.localScale = new Vector3(Mathf.Sign(s.x) * 1.12f, 0.88f, 1f);
            if (mine) AudioFx.Play(Db.sfx.taunt, 0.6f, 0.15f);
            else AudioFx.Play(Db.sfx.denied, 0.4f);
        }

        // ---------------------------------------------------------------- Showing

        void Refresh()
        {
            var p = Profile.Data;
            bool skinOk = Profile.IsSkinUnlocked(_skin), outfitOk = Profile.IsVariantUnlocked(_variant);
            var variant = Db.Variant(_variant);

            // whole pixels, as big as fits in the picture
            MenuUI.Dress(_hero, _skin, skinOk ? _variant : 0, 6 + PictureWidth * 0.5f, 6 + PictureHeight - Ground, Fit(_skin, 6, PictureWidth - 20, PictureHeight - Ground - 10));
            // an outfit is always previewed in colour, even locked; a locked character stays a silhouette
            _hero.color = !skinOk ? Color.black : outfitOk ? variant.tint : variant.tint * new Color(0.75f, 0.75f, 0.75f, 0.85f);
            _heroLock.SetActive(!skinOk);
            _heroLevel.text = Loc.T("ui.level", Db.Skin(_skin).unlockLevel);

            for (int i = 0; i < _posters.Count; i++)
            {
                int index = _crew.page * PerPage + i;
                var c = _posters[i];
                bool there = index < Db.skins.Length;
                c.root.SetActive(there);
                if (!there) continue;
                bool ok = Profile.IsSkinUnlocked(index);
                c.card.fill.color = index == _skin ? MenuKit.Orange : Paper;
                MenuUI.Dress(c.portrait, index, ok && index == _skin ? _variant : 0, 151, 238, Fit(index, 3, 282, 224));
                c.portrait.color = ok ? Color.white : Color.black;
                c.name.text = ok ? Db.Skin(index).Name : "???";
                c.level.text = Loc.T("ui.level.short", Db.Skin(index).unlockLevel);
                c.badge.SetActive(!ok);
            }

            // the classic outfit has the character's own colours: they would give a locked one away
            var worn = Db.Skin(skinOk ? _skin : p.skin);
            for (int i = 0; i < _outfits.Count; i++)
            {
                int index = _wardrobe.page * OutfitsPerPage + i;
                var c = _outfits[i];
                bool there = index < Db.variants.Length;
                c.card.line.gameObject.SetActive(there);
                if (!there) continue;
                bool ok = Profile.IsVariantUnlocked(index);
                c.card.line.color = index == _variant ? Chosen : MenuKit.Ink;
                c.card.fill.color = MenuKit.Ink;
                for (int s = 0; s < c.stripes.Length; s++)
                {
                    var color = StripeColor(worn, Db.Variant(index), s);
                    c.stripes[s].color = ok ? color : Color.Lerp(MenuKit.Ink, color, 0.4f);
                }
                c.padlock.enabled = !ok;
            }
            _outfitName.text = outfitOk ? variant.Name : Loc.T("pirate.outfit.locked", variant.Name, variant.unlockLevel);
            _crew.label.text = $"{_crew.page + 1} / {_crew.count}";
            _wardrobe.label.text = $"{_wardrobe.page + 1} / {_wardrobe.count}";

            if (!_name.Focused) _name.text = p.playerName;
            _level.text = Loc.T("ui.level", p.level);
            _xp.rectTransform.sizeDelta = new Vector2((PictureWidth - 188) * Profile.LevelProgress(p.xp), 18);
            _stats.text = p.gamesPlayed == 0 ? Loc.T("pirate.stats.none") : Loc.T("pirate.stats", Loc.N("pirate.wins", p.wins), Loc.N("pirate.games", p.gamesPlayed));
        }

        /// <summary>The largest whole scale at which the character fits in that space (at least 1).</summary>
        static float Fit(int skin, int largest, float width, float height)
        {
            var anim = SkinPalette.Get(skin, 0, AnimKey.Idle);
            if (anim == null || !anim.IsValid) return 1f;
            var size = anim.frames[0].rect.size;
            return Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(width / size.x, height / size.y)), 1, largest);
        }

        /// <summary>Colour of an outfit's main, second or third piece of clothing; the classic one has the character's own.</summary>
        static Color StripeColor(SkinData skin, SkinVariant variant, int slot)
        {
            if (variant.targets != null && variant.targets.Length > 0) return variant.targets[Mathf.Min(slot, variant.targets.Length - 1)];
            if (skin.palette == null || skin.palette.Length == 0) return MenuKit.Sand;
            var colors = skin.palette[Mathf.Min(slot, skin.palette.Length - 1)].colors;
            return colors != null && colors.Length > 0 ? (Color)colors[0] : MenuKit.Sand;
        }

        void Update()
        {
            var rt = _hero.rectTransform;
            rt.localScale = Vector3.Lerp(rt.localScale, new Vector3(Mathf.Sign(rt.localScale.x), 1f, 1f), 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));

            string hint = _name.Focused ? $"{_name.text.Length} / {NameRules.MaxLength}" : MenuFocus.UsingGamepad ? Loc.T("pirate.rename.pad") : Loc.T("pirate.rename");
            if (_nameHint.text != hint) _nameHint.text = hint;

            Move();

            // LB / RB turn the crew's pages
            var pad = Gamepad.current;
            if (pad == null || _motion != Motion.None || _crew.count < 2 || TextField.Editing) return;
            int by = (pad.rightShoulder.wasPressedThisFrame ? 1 : 0) - (pad.leftShoulder.wasPressedThisFrame ? 1 : 0);
            if (by != 0) Turn(_crew, by);
        }

        void Turn(Pager pager, int by)
        {
            pager.Turn(by);
            Refresh();
            // the crew's new posters are nailed too, quickly
            if (pager == _crew) Nail(Time.unscaledTime, 0.045f);
        }

        // ---------------------------------------------------------------- Arriving and leaving

        enum Motion { None, Enter, Leave }

        // seconds
        const float WallDown = 0.42f, SheetDown = 0.72f, FirstNail = 0.82f, NailStep = 0.085f, EnterTime = 1.5f, WallUp = 0.24f, LeaveTime = 0.66f;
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
                foreach (var p in _posters) p.nailed = float.MaxValue;
                _sheetSwung = -10f;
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
            foreach (var p in _posters) { p.nailed = 0f; p.heard = true; }
            _heard = 99;
            _sheetSwung = -10f;
            _t = 100f;
            Place();
            // the buttons only come back on the next image: the key that skips must not press one of them
            _ending = true;
            _frame = Time.frameCount;
        }

        /// <summary>Nails the crew's posters one after the other.</summary>
        void Nail(float from, float step)
        {
            for (int i = 0; i < _posters.Count; i++)
            {
                _posters[i].nailed = from + i * step;
                _posters[i].swung = -10f;
                _posters[i].heard = false;
            }
        }

        void Move()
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
                if (_t >= SheetDown && _sheetSwung < 0f) _sheetSwung = now;
                head = 220f * (1f - MenuVoyage.Land((_t - 0.56f) / 0.34f));
                foot = 420f * (1f - MenuVoyage.Land((_t - 0.95f) / 0.36f));
                if (_t >= FirstNail && _posters[0].nailed == float.MaxValue) Nail(now, NailStep / _speed);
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
            _head.anchoredPosition = new Vector2(0, head);
            _foot.anchoredPosition = new Vector2(0, -foot);
            _sheet.anchoredPosition = SheetRest + new Vector2(0, sheet);
            _sheet.localRotation = Quaternion.Euler(0, 0, spin + Swing(now - _sheetSwung, _motion == Motion.Enter ? 4.5f : 2f));

            for (int i = 0; i < _posters.Count; i++)
            {
                var p = _posters[i];
                var rt = (RectTransform)p.root.transform;
                float u = Mathf.Clamp01((now - p.nailed) / 0.13f);
                if (u >= 1f && !p.heard)
                {
                    p.heard = true;
                    p.swung = now;
                    if (p.root.activeSelf) AudioFx.Play(Db.sfx.place, 0.45f, 0.03f, 1.05f + 0.05f * i);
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
