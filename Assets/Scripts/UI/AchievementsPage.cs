using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The "Succès" screen of <see cref="MenuUI"/>: a small card for each achievement, and a big poster that tells about the chosen one.
    /// First those that are won, then those that are started, then the others. A secret one only shows itself once it is won.
    /// </summary>
    public class AchievementsPage : WallPage
    {
        const int Columns = 6, Rows = 5, PerPage = Columns * Rows;
        const float CardWidth = 146f, CardHeight = 154f;
        const float PictureWidth = 520f, PictureHeight = 408f, Ground = 36f, BarWidth = 508f, CountWidth = 192f;
        static readonly Color Won = new Color(0.953f, 0.886f, 0.741f), NotWon = new Color(0.851f, 0.741f, 0.549f),
            Green = new Color(0.247f, 0.541f, 0.173f), Red = new Color(0.541f, 0.29f, 0.278f);

        class Card : Nailed
        {
            public MenuKit.Card card;
            public Image icon, bar;
            public GameObject progress;
        }

        readonly List<Card> _cards = new List<Card>();
        List<Achievements.Achievement> _list = new List<Achievements.Achievement>();
        Pager _pager;
        int _chosen;
        Image _picture, _bar, _countBar;
        Text _name, _what, _state, _detail, _count;
        GameObject _progress;

        public override bool HasPages => _pager.count > 1;
        public override Selectable Current => _cards[_chosen % PerPage].card.button;
        // there are many: all of them in the time of the crew's six
        protected override float NailStep => 0.024f;

        /// <param name="stage">A page of 1920 x 1080.</param>
        public static AchievementsPage Create(RectTransform stage)
        {
            var p = stage.gameObject.AddComponent<AchievementsPage>();
            p.BuildPoster(stage);
            p.BuildCards(stage);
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

        /// <summary>The icon, washed out as long as the achievement is not won: the two are side by side in the picture.</summary>
        public static Sprite Icon(Achievements.Achievement a)
        {
            var sheet = MenuKit.Sheet("Succes/" + (Hidden(a) ? "secret" : a.id), 2, 1f);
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

        // ---------------------------------------------------------------- Building

        void BuildPoster(Transform page)
        {
            const float w = SheetWidth, x = (w - PictureWidth) * 0.5f;
            var paper = MakeSheet(page);
            _name = Fitted(MenuKit.Label(paper, "", 92, MenuKit.Ink, TextAnchor.MiddleCenter, 30, 40, w - 60, 112), 40);

            var picture = MenuKit.Block(paper, "picture", MenuKit.Ink, x - 6, 170, PictureWidth + 12, PictureHeight + 12).transform;
            MenuKit.Block(picture, "wall", PaperDark, 6, 6, PictureWidth, PictureHeight);
            MenuKit.Block(picture, "ground-line", MenuKit.Ink, 6, 6 + PictureHeight - Ground, PictureWidth, 6);
            MenuKit.Block(picture, "ground", MenuKit.Wood, 6, 12 + PictureHeight - Ground, PictureWidth, Ground - 6);
            _picture = MenuKit.Picture(picture, "icon", null, 0, 0, 0, 0);

            _what = Fitted(MenuKit.Label(paper, "", 34, MenuKit.Brown, TextAnchor.MiddleCenter, 40, 604, w - 80, 104, false), 24);
            for (float d = 0; d < PictureWidth; d += 18) MenuKit.Block(paper, "dash", MenuKit.Wood, x + d, 728, Mathf.Min(11, PictureWidth - d), 5);
            _state = MenuKit.Label(paper, "", 46, MenuKit.Ink, TextAnchor.MiddleCenter, 20, 756, w - 40, 60);
            _detail = MenuKit.Label(paper, "", 30, MenuKit.Brown, TextAnchor.MiddleCenter, 20, 816, w - 40, 40, false);
            var bar = MenuKit.Block(paper, "progress", MenuKit.Ink, x, 826, BarWidth + 12, 34);
            MenuKit.Block(bar.transform, "back", PaperLine, 6, 6, BarWidth, 22);
            _bar = MenuKit.Block(bar.transform, "bar", MenuKit.Orange, 6, 6, 0, 22);
            _progress = bar.gameObject;
        }

        void BuildCards(Transform stage)
        {
            MakeHead(stage, Loc.T("menu.achievements"));
            _pager = MakePager(Head, 1240, 48, Achievements.All.Length, PerPage);
            _count = MenuKit.Inked(MenuKit.Label(Head, "", 44, MenuKit.Cream, TextAnchor.MiddleRight, Left + Width - 300, 38, 300, 52));
            var line = MenuKit.Block(Head, "count", MenuKit.Ink, Left + Width - CountWidth - 8, 94, CountWidth + 8, 22).transform;
            MenuKit.Block(line, "back", new Color(0.416f, 0.353f, 0.439f), 4, 4, CountWidth, 14);
            _countBar = MenuKit.Block(line, "bar", MenuKit.Orange, 4, 4, 0, 14);

            const float gapX = (Width - Columns * CardWidth) / (Columns - 1), gapY = 16f;
            for (int i = 0; i < PerPage; i++)
            {
                int slot = i;
                var c = new Card();
                var root = Hang(stage, c, "achievement-" + i, Left + i % Columns * (CardWidth + gapX), 140 + i / Columns * (CardHeight + gapY), CardWidth, CardHeight, 7f);
                c.card = MenuKit.MakeCard(root, "card-" + i, () => Choose(_pager.page * PerPage + slot), 0, 0, CardWidth, CardHeight);
                c.card.line.color = MenuKit.Ink;
                Nail(c.card.Root, CardWidth * 0.5f, 18f, 10f);
                c.icon = MenuKit.Picture(c.card.Root, "icon", null, 0, 0, 0, 0);
                var bar = MenuKit.Block(c.card.Root, "progress", MenuKit.Ink, 12, CardHeight - 24, CardWidth - 24, 12);
                c.bar = MenuKit.Block(bar.transform, "bar", MenuKit.Orange, 2, 2, 0, 8);
                c.progress = bar.gameObject;
                _cards.Add(c);
            }
        }

        // ---------------------------------------------------------------- Showing

        void Choose(int index)
        {
            if (index == _chosen || index >= _list.Count) return;
            _chosen = index;
            Refresh();
            _cards[index % PerPage].swung = SheetSwung = Time.unscaledTime;
        }

        protected override void Turn(Pager pager, int by)
        {
            pager.Turn(by);
            _chosen = pager.page * PerPage;
            Refresh();
            if (MenuFocus.UsingGamepad && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(Current.gameObject);
            NailAll(Time.unscaledTime, NailStep);
        }

        void Refresh()
        {
            for (int i = 0; i < _cards.Count; i++)
            {
                int index = _pager.page * PerPage + i;
                var c = _cards[i];
                bool there = index < _list.Count;
                c.root.SetActive(there);
                if (!there) continue;
                var a = _list[index];
                bool started = !a.IsWon && !a.secret && a.Progress > 0;
                c.card.fill.color = index == _chosen ? MenuKit.Orange : a.IsWon ? Won : NotWon;
                var icon = Icon(a);
                Fit(c.icon, icon, CardWidth * 0.5f, CardHeight * 0.5f + 6f, 100, 100, icon != null && Mathf.Max(icon.rect.width, icon.rect.height) > 24 ? 2 : 3);
                c.progress.SetActive(started);
                c.bar.rectTransform.sizeDelta = new Vector2((CardWidth - 28) * a.Progress / a.goal, 8);
            }

            int won = _list.Count(a => a.IsWon);
            _count.text = $"{won} / {_list.Count}";
            _countBar.rectTransform.sizeDelta = new Vector2(CountWidth * won / _list.Count, 14);
            _pager.label.text = $"{_pager.page + 1} / {_pager.count}";

            var chosen = _list[_chosen];
            bool hidden = Hidden(chosen), counted = !chosen.IsWon && !hidden && chosen.goal > 1;
            _name.text = hidden ? "???" : chosen.Name;
            _what.text = hidden ? Loc.T("achv.secret") : chosen.Description;
            Fit(_picture, Icon(chosen), 6 + PictureWidth * 0.5f, 6 + PictureHeight - Ground, 360, 300, 8, true);
            _state.text = chosen.IsWon ? Loc.T("achv.won") : counted ? $"{chosen.Progress} / {chosen.goal}" : Loc.T("achv.notyet");
            _state.color = chosen.IsWon ? Green : counted ? MenuKit.Ink : Red;
            _detail.text = chosen.IsWon ? Loc.T("achv.date", Loc.Date(chosen.Date)) : counted ? "" : Loc.T("achv.yourturn");
            _progress.SetActive(counted);
            _bar.rectTransform.sizeDelta = new Vector2(BarWidth * chosen.Progress / chosen.goal, 22);
        }

        void Update()
        {
            Move();
            // with a gamepad, going over a card is enough
            if (MenuFocus.UsingGamepad && EventSystem.current != null)
            {
                var selected = EventSystem.current.currentSelectedGameObject;
                for (int i = 0; selected != null && i < _cards.Count; i++)
                    if (_cards[i].card.button.gameObject == selected) { Choose(_pager.page * PerPage + i); break; }
            }
            TurnWithPad(_pager);
        }
    }
}
