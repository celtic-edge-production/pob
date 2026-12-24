using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The "Mon pirate" screen of <see cref="MenuUI"/>: the player's wanted poster (character, name, level), the crew's posters to choose a character, and the outfits.
    /// Everything comes from the lists of <see cref="GameDatabase"/>, in pages when there is more than fits. A locked character is a black
    /// silhouette without a name.
    /// </summary>
    public class PiratePage : WallPage
    {
        const int Columns = 3, Rows = 2, PerPage = Columns * Rows, OutfitsPerPage = 9;
        // the big poster: where it is, the window of its picture, the room over the head (hats jump) and how high the floor is
        const float SheetX = 96f, SheetY = 52f, SheetWidth = 608f, PictureX = 164f, PictureY = 236f, PictureWidth = 476f, PictureHeight = 348f, Headroom = 36f, Floor = 28f, BarWidth = 264f;
        // a small one, and the window of its picture
        const float PosterWidth = 320f, PosterHeight = 300f, WindowWidth = 272f, WindowHeight = 208f, PosterHeadroom = 24f;
        static readonly Color Gold = new Color(0.98f, 0.776f, 0.275f), Tan = new Color(0.478f, 0.329f, 0.282f), Groove = new Color(0.792f, 0.627f, 0.392f),
            Badge = new Color(0.424f, 0.29f, 0.282f), Green = new Color(0.431f, 0.667f, 0.275f), GreenLight = new Color(0.627f, 0.824f, 0.392f), Sand = new Color(0.957f, 0.863f, 0.769f);

        class Poster : Nailed
        {
            public Button button;
            public Image paper, portrait;
            public Text name, level;
            public GameObject badge;
        }

        class Outfit
        {
            public MenuKit.Card card;
            public Image[] stripes;
            public Image ring, padlock;
        }

        readonly List<Poster> _posters = new List<Poster>();
        readonly List<Outfit> _outfits = new List<Outfit>();
        Pager _crew, _wardrobe;
        Image _hero, _xp, _xpLight;
        GameObject _heroLock;
        Text _heroLevel, _outfitName, _level, _stats, _nameHint;
        TextField _name;
        int _skin, _variant;

        public override bool HasPages => _crew.count > 1;

        /// <summary>The poster of the chosen character, for the gamepad.</summary>
        public override Selectable Current => _posters[_skin % PerPage].button;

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
        public override void Open()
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
            var paper = Piece(page, "avis", SheetX / Pixel, SheetY / Pixel).transform;
            Sheet = (RectTransform)paper;
            const float w = SheetWidth, x = PictureX - SheetX, y = PictureY - SheetY, left = 184f - SheetX;
            AchievementsPage.Fitted(MenuKit.Label(paper, Loc.T("pirate.wanted"), 84, MenuKit.Ink, TextAnchor.MiddleCenter, 24, 30, w - 48, 104), 50);
            MenuKit.Label(paper, Loc.T("pirate.wanted.for"), 27, Tan, TextAnchor.MiddleCenter, 0, 130, w, 40, false);

            _hero = MenuKit.Picture(Window(paper, "picture", x, y, PictureWidth, PictureHeight), "hero", null, 0, 0, 0, 0);
            var locked = LockBadge(paper, x + PictureWidth - 148, y + 12, out _heroLevel);
            _heroLock = locked;

            _name = MenuKit.Input(paper, Loc.T("pirate.name"), Profile.Data.playerName, NameRules.MaxLength, 40, 550, w - 80, 74, 60, TextAnchor.MiddleCenter);
            // written on the paper itself, over the line that is drawn on it
            _name.GetComponent<Image>().color = Color.clear;
            _name.idleColor = Color.clear;
            _name.focusColor = new Color(1f, 0.97f, 0.9f, 0.6f);
            _name.EndEdit += v => CommitName();

            _level = AchievementsPage.Fitted(MenuKit.Label(paper, "", 36, MenuKit.Ink, TextAnchor.MiddleLeft, left, 654, 164, 50), 22);
            var bar = MenuKit.Block(paper, "xp-line", MenuKit.Ink, 356 - SheetX, 662, BarWidth + 8, 36).transform;
            MenuKit.Block(bar, "xp-back", Groove, 4, 4, BarWidth, 28);
            _xp = MenuKit.Block(bar, "xp", Green, 4, 4, 0, 28);
            _xpLight = MenuKit.Block(bar, "xp-light", GreenLight, 4, 4, 0, 8);
            _stats = AchievementsPage.Fitted(MenuKit.Label(paper, "", 28, Tan, TextAnchor.MiddleLeft, left, 716, w - 2 * left, 44, false), 20);
            _nameHint = AchievementsPage.Fitted(MenuKit.Label(paper, "", 24, Tan, TextAnchor.MiddleLeft, left, 764, w - 2 * left, 36, false), 18);
        }

        /// <summary>A hole in the paper: what is behind does not leave it.</summary>
        static Transform Window(Transform paper, string name, float x, float y, float w, float h)
        {
            var window = MenuKit.Group(paper, name, x, y, w, h);
            window.gameObject.AddComponent<RectMask2D>();
            return window;
        }

        /// <summary>"Niv. 7", with a padlock.</summary>
        static GameObject LockBadge(Transform paper, float x, float y, out Text level)
        {
            var line = MenuKit.Block(paper, "badge", MenuKit.Ink, x, y, 136, 48);
            MenuKit.Block(line.transform, "fill", Badge, 4, 4, 128, 40);
            MenuKit.Picture(line.transform, "lock", Db.lockIcon, 16, 10, 24, 27);
            level = AchievementsPage.Fitted(MenuKit.Label(line.transform, "", 25, MenuKit.Cream, TextAnchor.MiddleLeft, 48, 4, 84, 38), 18);
            return line.gameObject;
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
            // the pages only show with more characters than there are now
            Head = MenuKit.Group(stage, "head", 0, 0, MenuStage.Width, 60);
            _crew = MakePager(Head, 1608, 4, Db.skins.Length, PerPage);
            _crew.root.transform.localScale = Vector3.one * 0.8f;
            for (int i = 0; i < PerPage; i++)
            {
                int slot = i;
                var c = new Poster();
                var root = Hang(stage, c, "wanted-" + i, (196 + i % Columns * 90) * Pixel, (14 + i / Columns * 81) * Pixel, PosterWidth, PosterHeight);
                // the picture has the shadow of the paper on its right and under it
                c.button = MenuKit.PictureButton(root, "skin-" + i, null, () => ChooseSkin(_crew.page * PerPage + slot), 0, 0, PosterWidth + 12, PosterHeight + 12);
                c.button.GetComponent<MenuHover>().shadow = 12f;
                c.paper = (Image)c.button.targetGraphic;
                c.portrait = MenuKit.Picture(Window(c.paper.transform, "picture", 24, 20, WindowWidth, WindowHeight), "portrait", null, 0, 0, 0, 0);
                c.name = AchievementsPage.Fitted(MenuKit.Label(c.paper.transform, "", 28, MenuKit.Ink, TextAnchor.MiddleCenter, 16, 238, PosterWidth - 32, 44), 16);
                c.badge = LockBadge(c.paper.transform, PosterWidth - 144, 24, out c.level);
                _posters.Add(c);
            }
        }

        // ---------------------------------------------------------------- The outfits

        void BuildOutfits(Transform stage)
        {
            Foot = MenuKit.Group(stage, "foot", 0, 0, MenuStage.Width, MenuStage.Height);
            Piece(Foot, "tenues", 196, 178);
            MenuKit.Inked(MenuKit.Label(Foot, Loc.T("pirate.outfit"), 38, MenuKit.Cream, TextAnchor.MiddleLeft, 824, 734, 170, 52));
            _wardrobe = MakePager(Foot, 1000, 736, Db.variants.Length, OutfitsPerPage);
            _wardrobe.root.transform.localScale = Vector3.one * 0.8f;
            _outfitName = MenuKit.Label(Foot, "", 30, Sand, TextAnchor.MiddleRight, 1230, 736, 554, 48, false);
            const float w = 92f, h = 80f;
            for (int i = 0; i < OutfitsPerPage; i++)
            {
                int slot = i;
                float x = 820 + i * 108, y = 792;
                var c = new Outfit { ring = MenuKit.Block(Foot, "ring-" + i, Gold, x - 6, y - 6, w + 12, h + 12), stripes = new Image[3] };
                c.card = MenuKit.MakeCard(Foot, "outfit-" + i, () => ChooseVariant(_wardrobe.page * OutfitsPerPage + slot), x, y, w, h);
                c.stripes[0] = MenuKit.Block(c.card.Root, "main", Color.white, 4, 4, w - 8, 28);
                c.stripes[1] = MenuKit.Block(c.card.Root, "second", Color.white, 4, 32, w - 8, 24);
                c.stripes[2] = MenuKit.Block(c.card.Root, "third", Color.white, 4, 56, w - 8, 20);
                c.padlock = MenuKit.Picture(c.card.Root, "lock", Db.lockIcon, w * 0.5f - 16, 22, 32, 36);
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
            _posters[skin % PerPage].touched = SheetTouched = Time.unscaledTime;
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

            Portrait(_hero, _skin, skinOk ? _variant : 0, 8, PictureWidth, PictureHeight, Headroom, Floor);
            // an outfit is always previewed in colour, even locked; a locked character stays a silhouette
            _hero.color = !skinOk ? Color.black : outfitOk ? variant.tint : variant.tint * new Color(0.75f, 0.75f, 0.75f, 0.85f);
            _heroLock.SetActive(!skinOk);
            _heroLevel.text = Loc.T("ui.level", Db.Skin(_skin).unlockLevel);

            var papers = MenuKit.Sheet("Cale/affiches", PerPage * 2, 1f);
            for (int i = 0; i < _posters.Count; i++)
            {
                int index = _crew.page * PerPage + i;
                var c = _posters[i];
                bool there = index < Db.skins.Length;
                c.root.SetActive(there);
                if (!there) continue;
                bool ok = Profile.IsSkinUnlocked(index);
                // two pictures for each poster: the paper, and the same one lit up
                c.paper.sprite = papers?.frames[i * 2 + (index == _skin ? 1 : 0)];
                c.paper.enabled = c.paper.sprite != null;
                Portrait(c.portrait, index, ok && index == _skin ? _variant : 0, 4, WindowWidth, WindowHeight, PosterHeadroom, 0f);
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
                c.ring.enabled = there && index == _variant;
                if (!there) continue;
                bool ok = Profile.IsVariantUnlocked(index);
                c.card.line.color = c.card.fill.color = MenuKit.Ink;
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
            float xp = BarWidth * Profile.LevelProgress(p.xp);
            _xp.rectTransform.sizeDelta = new Vector2(xp, 28);
            _xpLight.rectTransform.sizeDelta = new Vector2(xp, 8);
            _stats.text = p.gamesPlayed == 0 ? Loc.T("pirate.stats.none") : Loc.T("pirate.stats", Loc.N("pirate.wins", p.wins), Loc.N("pirate.games", p.gamesPlayed));
        }

        /// <summary>
        /// A character in the window of a poster, in whole pixels (at most <paramref name="largest"/> times its size). A tall one is cut under
        /// the shoulders by the edge of the window, a small one stands on the floor.
        /// </summary>
        static void Portrait(Image img, int skin, int variant, int largest, float width, float height, float headroom, float floor)
        {
            var anim = SkinPalette.Get(skin, variant, AnimKey.Idle);
            if (anim == null || !anim.IsValid) { img.enabled = false; return; }
            // the character itself, without the empty space around it; the outfits only change its colours
            var body = SkinBody.Of(Db.Skin(skin).Get(AnimKey.Idle));
            var size = anim.frames[0].rect.size;
            // all of its width in the window, and at least half of its height
            float scale = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(width / body.width, (height - headroom) * 2f / body.height)), 1, largest);
            // its middle in the middle of the window (the picture is turned over for those that look left), its head at the top
            float side = (size.x * 0.5f - body.x - body.width * 0.5f) * scale * (Db.Skin(skin).facesRight ? 1f : -1f);
            MenuUI.Dress(img, skin, variant, width * 0.5f + side, Mathf.Max(height - floor, headroom + body.height * scale) + body.y * scale, scale);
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

            string hint = _name.Focused ? $"{_name.text.Length} / {NameRules.MaxLength}" : MenuFocus.UsingGamepad ? Loc.T("pirate.rename.button", PadStyle.ConfirmName) : Loc.T("pirate.rename");
            if (_nameHint.text != hint) _nameHint.text = hint;

            Move();
            TurnWithPad(_crew);
        }

        protected override void Turn(Pager pager, int by)
        {
            pager.Turn(by);
            Refresh();
            // the crew's new posters are nailed too, quickly
            if (pager == _crew) NailAll(Time.unscaledTime, 0.045f);
        }
    }
}
