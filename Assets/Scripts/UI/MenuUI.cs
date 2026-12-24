using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// Main menu, over a scenery: the title (<see cref="SignMenu"/>), "Jouer" (create or join a room, by Steam code,
    /// Relay in the editor, or IP address; or a local game on this screen) "Mon pirate" (name, character, outfit, level), "Succès" and the options. The scenery is chosen in GameConfig. On
    /// the ship (<see cref="MenuShip"/>) and with the islands (<see cref="MenuVoyage"/>), the camera travels from the title to "Jouer". The other pages are in the hold (<see cref="WallPage"/>).
    /// </summary>
    public class MenuUI : MonoBehaviour
    {
        const float BarHeight = 66f;
        static readonly Color BarColor = new Color(MenuKit.Ink.r, MenuKit.Ink.g, MenuKit.Ink.b, 0.9f);

        RectTransform _root, _home, _homePage, _play, _pirate, _achievements, _options, _homeDecor, _toast, _homeFocus, _playPage;
        MenuTrip _voyage;
        MenuShip _ship;
        OptionsPage _optionsPage;
        CreditsPage _credits;
        GameObject _homeBar, _playBar;
        SignMenu _signs;
        Text _toastText;

        // title screen
        Image _me;
        RectTransform _tag;
        Text _tagName, _tagLevel;
        Image _tagXp;

        // "Jouer"
        readonly List<Button> _buttons = new List<Button>();
        // Buttons of a connection that is not available here (Steam not running...): never re-enabled.
        readonly HashSet<Button> _unavailable = new HashSet<Button>();
        Text _createHint, _joinHint, _lanToggleText;
        TextField _code, _ip;
        Button _create, _join, _lanToggle;
        MenuKit.Card _steamTab, _relayTab;
        GameObject _lan, _lanHint;
        bool _busy, _refused;

        PiratePage _piratePage;
        AchievementsPage _achievementsPage;

        static GameDatabase Db => GameDatabase.I;
        static MenuDecor Decor => GameDatabase.Config.menuDecor;

        void Start()
        {
            TimeFx.ResetTime();
            AudioFx.MusicLevel = 1f;
            LoadingCurtain.Open(); // back here because the room could not be joined
            PlayerController.UiBlocksInput = false;
            var canvas = UI.Canvas("Menu", 0);
            canvas.transform.SetParent(transform, false);
            _root = (RectTransform)canvas.transform;
            BuildDecor();
            BuildHome();
            BuildPlay();
            BuildOptions();
            BuildPirate();
            BuildAchievements();
            // over every screen: during a trip, the buttons of the page that is coming down cannot be pressed either
            if (_voyage != null) _voyage.Blocker.SetParent(_root, false);
            BuildToast();
            Show(_home);
            AudioFx.Music(Db.sfx.music);

            if (_backToOptions)
            {
                OpenWall(_options);
                _optionsPage.Skip();
                _optionsPage.StartOnLanguage();
            }
            _backToOptions = false;

            var b = NetBootstrap.I;
            if (b != null && !string.IsNullOrEmpty(b.PendingMessage))
            {
                SetStatus(b.PendingMessage, true);
                b.PendingMessage = null;
            }
        }

        // ---------------------------------------------------------------- Screens

        void Show(RectTransform screen)
        {
            CommitName();
            SetStatus(null);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            _home.gameObject.SetActive(screen == _home);
            _play.gameObject.SetActive(screen == _play);
            // the buttons of the places out of sight must not be reachable with the arrows or a gamepad
            if (_voyage != null) _voyage.HomeLand.gameObject.SetActive(screen == _home);
            _options.gameObject.SetActive(screen == _options);
            _pirate.gameObject.SetActive(screen == _pirate);
            _achievements.gameObject.SetActive(screen == _achievements);
            _homeDecor.gameObject.SetActive(screen == _home || screen == _play);
            foreach (var bar in new[] { _homeBar, _playBar }) bar.SetActive(true);
            if (screen == _home)
            {
                RefreshTag();
                MenuFocus.Push(_homeFocus, null, _signs.Current);
            }
            else if (screen == _play)
            {
                RefreshOnline();
                // no Steam (tests, LAN party): the local network is what the player needs
                if (!_create.interactable && !_lan.activeSelf) ToggleLan();
                MenuFocus.Push(_play, Back, _create.interactable ? _create : _lanToggle);
            }
            else MenuFocus.Push(screen, Back, PageOf(screen).Current);
        }

        void Back()
        {
            if (_busy) return;
            if (_pirate.gameObject.activeSelf) CloseWall(_pirate);
            else if (_achievements.gameObject.activeSelf) CloseWall(_achievements);
            else if (_options.gameObject.activeSelf) CloseWall(_options);
            else if (_voyage != null) Travel(_home, MenuVoyage.Stop.Home);
            else Show(_home);
        }

        /// <summary>The wall of the hold comes down over the title, then the posters are nailed to it.</summary>
        void OpenWall(RectTransform screen)
        {
            var page = PageOf(screen);
            CommitName();
            SetStatus(null);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            _homeBar.SetActive(false); // the bar of the page takes its place
            screen.gameObject.SetActive(true);
            page.Open();
            page.Enter(() => ShowHome(false), () => Show(screen));
            MenuFocus.Push(page.Blocker, page.Skip);
        }

        /// <summary>The posters fall, and the wall goes back up.</summary>
        void CloseWall(RectTransform screen)
        {
            var page = PageOf(screen);
            CommitName();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            _homeBar.SetActive(false);
            RefreshTag(); // the pirate behind the wall already wears his new clothes
            page.Leave(() => ShowHome(true), () => Show(_home));
            MenuFocus.Push(page.Blocker, page.Skip);
        }

        WallPage PageOf(RectTransform screen) => screen == _pirate ? (WallPage)_piratePage : screen == _options ? (WallPage)_optionsPage : _achievementsPage;

        /// <summary>The title behind the wall: only there while some of it can be seen.</summary>
        void ShowHome(bool there)
        {
            _home.gameObject.SetActive(there);
            _homeDecor.gameObject.SetActive(there);
            if (_voyage != null) _voyage.HomeLand.gameObject.SetActive(there);
        }

        void OpenPlay()
        {
            if (_voyage != null) Travel(_play, MenuVoyage.Stop.Play);
            else Show(_play);
        }

        /// <summary>The camera goes to another screen. Both are there during the trip, and neither can be used.</summary>
        void Travel(RectTransform screen, MenuVoyage.Stop stop)
        {
            CommitName();
            SetStatus(null);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            if (screen == _play) RefreshOnline();
            screen.gameObject.SetActive(true);
            _homeBar.SetActive(screen == _home);
            _playBar.SetActive(screen == _play);
            if (screen == _home) _voyage.HomeLand.gameObject.SetActive(true);
            _voyage.Go(stop, () => Show(screen));
            MenuFocus.Push(_voyage.Blocker, _voyage.Skip);
        }

        static bool _backToOptions;

        /// <summary>Every text of the menu is written when it is built: it is built again, on the page where the player was.</summary>
        void ChangeLanguage(string code)
        {
            Loc.Choose(code);
            _backToOptions = true;
            SceneManager.LoadScene(NetBootstrap.MenuScene);
        }

        /// <summary>The credits are played over the menu, which waits under them.</summary>
        void OpenCredits()
        {
            if (_credits == null) _credits = CreditsPage.Open(_root, OptionsPage.CreditsSign);
        }

        RectTransform NewScreen(string name, bool dim)
        {
            var screen = UI.Stretch(_root, name);
            if (!dim) return screen;
            var veil = UI.Stretch(screen, "dim").gameObject.AddComponent<Image>();
            veil.color = new Color(MenuKit.Ink.r, MenuKit.Ink.g, MenuKit.Ink.b, 0.42f);
            veil.raycastTarget = false;
            return screen;
        }

        /// <summary>The dark strip at the bottom of a screen: input prompts, and the version or the way back.</summary>
        GameObject Bar(RectTransform screen, bool back, params PromptBar.Prompt[] prompts)
        {
            var bar = UI.Rect(screen, "bar", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            bar.anchorMax = new Vector2(1, 0);
            bar.sizeDelta = new Vector2(0, BarHeight);
            var bg = bar.gameObject.AddComponent<Image>();
            bg.color = BarColor;
            bg.raycastTarget = false;
            PromptBar.Create(bar, new Vector2(0, 0.5f), new Vector2(48, 0), 26, MenuKit.Cream).Show(prompts);
            var right = new Vector2(1, 0.5f);
            if (!back)
            {
                UI.Text(bar, "v" + Application.version, 22, UI.Muted, TextAnchor.MiddleRight, right, right, new Vector2(-48, 0), new Vector2(1000, 40), false, false);
                return bar.gameObject;
            }
            var b = MenuKit.Plank(bar, Loc.T("ui.back"), Back, 0, 0, 240, 54, 30);
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = right;
            rt.anchoredPosition = new Vector2(-48 - 120, 0); // held by its middle, see MenuKit
            return bar.gameObject;
        }

        // ---------------------------------------------------------------- Scenery

        void BuildDecor()
        {
            var all = UI.Stretch(_root, "decor");
            if (Decor != MenuDecor.SceneMenu)
            {
                // the colour above the scenery, on screens taller than it
                var sky = all.gameObject.AddComponent<Image>();
                sky.color = Decor == MenuDecor.Ile || Decor == MenuDecor.Bateau ? new Color(222 / 255f, 198 / 255f, 160 / 255f) : new Color(94 / 255f, 76 / 255f, 88 / 255f);
                sky.raycastTarget = false;
            }
            if (Decor == MenuDecor.Ile)
            {
                _voyage = MenuVoyage.Create(all);
                _homeDecor = (RectTransform)_voyage.transform;
            }
            else if (Decor == MenuDecor.Bateau)
            {
                _voyage = _ship = MenuShip.Create(all);
                _homeDecor = (RectTransform)_voyage.transform;
            }
            else _homeDecor = MenuStage.Create(all, "home");
            if (Decor == MenuDecor.Cale)
            {
                Wide(_homeDecor, "hold");
                MenuKit.Animated(_homeDecor, MenuKit.Sheet("light", 5, 6f), 87, 480);
                MenuKit.Animated(_homeDecor, MenuKit.Sheet("candle", 8, 10f), 156, 543);
                // some of the crew
                if (Db.skins.Length > 5)
                {
                    Stand(_homeDecor, "whale", 4, 0, 1302, 891, MenuKit.Pixel);
                    Stand(_homeDecor, "captain", 5, 0, 1485, 891, MenuKit.Pixel);
                }
            }
        }

        /// <summary>Background three screens wide or so: the page is its centre, the rest is for other screen shapes.</summary>
        static void Wide(Transform stage, string art) => MenuKit.Picture(stage, art, MenuKit.Art(art), -960, -300, 3840, 1380);

        /// <summary>A character standing with its feet at (x, y), looking right.</summary>
        static Image Stand(Transform parent, string name, int skin, int variant, float x, float y, float scale)
        {
            var img = MenuKit.Picture(parent, name, null, 0, 0, 0, 0);
            Dress(img, skin, variant, x, y, scale);
            return img;
        }

        /// <summary>Gives a standing character this skin and outfit. Returns its height.</summary>
        internal static float Dress(Image img, int skin, int variant, float x, float y, float scale)
        {
            var data = Db.Skin(skin);
            var anim = SkinPalette.Get(skin, variant, AnimKey.Idle);
            if (anim == null || !anim.IsValid) { img.enabled = false; return 0f; }
            var size = anim.frames[0].rect.size * scale;
            var rt = img.rectTransform;
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = size;
            rt.anchoredPosition = new Vector2(x, -y);
            rt.localScale = new Vector3(data.facesRight ? 1f : -1f, 1f, 1f);
            img.enabled = true;
            MenuKit.Animate(img, anim);
            return size.y;
        }

        // ---------------------------------------------------------------- Title screen

        void BuildHome()
        {
            _home = NewScreen("home", false);
            bool hold = Decor == MenuDecor.Cale, isle = _voyage != null;
            var scene = isle ? null : MenuStage.Create(_home, "scene");
            _homePage = UI.Stretch(_home, "page");
            var stage = MenuStage.Create(_homePage, "page");

            if (Decor != MenuDecor.SceneMenu)
            {
                _me = isle ? _voyage.Pirate : MenuKit.Picture(scene, "me", null, 0, 0, 0, 0);
                // on the islands, the name follows the pirate
                _tag = MenuKit.Group(isle ? _voyage.PirateSpot : stage, "tag", 0, 0, 600, 90);
                _tagName = MenuKit.Inked(MenuKit.Label(_tag, "", 38, MenuKit.Cream, TextAnchor.MiddleCenter, isle ? 150 : 120, 0, isle ? 300 : 360, 48));
                // a long name gets smaller instead of running into the palm tree
                _tagName.verticalOverflow = VerticalWrapMode.Truncate;
                _tagName.resizeTextForBestFit = true;
                _tagName.resizeTextMinSize = 20;
                _tagName.resizeTextMaxSize = 38;
                _tagLevel = MenuKit.Inked(MenuKit.Label(_tag, "", 30, MenuKit.Cream, TextAnchor.MiddleRight, 60, 53, 214, 36), 3f);
                MenuKit.Block(_tag, "xp-line", MenuKit.Ink, 286, 61, 140, 20);
                MenuKit.Block(_tag, "xp-back", new Color(0.42f, 0.35f, 0.43f), 290, 65, 132, 12);
                _tagXp = MenuKit.Block(_tag, "xp", new Color(0.61f, 0.88f, 0.44f), 290, 65, 0, 12);
            }

            if (_ship != null)
            {
                BuildShipHome();
                return;
            }

            if (hold)
                foreach (float x in new[] { 759f, 1134f })
                    for (float y = -420; y < 780; y += 300) MenuKit.Picture(stage, "chain", MenuKit.Art("chain"), x, y, 27, 300);
            var align = hold ? TextAnchor.UpperCenter : TextAnchor.UpperLeft;
            float left = hold ? 0 : 84, width = hold ? 1920 : 1400;
            var title = MenuKit.Group(stage, "title", 0, 0, MenuStage.Width, 360);
            MenuKit.Inked(MenuKit.Label(title, "Panic", hold ? 186 : 178, MenuKit.Cream, align, left, hold ? 19 : 14, width, 230), 8f, 12f);
            MenuKit.Inked(MenuKit.Label(title, "on Board!", 132, MenuKit.Orange, align, left, hold ? 197 : 185, width, 170), 8f, 12f);

            if (isle)
            {
                _voyage.AddDrop(title, MenuVoyage.Stop.Home, 420, 0.5f, 0.5f);
                MenuKit.Picture(_voyage.HomeLand, "post", MenuKit.Art("post"), 318, 366, 36, 480);
            }
            // on the islands, the signs are planted in the ground: they are not in this screen, but it is theirs
            _homeFocus = isle ? _voyage.HomeLand : _home;
            _signs = SignMenu.Create(_homeFocus, isle ? _voyage.HomeLand : stage);
            var entries = Entries();
            float top = hold ? 384 : 365;
            for (int i = 0; i < entries.Length; i++)
            {
                bool big = i == 0;
                float w = hold ? (big ? 570 : 450) : (big ? 492 : 420), h = hold ? (big ? 114 : 84) : (big ? 108 : 78);
                _signs.Add(entries[i].label, entries[i].action, hold ? 960 - w * 0.5f : 96, top, w, h, big ? 64 : 42, big, !hold);
                top += h + (hold ? 21 : big ? 12 : 10);
            }
            BuildHomeBar();
        }

        void BuildHomeBar() => _homeBar = Bar(_homePage, false, new PromptBar.Prompt("key_up key_down", "pad_dpad", Loc.T("ui.choose")), new PromptBar.Prompt("key_enter", "pad_ok", Loc.T("ui.confirm")));

        /// <summary>On the ship, the title is on the sail, and the signs hang under each other.</summary>
        void BuildShipHome()
        {
            _homeFocus = _ship.HomeLand;
            _signs = SignMenu.Create(_homeFocus, _ship.HomeLand);
            var tops = new[] { 120f, 288f, 432f, 576f, 720f };
            var entries = Entries();
            for (int i = 0; i < entries.Length; i++) _signs.AddHung(entries[i].label, entries[i].action, "Bateau/planche_" + i, 56, tops[i], i == 0 ? 80 : 56);
            BuildHomeBar();
        }

        (string label, System.Action action)[] Entries() => new (string, System.Action)[]
        {
            (Loc.T("menu.play"), OpenPlay), (Loc.T("menu.pirate"), () => OpenWall(_pirate)), (Loc.T("menu.achievements"), () => OpenWall(_achievements)),
            (Loc.T("options.title"), () => OpenWall(_options)), (Loc.T("menu.quit"), Quit),
        };

        void RefreshTag()
        {
            if (_me == null) return;
            var p = Profile.Data;
            float height;
            if (_voyage != null)
            {
                _voyage.Dress(p.skin, p.variant);
                height = _me.rectTransform.sizeDelta.y;
                _tag.anchoredPosition = new Vector2(-300, height + 112);
            }
            else
            {
                const float x = 465, feet = 891;
                height = Dress(_me, p.skin, p.variant, x, feet, MenuKit.Pixel);
                _tag.anchoredPosition = new Vector2(x - 300, -(feet - height - 112));
            }
            _me.color = Db.Variant(p.variant).tint;
            _tagName.text = p.playerName;
            _tagLevel.text = Loc.T("ui.level.short", p.level);
            _tagXp.rectTransform.sizeDelta = new Vector2(132 * Profile.LevelProgress(p.xp), 12);
        }

        // ---------------------------------------------------------------- "Jouer"

        void BuildPlay()
        {
            // the boat stays in sight on the left; without it, the scenery is darkened
            _play = NewScreen("play", _voyage == null);
            var stage = _playPage = MenuStage.Create(_play, "page");
            if (_ship != null) BuildShipPanels(stage);
            else BuildPanels(stage);
            _lan.SetActive(false);
            _playBar = Bar(_play, true, new PromptBar.Prompt("", "pad_dpad", Loc.T("ui.choose")), new PromptBar.Prompt("mouse_left", "pad_ok", Loc.T("ui.confirm")), new PromptBar.Prompt("key_esc", "pad_back", Loc.T("ui.back")));
            // the page goes up to let the boat cross the screen; on the ship, it hangs from the mast
            if (_ship != null) _ship.Carry(_playPage);
            else if (_voyage != null) _voyage.AddDrop(_playPage, MenuVoyage.Stop.Play, 1200, 0.8f, 0.6f);
        }

        void CreateRoom() => Create(NetBootstrap.I.Online, Loc.T("play.creating"));

        void CreateLocal() => Create(NetBootstrap.I.Local, Loc.T("couch.title"));

        void HostLan() => Create(NetBootstrap.I.Direct, Loc.T("play.lan.hosting"));

        void JoinRoom()
        {
            if (_code.text.Trim().Length == 0) { SetStatus(Loc.T("play.join.hint"), true); return; }
            Profile.Data.lastJoinCode = _code.text.Trim();
            Profile.Save();
            Join(NetBootstrap.I.Online, _code.text, Loc.T("play.joining"));
        }

        void JoinLan()
        {
            Profile.Data.lastIp = _ip.text.Trim();
            Profile.Save();
            Join(NetBootstrap.I.Direct, _ip.text, Loc.T("play.connecting"));
        }

        /// <summary>On the ship: three framed parchments and a plank, hung under each other from the foremast.</summary>
        void BuildShipPanels(RectTransform stage)
        {
            var b = NetBootstrap.I;
            // screens taller than the page see where the ropes come from
            foreach (float x in new[] { 92f, 380f, 628f, 1724f }) MenuShip.Piece(stage, "corde", x, -360);
            MenuShip.Piece(stage, "panneaux", 0, 0);
            MenuKit.Inked(MenuKit.Label(stage, Loc.T("menu.play"), 76, MenuKit.Cream, TextAnchor.MiddleCenter, 56, 134, 392, 104), 5f);
            const float left = 592f, width = 1200f, pad = 40f, right = 696f;

            var make = MenuKit.Group(stage, "create", left, 144, width, 144);
            MenuKit.Label(make, Loc.T("play.create.title"), 48, MenuKit.Ink, TextAnchor.MiddleLeft, pad, 6, 620, 56);
            _createHint = ShipHint(MenuKit.Label(make, "", 26, MenuKit.Brown, TextAnchor.UpperLeft, pad, 64, 630, 72, false));
            _create = ShipPlank(make, Loc.T("play.create"), CreateRoom, right, 24, true);

            var join = MenuKit.Group(stage, "join", left, 368, width, 184);
            MenuKit.Label(join, Loc.T("play.join.title"), 48, MenuKit.Ink, TextAnchor.MiddleLeft, pad, 4, 480, 56);
            // in the editor, Unity Relay too, to test without Steam
            _steamTab = Tab(join, "Steam", width - pad - 220, () => ChooseOnline(b.Steam), 8);
            _relayTab = Tab(join, "Relay", width - pad - 106, () => ChooseOnline(b.Relay), 8);
            _joinHint = ShipHint(MenuKit.Label(join, "", 22, MenuKit.Brown, TextAnchor.MiddleLeft, 540, 10, b.Relay.IsAvailable ? 390 : 620, 56, false));
            _code = MenuKit.Input(join, Loc.T("play.code"), Profile.Data.lastJoinCode, 12, pad, 72, 608, 92, 64, TextAnchor.MiddleCenter, true);
            _join = ShipPlank(join, Loc.T("play.join"), JoinRoom, right, 70, false);

            // everyone in front of this screen
            var local = MenuKit.Group(stage, "local", left, 632, width, 144);
            MenuKit.Label(local, Loc.T("couch.title"), 48, MenuKit.Ink, TextAnchor.MiddleLeft, pad, 6, 620, 56);
            ShipHint(MenuKit.Label(local, Loc.T("couch.hint"), 26, MenuKit.Brown, TextAnchor.UpperLeft, pad, 64, 630, 72, false));
            _buttons.Add(ShipPlank(local, Loc.T("couch.play"), CreateLocal, right, 24, false));
            _buttons.Add(_create);
            _buttons.Add(_join);

            // local network / IP address, folded: few players need it
            var strip = MenuKit.Group(stage, "lan", 576, 824, 1232, 80);
            _lanToggle = MenuKit.Knob(strip, Loc.T("play.lan"), ToggleLan, 40, 12, 240, 56, 30);
            _lanToggleText = _lanToggle.GetComponentInChildren<Text>();
            _lanHint = MenuKit.Label(strip, Loc.T("play.lan.hint"), 26, UI.Muted, TextAnchor.MiddleLeft, 306, 0, 890, 80, false).gameObject;
            var lan = MenuKit.Group(strip, "lan-open", 296, 0, 910, 80);
            _lan = lan.gameObject;
            _buttons.Add(MenuKit.Knob(lan, Loc.T("play.lan.host"), HostLan, 0, 12, 200, 56, 28));
            MenuKit.Label(lan, Loc.T("play.lan.ip"), 22, MenuKit.Cream, TextAnchor.MiddleRight, 206, 0, 186, 80, false);
            _ip = MenuKit.Input(lan, "127.0.0.1", Profile.Data.lastIp, 40, 406, 12, 254, 56, 28);
            _buttons.Add(MenuKit.Knob(lan, Loc.T("play.lan.join"), JoinLan, 676, 12, 210, 56, 28));
        }

        /// <summary>A long text (Steam is missing, another language) gets smaller instead of leaving its parchment.</summary>
        static Text ShipHint(Text text)
        {
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 16;
            text.resizeTextMaxSize = text.fontSize;
            return text;
        }

        /// <summary>A plank of the ship, with its shadow (12 units) on the right and below.</summary>
        static Button ShipPlank(Transform parent, string label, System.Action onClick, float x, float y, bool primary)
        {
            var b = MenuKit.PictureButton(parent, "plank-" + label, MenuKit.Art(primary ? "Bateau/bouton_on" : "Bateau/bouton"), onClick, x, y, 484, 108);
            b.GetComponent<MenuHover>().shadow = 12f;
            var text = MenuKit.Label(b.transform, label, 46, primary ? MenuKit.Ink : MenuKit.Cream, TextAnchor.MiddleCenter, 0, 0, 472, 92);
            if (!primary) MenuKit.Inked(text);
            return b;
        }

        void BuildPanels(RectTransform stage)
        {
            var b = NetBootstrap.I;
            MenuKit.Inked(MenuKit.Label(stage, Loc.T("menu.play"), 104, MenuKit.Cream, TextAnchor.MiddleLeft, 84, 44, 480, 104));
            const float left = 606f, width = 1230f, pad = 42f, inner = width - pad * 2f;

            // create a room; it opens on the last map played, and the host changes it in the lobby
            var make = MenuKit.Frame(stage, "create", left, 60, width, 200);
            MenuKit.Label(make, Loc.T("play.create.title"), 48, MenuKit.Ink, TextAnchor.MiddleLeft, pad, 26, 600, 54);
            _createHint = MenuKit.Label(make, "", 26, MenuKit.Brown, TextAnchor.UpperLeft, pad, 88, 660, 96, false);
            _create = MenuKit.Plank(make, Loc.T("play.create"), CreateRoom, width - pad - 440, 50, 440, 100, 46, true);
            _buttons.Add(_create);

            // join a room by its code
            var join = MenuKit.Frame(stage, "join", left, 284, width, 304);
            MenuKit.Label(join, Loc.T("play.join.title"), 48, MenuKit.Ink, TextAnchor.MiddleLeft, pad, 26, 500, 54);
            // in the editor, Unity Relay too, to test without Steam
            _steamTab = Tab(join, "Steam", width - pad - 220, () => ChooseOnline(b.Steam));
            _relayTab = Tab(join, "Relay", width - pad - 106, () => ChooseOnline(b.Relay));
            _code = MenuKit.Input(join, Loc.T("play.code"), Profile.Data.lastJoinCode, 12, pad, 98, 561, 108, 72, TextAnchor.MiddleCenter, true);
            _join = MenuKit.Plank(join, Loc.T("play.join"), JoinRoom, pad + 585, 102, 561, 100, 46, true);
            _buttons.Add(_join);
            _joinHint = MenuKit.Label(join, "", 26, MenuKit.Brown, TextAnchor.MiddleLeft, pad, 222, inner, 50, false);

            // everyone in front of this screen
            var local = MenuKit.Frame(stage, "local", left, 612, width, 184);
            MenuKit.Label(local, Loc.T("couch.title"), 48, MenuKit.Ink, TextAnchor.MiddleLeft, pad, 26, 600, 54);
            MenuKit.Label(local, Loc.T("couch.hint"), 26, MenuKit.Brown, TextAnchor.UpperLeft, pad, 86, 660, 80, false);
            _buttons.Add(MenuKit.Plank(local, Loc.T("couch.play"), CreateLocal, width - pad - 440, 42, 440, 100, 46, true));

            // local network / IP address, folded: few players need it
            var strip = MenuKit.Block(stage, "lan", BarColor, left, 820, width, 88).transform;
            _lanToggle = MenuKit.Plank(strip, Loc.T("play.lan"), ToggleLan, 18, 12, 250, 64, 30);
            _lanToggleText = _lanToggle.GetComponentInChildren<Text>();
            _lanHint = MenuKit.Label(strip, Loc.T("play.lan.hint"), 26, UI.Muted, TextAnchor.MiddleLeft, 294, 0, 920, 88, false).gameObject;
            var lan = MenuKit.Group(strip, "lan-open", 290, 0, 940, 88);
            _lan = lan.gameObject;
            var host = MenuKit.Plank(lan, Loc.T("play.lan.host"), HostLan, 0, 12, 210, 64, 30);
            MenuKit.Label(lan, Loc.T("play.lan.ip"), 24, MenuKit.Cream, TextAnchor.MiddleRight, 226, 0, 190, 88, false);
            _ip = MenuKit.Input(lan, "127.0.0.1", Profile.Data.lastIp, 40, 432, 12, 254, 64, 28);
            var joinIp = MenuKit.Plank(lan, Loc.T("play.lan.join"), JoinLan, 702, 12, 220, 64, 30);
            _buttons.Add(host);
            _buttons.Add(joinIp);
        }

        MenuKit.Card Tab(Transform parent, string label, float x, System.Action onClick, float y = 28)
        {
            var card = MenuKit.MakeCard(parent, "tab-" + label, onClick, x, y, 106, 50);
            MenuKit.Label(card.Root, label, 24, MenuKit.Ink, TextAnchor.MiddleCenter, 0, 0, 106, 50);
            _buttons.Add(card.button);
            return card;
        }

        void ToggleLan()
        {
            bool open = !_lan.activeSelf;
            _lan.SetActive(open);
            _lanHint.SetActive(!open);
            _lanToggleText.text = open ? Loc.T("ui.close") : Loc.T("play.lan");
        }

        void ChooseOnline(IOnlineService service)
        {
            if (_busy || NetBootstrap.I == null) return;
            NetBootstrap.I.ChooseOnline(service);
            RefreshOnline();
        }

        // The online parts follow the chosen service: highlighted tab, buttons, hints.
        void RefreshOnline()
        {
            var b = NetBootstrap.I;
            if (b == null) return;
            var online = b.Online;
            bool ready = online.IsAvailable;
            // the choice only exists where Relay does (the editor)
            bool choice = b.Relay.IsAvailable;
            _steamTab.button.gameObject.SetActive(choice);
            _relayTab.button.gameObject.SetActive(choice);
            _steamTab.SetOn(online == b.Steam);
            _relayTab.SetOn(online == b.Relay);
            SetAvailable(_steamTab.button, b.Steam.IsAvailable);
            SetAvailable(_relayTab.button, b.Relay.IsAvailable);
            SetAvailable(_create, ready);
            SetAvailable(_join, ready);
            _createHint.text = ready ? Loc.T("play.create.hint") : online.UnavailableReason;
            _joinHint.text = !ready ? online.UnavailableReason : online == b.Steam ? Loc.T("play.join.steam") : Loc.T("play.join.hint");
        }

        void BackToPlay()
        {
            _playBar.SetActive(true);
            MenuFocus.Push(_play, Back, _create.interactable ? _create : _lanToggle);
        }

        void SetAvailable(Button button, bool available)
        {
            if (available) _unavailable.Remove(button);
            else _unavailable.Add(button);
            button.interactable = available && !_busy;
        }

        /// <summary>Opens a room. The pirate leaves while it is being made; the arena loads when both are done.</summary>
        void Create(IOnlineService service, string pending)
        {
            var b = NetBootstrap.I;
            if (_busy || b == null) return;
            var leaving = Leave(pending);
            Run(async () =>
            {
                string error = await b.Host(service, () => leaving);
                if (error == null) return null;
                // refused at once: he still finishes leaving before he comes back, but the screen stays lit
                _refused = true;
                await leaving;
                return error;
            });
        }

        /// <summary>Joins a room, once the pirate has left: the arena appears as soon as the host answers.</summary>
        void Join(IOnlineService service, string target, string pending)
        {
            var b = NetBootstrap.I;
            if (_busy || b == null) return;
            var leaving = Leave(pending);
            Run(async () =>
            {
                await leaving;
                return this == null ? null : await b.Join(service, target);
            });
        }

        /// <summary>The page goes up, the pirate crosses the screen, then it goes dark until the player is in the lobby (see <see cref="LoadingCurtain"/>).</summary>
        async Task Leave(string pending)
        {
            _refused = false;
            SetStatus(null);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            if (_voyage != null)
            {
                _playBar.SetActive(false);
                var trip = _voyage.Depart();
                MenuFocus.Push(_voyage.Blocker, _voyage.Skip);
                await trip;
                if (this == null || _refused) return;
            }
            await LoadingCurtain.Close(Loc.T("loading.lobby"), pending);
        }

        async void Run(System.Func<Task<string>> action)
        {
            if (_busy || NetBootstrap.I == null) return;
            CommitName();
            _busy = true;
            foreach (var btn in _buttons) btn.interactable = false;
            string error = null;
            try { error = await action(); }
            catch (System.Exception e) { error = e.Message; }
            if (this == null) return; // scene changed
            _busy = false;
            foreach (var btn in _buttons) btn.interactable = !_unavailable.Contains(btn);
            if (error == null) return; // the curtain stays until the player is in the lobby
            LoadingCurtain.Open();
            SetStatus(error, true);
            if (_voyage != null) _voyage.ComeBack(BackToPlay);
        }

        // ---------------------------------------------------------------- Messages

        /// <summary>Message box at the top right, above every screen of the menu.</summary>
        void BuildToast()
        {
            var stage = MenuStage.Create(_root, "messages");
            _toast = MenuKit.Block(stage, "toast", MenuKit.Ink, 760, 36, 1076, 96).rectTransform;
            _toastText = MenuKit.Label(_toast, "", 28, MenuKit.Cream, TextAnchor.MiddleCenter, 24, 6, 1028, 84, false);
            _toastText.verticalOverflow = VerticalWrapMode.Truncate;
            _toastText.resizeTextForBestFit = true;
            _toastText.resizeTextMinSize = 18;
            _toastText.resizeTextMaxSize = 28;
        }

        /// <summary>Shows a message (null: none).</summary>
        void SetStatus(string text, bool error = false)
        {
            if (_toast == null) return;
            _toast.gameObject.SetActive(!string.IsNullOrEmpty(text));
            // "Jouer" has its panels on the right: the message goes under the title, beside them
            bool beside = _play != null && _play.gameObject.activeSelf;
            var size = beside ? new Vector2(480, 240) : new Vector2(1076, 96);
            _toast.anchoredPosition = beside ? (_ship != null ? new Vector2(56, -270) : new Vector2(84, -190)) : new Vector2(760, -36);
            _toast.sizeDelta = size;
            _toastText.rectTransform.sizeDelta = size - new Vector2(48, 12);
            _toastText.text = text ?? "";
            _toastText.color = error ? new Color(1f, 0.65f, 0.55f) : MenuKit.Cream;
        }

        // ---------------------------------------------------------------- In the hold: "Mon pirate", "Succès" and the options

        void BuildPirate()
        {
            _pirate = NewScreen("pirate", false);
            var page = Wall(_pirate, "mur_pirate", out var wall, out _);
            var prompts = new List<PromptBar.Prompt> { new PromptBar.Prompt("", "pad_dpad", Loc.T("ui.choose")), new PromptBar.Prompt("mouse_left", "pad_ok", Loc.T("ui.confirm")), new PromptBar.Prompt("key_esc", "pad_back", Loc.T("ui.back")) };
            FinishWall(_pirate, wall, _piratePage = PiratePage.Create(page), prompts);
        }

        void BuildAchievements()
        {
            _achievements = NewScreen("achievements", false);
            var page = Wall(_achievements, "mur_succes", out var wall, out var decor);
            var prompts = new List<PromptBar.Prompt> { new PromptBar.Prompt("mouse_left", "pad_dpad", Loc.T("ui.choose")), new PromptBar.Prompt("key_esc", "pad_back", Loc.T("ui.back")) };
            FinishWall(_achievements, wall, _achievementsPage = AchievementsPage.Create(page, decor), prompts);
        }

        void BuildOptions()
        {
            _options = NewScreen("options", false);
            var page = Wall(_options, "mur_options", out var wall, out var decor);
            var prompts = new List<PromptBar.Prompt> { new PromptBar.Prompt("", "pad_dpad", Loc.T("ui.choose")), new PromptBar.Prompt("mouse_left", "pad_ok", Loc.T("ui.confirm")), new PromptBar.Prompt("key_esc", "pad_back", Loc.T("ui.back")) };
            prompts.Add(new PromptBar.Prompt("", "pad_y", Loc.T("menu.credits")));
            FinishWall(_options, wall, _optionsPage = OptionsPage.Create(page, decor, _options, OpenCredits, ChangeLanguage), prompts);
        }

        /// <summary>The wall of a <see cref="WallPage"/>: the hold of the ship. Returns where what hangs on it goes.</summary>
        /// <param name="decor">What belongs to the wall and comes with it.</param>
        RectTransform Wall(RectTransform screen, string art, out RectTransform wall, out RectTransform decor)
        {
            wall = UI.Stretch(screen, "wall");
            var planks = wall.gameObject.AddComponent<Image>();
            planks.color = new Color(116 / 255f, 65 / 255f, 58 / 255f);
            planks.raycastTarget = false;
            // two screens wide and a little higher than the page, for the other screen shapes
            decor = MenuStage.Create(wall, "stage");
            MenuKit.Picture(decor, art, MenuKit.Art("Cale/" + art), -960, -240, 3840, 1320);
            return MenuStage.Create(screen, "page");
        }

        void FinishWall(RectTransform screen, RectTransform wall, WallPage page, List<PromptBar.Prompt> prompts)
        {
            if (page.HasPages) prompts.Insert(1, new PromptBar.Prompt("", "pad_lb pad_rb", Loc.T("ui.page")));
            Bar(screen, true, prompts.ToArray());
            // on the ship, the hold is under the deck: the camera goes down to it
            page.Prepare(screen, _voyage != null ? wall : null, _ship != null ? _ship.Sink : (System.Action<float>)null);
        }

        /// <summary>Leaving a screen keeps the name being typed.</summary>
        void CommitName()
        {
            if (_piratePage != null) _piratePage.CommitName();
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
