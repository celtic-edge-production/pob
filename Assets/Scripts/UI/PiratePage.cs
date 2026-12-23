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
        // the picture of the big poster
        const float PictureWidth = 520f, PictureHeight = 450f, Ground = 36f;
        static readonly Color Chosen = new Color(1f, 0.54f, 0.12f), Gold = new Color(1f, 0.81f, 0.44f);

        class Poster : Nailed
        {
            public MenuKit.Card card;
            public Image portrait;
            public Text name, level;
            public GameObject badge;
        }

        class Outfit
        {
            public MenuKit.Card card;
            public Image[] stripes;
            public Image padlock;
        }

        readonly List<Poster> _posters = new List<Poster>();
        readonly List<Outfit> _outfits = new List<Outfit>();
        Pager _crew, _wardrobe;
        Image _hero, _xp;
        GameObject _heroLock;
        Text _heroLevel, _outfitName, _level, _stats, _nameHint;
        TextField _name;
        int _skin, _variant;

        public override bool HasPages => _crew.count > 1;

        /// <summary>The poster of the chosen character, for the gamepad.</summary>
        public override Selectable Current => _posters[_skin % PerPage].card.button;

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
            const float w = SheetWidth, x = (w - PictureWidth) * 0.5f, inner = PictureWidth;
            var paper = MakeSheet(page);
            MenuKit.Label(paper, Loc.T("pirate.wanted"), 100, MenuKit.Ink, TextAnchor.MiddleCenter, 20, 30, w - 40, 112);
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
            MakeHead(stage, Loc.T("menu.pirate"));
            _crew = MakePager(Head, Left + Width - 270, 48, Db.skins.Length, PerPage);
            const float w = 302f, h = 296f;
            for (int i = 0; i < PerPage; i++)
            {
                int slot = i;
                float x = Left + i % Columns * (w + 30), y = 146 + i / Columns * (h + 24);
                var c = new Poster();
                var root = Hang(stage, c, "wanted-" + i, x, y, w, h, 9f);
                c.card = MenuKit.MakeCard(root, "skin-" + i, () => ChooseSkin(_crew.page * PerPage + slot), 0, 0, w, h);
                c.card.line.color = MenuKit.Ink;
                Nail(c.card.Root, w * 0.5f, 20f, 12f);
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

        // ---------------------------------------------------------------- The outfits

        void BuildOutfits(Transform stage)
        {
            Foot = MenuKit.Group(stage, "foot", 0, 0, MenuStage.Width, MenuStage.Height);
            var frame = MenuKit.Frame(Foot, "outfits", Left, 800, Width, 190);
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
            _posters[skin % PerPage].swung = SheetSwung = Time.unscaledTime;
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
