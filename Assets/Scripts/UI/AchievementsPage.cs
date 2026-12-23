using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The "Succès" screen of <see cref="MenuUI"/>: a medal for each achievement on the shelves of the hold, a paper label that tells about the
    /// chosen one, and a chest that fills up with them. First those that are won, then those that are started, then the others.
    /// A secret one only shows itself once it is won.
    /// </summary>
    public class AchievementsPage : WallPage
    {
        const int Columns = 5, Rows = 3, PerPage = Columns * Rows;
        const float Size = 168f, GlowSize = 292f, BarWidth = 392f, TextX = 832f, TextWidth = 948f;
        static readonly Color Green = new Color(0.31f, 0.478f, 0.173f), Red = new Color(0.541f, 0.29f, 0.278f), Gold = new Color(0.98f, 0.776f, 0.275f),
            Tan = new Color(0.478f, 0.329f, 0.282f), Groove = new Color(0.792f, 0.627f, 0.392f), Amber = new Color(0.988f, 0.612f, 0.235f);
        /// <summary>From how many achievements the chest shows each of its pictures (the last one: when they are all won).</summary>
        static readonly int[] Loot = { 0, 1, 4, 8, 12, 17, 22 };

        /// <summary>A medal, with the ring that shows how far a started achievement is.</summary>
        class Medal
        {
            public Image picture, groove, ring;
        }

        class Slot : Nailed
        {
            public Button button;
            public Medal medal;
        }

        readonly List<Slot> _slots = new List<Slot>();
        List<Achievements.Achievement> _list = new List<Achievements.Achievement>();
        Pager _pager;
        int _chosen;
        Medal _big;
        Image _glow, _bar, _chest;
        Text _name, _what, _state, _count;
        GameObject _progress;

        public override bool HasPages => _pager.count > 1;
        public override Selectable Current => _slots[_chosen % PerPage].button;
        // there are many: all of them in the time of the crew's six
        protected override float NailStep => 0.036f;

        /// <param name="stage">A page of 1920 x 1080.</param>
        /// <param name="wall">The same page, but what is on it comes down with the wall.</param>
        public static AchievementsPage Create(RectTransform stage, RectTransform wall)
        {
            var p = stage.gameObject.AddComponent<AchievementsPage>();
            p._chest = MenuKit.Picture(wall, "chest", null, 4, 570, 560, 348);
            p.BuildSign(stage);
            p.BuildLabel(stage);
            p.BuildMedals(stage);
            p.Open();
            return p;
        }

        public override void Open()
        {
            _list = Achievements.All.OrderBy(a => a.IsWon ? 0 : !a.secret && a.Progress > 0 ? 1 : 2).ToList();
            _chosen = _pager.page = 0;
            Refresh();
        }

        // ---------------------------------------------------------------- Pictures

        static bool Hidden(Achievements.Achievement a) => a.secret && !a.IsWon;

        static string File(Achievements.Achievement a) => Hidden(a) ? "secret" : a.id;

        /// <summary>The icon, washed out as long as the achievement is not won: the two are side by side in the picture.</summary>
        public static Sprite Icon(Achievements.Achievement a)
        {
            var sheet = MenuKit.Sheet("Succes/" + File(a), 2, 1f);
            return sheet?.frames[a.IsWon ? 0 : 1];
        }

        /// <summary>Shows a sprite in whole pixels, as big as fits. <paramref name="y"/>: its middle, or its feet if <paramref name="standing"/>.</summary>
        public static void Fit(Image img, Sprite sprite, float x, float y, float width, float height, int largest, bool standing = false)
        {
            img.sprite = sprite;
            img.enabled = sprite != null;
            if (sprite == null) return;
            var size = sprite.rect.size;
            size *= Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(width / size.x, height / size.y)), 1, largest);
            img.rectTransform.sizeDelta = size;
            img.rectTransform.anchoredPosition = new Vector2(Mathf.Round(x - size.x * 0.5f), -Mathf.Round(standing ? y - size.y : y - size.y * 0.5f));
        }

        /// <summary>A text that gets smaller instead of leaving its place.</summary>
        public static Text Fitted(Text text, int smallest)
        {
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = smallest;
            text.resizeTextMaxSize = text.fontSize;
            return text;
        }

        /// <summary>The medals have thinner lines than the hold: without this, small screens would skip some of them.</summary>
        static Sprite Smooth(Sprite sprite)
        {
            if (sprite != null) sprite.texture.filterMode = FilterMode.Bilinear;
            return sprite;
        }

        // ---------------------------------------------------------------- Building

        /// <summary>The sign, the count and the pages, on the left.</summary>
        void BuildSign(Transform stage)
        {
            Head = MenuKit.Group(stage, "head", 0, 0, MenuStage.Width, 470);
            Piece(Head, "pancarte", 18, 0);
            Fitted(MenuKit.Inked(MenuKit.Label(Head, Loc.T("menu.achievements"), 76, MenuKit.Cream, TextAnchor.MiddleCenter, 96, 60, 432, 96), 5f), 40);
            _count = MenuKit.Inked(MenuKit.Label(Head, "", 72, Gold, TextAnchor.MiddleCenter, 72, 198, 480, 88), 5f);
            MenuKit.Inked(MenuKit.Label(Head, Loc.T("achv.aboard"), 32, MenuKit.Cream, TextAnchor.MiddleCenter, 72, 290, 480, 44, false));
            _pager = MakePager(Head, 177, 388, Achievements.All.Length, PerPage);
        }

        /// <summary>The paper label under the shelves.</summary>
        void BuildLabel(Transform stage)
        {
            Foot = MenuKit.Group(stage, "foot", 0, 0, MenuStage.Width, MenuStage.Height);
            Piece(Foot, "etiquette", 152, 174);
            _big = MakeMedal(Foot, "medal", 640, 708, out _);
            _name = Fitted(MenuKit.Label(Foot, "", 46, MenuKit.Ink, TextAnchor.MiddleLeft, TextX, 718, TextWidth, 62), 28);
            _what = Fitted(MenuKit.Label(Foot, "", 31, Tan, TextAnchor.MiddleLeft, TextX, 778, TextWidth, 46, false), 20);
            var bar = MenuKit.Block(Foot, "progress", MenuKit.Ink, TextX, 831, BarWidth + 8, 30);
            MenuKit.Block(bar.transform, "back", Groove, 4, 4, BarWidth, 22);
            _bar = MenuKit.Block(bar.transform, "bar", Amber, 4, 4, 0, 22);
            _progress = bar.gameObject;
            _state = MenuKit.Label(Foot, "", 30, MenuKit.Ink, TextAnchor.MiddleLeft, TextX, 825, TextWidth, 42);
        }

        void BuildMedals(Transform stage)
        {
            _glow = MenuKit.Picture(stage, "glow", MenuKit.Art("Cale/lueur"), 0, 0, GlowSize, GlowSize);
            _glow.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < PerPage; i++)
            {
                int index = i;
                var s = new Slot();
                var root = Hang(stage, s, "achievement-" + i, (166 + i % Columns * 58) * Pixel, (18 + i / Columns * 50) * Pixel, Size, Size);
                s.medal = MakeMedal(root, "medal-" + i, 0, 0, out s.button, () => Choose(_pager.page * PerPage + index));
                _slots.Add(s);
            }
        }

        static Medal MakeMedal(Transform parent, string name, float x, float y, out Button button, System.Action onClick = null)
        {
            button = onClick != null ? MenuKit.PictureButton(parent, name, null, onClick, x, y, Size, Size) : null;
            var m = new Medal { picture = button != null ? (Image)button.targetGraphic : MenuKit.Picture(parent, name, null, x, y, Size, Size) };
            m.groove = MenuKit.Picture(m.picture.transform, "groove", Smooth(MenuKit.Art("Succes/Medailles/rainure")), 0, 0, Size, Size);
            m.ring = MenuKit.Picture(m.picture.transform, "ring", Smooth(MenuKit.Art("Succes/Medailles/anneau")), 0, 0, Size, Size);
            m.ring.type = Image.Type.Filled;
            m.ring.fillMethod = Image.FillMethod.Radial360;
            m.ring.fillOrigin = (int)Image.Origin360.Top;
            m.ring.fillClockwise = true;
            return m;
        }

        // ---------------------------------------------------------------- Showing

        static void Show(Medal m, Achievements.Achievement a)
        {
            var sheet = MenuKit.Sheet("Succes/Medailles/" + File(a), 2, 1f);
            m.picture.sprite = Smooth(sheet?.frames[a.IsWon ? 0 : 1]);
            m.picture.enabled = m.picture.sprite != null;
            bool started = !a.IsWon && !a.secret && a.Progress > 0;
            m.groove.gameObject.SetActive(started);
            m.ring.gameObject.SetActive(started);
            m.ring.fillAmount = a.Progress / (float)a.goal;
        }

        void Choose(int index)
        {
            if (index == _chosen || index >= _list.Count) return;
            _chosen = index;
            Refresh();
            _slots[index % PerPage].touched = Time.unscaledTime;
        }

        protected override void Turn(Pager pager, int by)
        {
            pager.Turn(by);
            _chosen = pager.page * PerPage;
            Refresh();
            // the arrows keep the gamepad; with LB and RB it goes on the first medal
            if (MenuFocus.UsingGamepad && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(Current.gameObject);
            NailAll(Time.unscaledTime, NailStep);
        }

        void Refresh()
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                int index = _pager.page * PerPage + i;
                _slots[i].root.SetActive(index < _list.Count);
                if (index < _list.Count) Show(_slots[i].medal, _list[index]);
            }

            int won = _list.Count(a => a.IsWon);
            _count.text = $"{won} / {_list.Count}";
            _pager.label.text = $"{_pager.page + 1} / {_pager.count}";
            int full = Loot.Length;
            while (won < _list.Count && full > 0 && won < Loot[full - 1]) full--;
            var chest = MenuKit.Sheet("Cale/coffre", Loot.Length + 1, 1f);
            _chest.sprite = chest?.frames[won == _list.Count ? Loot.Length : full - 1];
            _chest.enabled = _chest.sprite != null;

            var chosen = _list[_chosen];
            bool hidden = Hidden(chosen), counted = !chosen.IsWon && !hidden && chosen.goal > 1;
            Show(_big, chosen);
            _name.text = hidden ? "???" : chosen.Name;
            _what.text = hidden ? Loc.T("achv.secret") : chosen.Description;
            _progress.SetActive(counted);
            _bar.rectTransform.sizeDelta = new Vector2(BarWidth * chosen.Progress / chosen.goal, 22);
            _state.rectTransform.anchoredPosition = new Vector2(counted ? TextX + BarWidth + 32 : TextX, -825);
            _state.text = chosen.IsWon ? Loc.T("achv.won") + " " + Loc.T("achv.date", Loc.Date(chosen.Date))
                : counted ? $"{chosen.Progress} / {chosen.goal}" : Loc.T("achv.notyet") + ", " + Loc.T("achv.yourturn");
            _state.color = chosen.IsWon ? Green : counted ? MenuKit.Ink : Red;
        }

        void Update()
        {
            Move();
            // with a gamepad, going over a medal is enough
            if (MenuFocus.UsingGamepad && EventSystem.current != null)
            {
                var selected = EventSystem.current.currentSelectedGameObject;
                for (int i = 0; selected != null && i < _slots.Count; i++)
                    if (_slots[i].button.gameObject == selected) { Choose(_pager.page * PerPage + i); break; }
            }
            TurnWithPad(_pager);

            // the light stays behind the chosen medal, wherever it is
            var at = (RectTransform)_slots[_chosen % PerPage].root.transform;
            _glow.rectTransform.anchoredPosition = at.anchoredPosition;
            _glow.rectTransform.localScale = at.localScale.x > 1f ? Vector3.zero : at.localScale;
            _glow.color = new Color(1f, 1f, 1f, 0.85f + 0.15f * Mathf.Round(2f * Mathf.Sin(Time.unscaledTime * 4f)) * 0.5f);
        }
    }
}
