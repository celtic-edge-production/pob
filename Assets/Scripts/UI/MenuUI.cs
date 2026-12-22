using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PirateBomb
{
    /// <summary>
    /// Main menu, three screens over a scenery: the title (<see cref="SignMenu"/>), "Jouer" (create or join a room, by Steam code,
    /// Relay in the editor, or IP address) and "Mon pirate" (name, character, outfit, level). The scenery is chosen in GameConfig.
    /// </summary>
    public class MenuUI : MonoBehaviour
    {
        const float BarHeight = 66f;
        static readonly Color BarColor = new Color(MenuKit.Ink.r, MenuKit.Ink.g, MenuKit.Ink.b, 0.9f);

        class CharacterCard
        {
            public MenuKit.Card card;
            public Image portrait;
            public GameObject badge;
        }

        class OutfitCard
        {
            public MenuKit.Card card;
            public Image[] stripes;
            public Image padlock;
        }

        RectTransform _root, _home, _homePage, _play, _pirate, _homeDecor, _pirateDecor, _boat, _toast;
        Text _toastText;

        // title screen
        Image _me;
        RectTransform _tag;
        Text _tagName, _tagLevel;
        Image _tagXp;
        float _feet;

        // "Jouer"
        readonly List<Button> _buttons = new List<Button>();
        // Buttons of a connection that is not available here (Steam not running...): never re-enabled.
        readonly HashSet<Button> _unavailable = new HashSet<Button>();
        readonly List<MenuKit.Card> _maps = new List<MenuKit.Card>();
        Text _mapDesc, _createHint, _joinHint, _lanToggleText;
        TextField _code, _ip;
        Button _create, _join, _lanToggle;
        MenuKit.Card _steamTab, _relayTab;
        GameObject _lan, _lanHint;
        bool _busy;

        // "Mon pirate"
        readonly List<CharacterCard> _characters = new List<CharacterCard>();
        readonly List<OutfitCard> _outfits = new List<OutfitCard>();
        Image _hero;
        Text _heroLock, _outfitName, _level, _stats;
        Image _xp;
        TextField _name;
        int _skin, _variant;

        static GameDatabase Db => GameDatabase.I;
        static MenuDecor Decor => GameDatabase.Config.menuDecor;

        void Start()
        {
            TimeFx.ResetTime();
            PlayerController.UiBlocksInput = false;
            var canvas = UI.Canvas("Menu", 0);
            canvas.transform.SetParent(transform, false);
            _root = (RectTransform)canvas.transform;
            _skin = Profile.IsSkinUnlocked(Profile.Data.skin) ? Profile.Data.skin : 0;
            _variant = Profile.IsVariantUnlocked(Profile.Data.variant) ? Profile.Data.variant : 0;
            BuildDecor();
            BuildHome();
            BuildPlay();
            BuildPirate();
            BuildToast();
            Show(_home);
            AudioFx.Music(Db.sfx.music);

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
            _pirate.gameObject.SetActive(screen == _pirate);
            _homeDecor.gameObject.SetActive(screen != _pirate);
            _pirateDecor.gameObject.SetActive(screen == _pirate);
            if (screen == _home)
            {
                RefreshTag();
                MenuFocus.Push(_home, null, _home.GetComponentInChildren<SignMenu>().Current);
            }
            else if (screen == _play)
            {
                RefreshOnline();
                // no Steam (tests, LAN party): the local network is what the player needs
                if (!_create.interactable && !_lan.activeSelf) ToggleLan();
                MenuFocus.Push(_play, Back, _create.interactable ? _create : _lanToggle);
            }
            else
            {
                RefreshPirate();
                MenuFocus.Push(_pirate, Back, _characters.Count > 0 ? _characters[_skin].card.button : null);
            }
        }

        void Back()
        {
            if (!_busy) Show(_home);
        }

        void OpenOptions()
        {
            // no sign stays selected behind the window: Enter would press it again
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            // the title and the signs make room for the window; the scenery and the pirate stay
            _homePage.gameObject.SetActive(false);
            OptionsPanel.Open(_root, () => { if (_homePage != null) _homePage.gameObject.SetActive(true); });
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
        void Bar(RectTransform screen, bool back, params PromptBar.Prompt[] prompts)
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
                UI.Text(bar, "v" + Application.version + "  ·  Sprites : Pixel Frog  ·  Police : Pixelify Sans (OFL)", 22, UI.Muted, TextAnchor.MiddleRight, right, right, new Vector2(-48, 0), new Vector2(1000, 40), false, false);
                return;
            }
            var b = MenuKit.Plank(bar, "Retour", Back, 0, 0, 240, 54, 30);
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = right;
            rt.anchoredPosition = new Vector2(-48 - 120, 0); // held by its middle, see MenuKit
        }

        // ---------------------------------------------------------------- Scenery

        void BuildDecor()
        {
            var all = UI.Stretch(_root, "decor");
            if (Decor != MenuDecor.SceneMenu)
            {
                // the colour above the scenery, on screens taller than it
                var sky = all.gameObject.AddComponent<Image>();
                sky.color = Decor == MenuDecor.Ile ? new Color(222 / 255f, 198 / 255f, 160 / 255f) : new Color(94 / 255f, 76 / 255f, 88 / 255f);
                sky.raycastTarget = false;
            }
            _homeDecor = MenuStage.Create(all, "home");
            _pirateDecor = MenuStage.Create(all, "pirate");
            if (Decor == MenuDecor.Ile)
            {
                Wide(_homeDecor, "isle_back");
                _boat = MenuKit.Group(_homeDecor, "boat", 666, 822, 480, 156);
                MenuKit.Animated(_boat, MenuKit.Sheet("sail", 8, 9f), 174, -294);
                MenuKit.Animated(_boat, MenuKit.Sheet("boat", 6, 8f), 0, 0);
                MenuKit.Animated(_homeDecor, MenuKit.Sheet("flag", 9, 10f), 1218, 165);
                MenuKit.Picture(_homeDecor, "isles", MenuKit.Art("isle_front"), 0, 0, 1920, 1080);
                MenuKit.Animated(_homeDecor, MenuKit.Sheet("palm", 4, 6f), 1620, 204);

                Wide(_pirateDecor, "isle_back");
                // the same islands, moved so that the big one is under the pirate
                MenuKit.Picture(_pirateDecor, "isles", MenuKit.Art("isle_front"), -1104, 0, 1920, 1080);
                MenuKit.Animated(_pirateDecor, MenuKit.Sheet("palm", 4, 6f), 516, 204);
            }
            else if (Decor == MenuDecor.Cale)
            {
                foreach (var stage in new[] { _homeDecor, _pirateDecor }) Wide(stage, "hold");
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

        /// <summary>The sea in front of the islands (and of the pirate).</summary>
        static void Water(Transform stage)
        {
            if (Decor != MenuDecor.Ile) return;
            for (int i = -2; i < 5; i++) MenuKit.Animated(stage, MenuKit.Sheet("water", 4, 5f), i * 576, 954);
        }

        /// <summary>A character standing with its feet at (x, y), looking right.</summary>
        static Image Stand(Transform parent, string name, int skin, int variant, float x, float y, float scale)
        {
            var img = MenuKit.Picture(parent, name, null, 0, 0, 0, 0);
            Dress(img, skin, variant, x, y, scale);
            return img;
        }

        /// <summary>Gives a standing character this skin and outfit. Returns its height.</summary>
        static float Dress(Image img, int skin, int variant, float x, float y, float scale)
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
            bool hold = Decor == MenuDecor.Cale;
            var scene = MenuStage.Create(_home, "scene");
            _homePage = UI.Stretch(_home, "page");
            var stage = MenuStage.Create(_homePage, "page");

            if (Decor != MenuDecor.SceneMenu)
            {
                _feet = hold ? 891 : 723;
                _me = MenuKit.Picture(scene, "me", null, 0, 0, 0, 0);
                _tag = MenuKit.Group(stage, "tag", (hold ? 465 : 1515) - 300, 0, 600, 90);
                _tagName = MenuKit.Inked(MenuKit.Label(_tag, "", 38, MenuKit.Cream, TextAnchor.MiddleCenter, 120, 0, 360, 48));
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
            Water(scene);

            if (hold)
                foreach (float x in new[] { 759f, 1134f })
                    for (float y = -420; y < 780; y += 300) MenuKit.Picture(stage, "chain", MenuKit.Art("chain"), x, y, 27, 300);
            var align = hold ? TextAnchor.UpperCenter : TextAnchor.UpperLeft;
            float left = hold ? 0 : 84, width = hold ? 1920 : 1400;
            MenuKit.Inked(MenuKit.Label(stage, "Panic", hold ? 186 : 178, MenuKit.Cream, align, left, hold ? 19 : 14, width, 230), 8f, 12f);
            MenuKit.Inked(MenuKit.Label(stage, "on Board!", 132, MenuKit.Orange, align, left, hold ? 197 : 185, width, 170), 8f, 12f);

            if (!hold && Decor != MenuDecor.SceneMenu) MenuKit.Picture(stage, "post", MenuKit.Art("post"), 318, 366, 36, 480);
            var signs = SignMenu.Create(_home, stage);
            var entries = new (string label, System.Action action)[]
            {
                ("Jouer", () => Show(_play)), ("Mon pirate", () => Show(_pirate)), ("Options", OpenOptions), ("Quitter", Quit),
            };
            float top = 384;
            for (int i = 0; i < entries.Length; i++)
            {
                bool big = i == 0;
                float w = hold ? (big ? 570 : 450) : (big ? 492 : 420), h = hold ? (big ? 114 : 84) : (big ? 108 : 78);
                signs.Add(entries[i].label, entries[i].action, hold ? 960 - w * 0.5f : 96, top, w, h, big ? 64 : 42, big, !hold);
                top += h + (hold ? 21 : 12);
            }
            Bar(_homePage, false, new PromptBar.Prompt("key_up key_down", "pad_dpad", "Choisir"), new PromptBar.Prompt("key_enter", "pad_a", "Valider"));
        }

        void RefreshTag()
        {
            if (_me == null) return;
            var p = Profile.Data;
            float x = Decor == MenuDecor.Cale ? 465 : 1515;
            float height = Dress(_me, p.skin, p.variant, x, _feet, MenuKit.Pixel);
            _me.color = Db.Variant(p.variant).tint;
            _tag.anchoredPosition = new Vector2(x - 300, -(_feet - height - 112));
            _tagName.text = p.playerName;
            _tagLevel.text = "Niv. " + p.level;
            _tagXp.rectTransform.sizeDelta = new Vector2(132 * Profile.LevelProgress(p.xp), 12);
        }

        // ---------------------------------------------------------------- "Jouer"

        void BuildPlay()
        {
            var b = NetBootstrap.I;
            _play = NewScreen("play", true);
            var stage = MenuStage.Create(_play, "page");
            MenuKit.Inked(MenuKit.Label(stage, "Jouer", 104, MenuKit.Cream, TextAnchor.MiddleLeft, 84, 44, 800, 104));

            // create a room, on the map chosen here
            var make = MenuKit.Frame(stage, "create", 84, 180, 1092, 660);
            MenuKit.Label(make, "Créer un salon", 48, MenuKit.Ink, TextAnchor.MiddleLeft, 48, 40, 900, 54);
            int count = NetBootstrap.Maps.Length;
            float cardWidth = (996f - 24f * (count - 1)) / count, picture = (cardWidth - 12f) * 168f / 300f;
            for (int i = 0; i < count; i++)
            {
                int index = i;
                var card = MenuKit.MakeCard(make, "map-" + i, () => { NetBootstrap.SelectedMap = index; RefreshMaps(); }, 48 + i * (cardWidth + 24), 114, cardWidth, picture + 76);
                MenuKit.Picture(card.Root, "picture", MenuKit.Art("map_" + NetBootstrap.Maps[i].scene), 6, 6, cardWidth - 12, picture);
                MenuKit.Label(card.Root, NetBootstrap.Maps[i].name, 32, MenuKit.Ink, TextAnchor.MiddleLeft, 22, picture + 6, cardWidth - 28, 64);
                _maps.Add(card);
                _buttons.Add(card.button);
            }
            _mapDesc = MenuKit.Label(make, "", 28, MenuKit.Ink, TextAnchor.UpperLeft, 48, picture + 214, 996, 80, false);
            _create = MenuKit.Plank(make, "Créer le salon", () => Run(() => b.Host(b.Online), "Création du salon..."), 48, 526, 456, 92, 44, true);
            _createHint = MenuKit.Label(make, "", 26, MenuKit.Brown, TextAnchor.MiddleLeft, 540, 520, 510, 104, false);
            _buttons.Add(_create);

            // join a room by its code
            var join = MenuKit.Frame(stage, "join", 1212, 180, 624, 660);
            MenuKit.Label(join, "Rejoindre", 48, MenuKit.Ink, TextAnchor.MiddleLeft, 48, 40, 300, 54);
            MenuKit.Label(join, "Le code donné par ton ami", 28, MenuKit.Ink, TextAnchor.MiddleLeft, 48, 114, 528, 40, false);
            _code = MenuKit.Input(join, "CODE", Profile.Data.lastJoinCode, 12, 48, 172, 528, 126, 84, TextAnchor.MiddleCenter, true);
            _join = MenuKit.Plank(join, "Rejoindre le salon", () =>
            {
                Profile.Data.lastJoinCode = _code.text.Trim();
                Profile.Save();
                Run(() => b.Join(b.Online, _code.text), "Connexion au salon...");
            }, 48, 322, 528, 92, 44, true);
            _buttons.Add(_join);
            MenuKit.Block(join, "line", MenuKit.Edge, 48, 490, 528, 4);
            _joinHint = MenuKit.Label(join, "", 26, MenuKit.Brown, TextAnchor.UpperLeft, 48, 514, 528, 110, false);
            // in the editor, Unity Relay too, to test without Steam
            _steamTab = Tab(join, "Steam", 356, () => ChooseOnline(b.Steam));
            _relayTab = Tab(join, "Relay", 470, () => ChooseOnline(b.Relay));

            // local network / IP address, folded: few players need it
            var strip = MenuKit.Block(stage, "lan", BarColor, 84, 882, 1752, 96).transform;
            _lanToggle = MenuKit.Plank(strip, "Réseau local", ToggleLan, 24, 16, 270, 64, 30);
            _lanToggleText = _lanToggle.GetComponentInChildren<Text>();
            _lanHint = MenuKit.Label(strip, "Pour jouer sur le même réseau ou par adresse IP, sans Steam", 28, UI.Muted, TextAnchor.MiddleLeft, 324, 0, 1200, 96, false).gameObject;
            var lan = MenuKit.Group(strip, "lan-open", 324, 0, 1428, 96);
            _lan = lan.gameObject;
            var host = MenuKit.Plank(lan, "Héberger", () => Run(() => b.Host(b.Direct), "Démarrage de l'hôte..."), 60, 16, 270, 64, 30);
            MenuKit.Label(lan, "Adresse IP  (port 7777)", 28, MenuKit.Cream, TextAnchor.MiddleRight, 370, 0, 390, 96, false);
            _ip = MenuKit.Input(lan, "127.0.0.1", Profile.Data.lastIp, 40, 784, 16, 320, 64, 30);
            var joinIp = MenuKit.Plank(lan, "Rejoindre", () =>
            {
                Profile.Data.lastIp = _ip.text.Trim();
                Profile.Save();
                Run(() => b.Join(b.Direct, _ip.text), "Connexion...");
            }, 1128, 16, 270, 64, 30);
            _buttons.Add(host);
            _buttons.Add(joinIp);
            _lan.SetActive(false);

            Bar(_play, true, new PromptBar.Prompt("", "pad_dpad", "Choisir"), new PromptBar.Prompt("mouse_left", "pad_a", "Valider"), new PromptBar.Prompt("key_esc", "pad_b", "Retour"));
            RefreshMaps();
        }

        MenuKit.Card Tab(Transform parent, string label, float x, System.Action onClick)
        {
            var card = MenuKit.MakeCard(parent, "tab-" + label, onClick, x, 42, 106, 50);
            MenuKit.Label(card.Root, label, 24, MenuKit.Ink, TextAnchor.MiddleCenter, 0, 0, 106, 50);
            _buttons.Add(card.button);
            return card;
        }

        void RefreshMaps()
        {
            for (int i = 0; i < _maps.Count; i++) _maps[i].SetOn(i == NetBootstrap.SelectedMap);
            _mapDesc.text = NetBootstrap.Maps[NetBootstrap.SelectedMap].desc;
        }

        void ToggleLan()
        {
            bool open = !_lan.activeSelf;
            _lan.SetActive(open);
            _lanHint.SetActive(!open);
            _lanToggleText.text = open ? "Fermer" : "Réseau local";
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
            _createHint.text = ready ? "Tu recevras un code à donner à tes amis." : online.UnavailableReason;
            _joinHint.text = !ready ? online.UnavailableReason : online == b.Steam ? "Un ami t'invite sur Steam ? Accepte l'invitation avec Maj + Tab, sans code." : "";
        }

        void SetAvailable(Button button, bool available)
        {
            if (available) _unavailable.Remove(button);
            else _unavailable.Add(button);
            button.interactable = available && !_busy;
        }

        async void Run(System.Func<Task<string>> action, string pending)
        {
            if (_busy || NetBootstrap.I == null) return;
            CommitName();
            _busy = true;
            foreach (var btn in _buttons) btn.interactable = false;
            SetStatus(pending);
            string error = null;
            try { error = await action(); }
            catch (System.Exception e) { error = e.Message; }
            if (this == null) return; // scene changed
            _busy = false;
            foreach (var btn in _buttons) btn.interactable = !_unavailable.Contains(btn);
            if (error != null) SetStatus(error, true);
            else SetStatus("Connecté ! Chargement de l'arène...");
        }

        // ---------------------------------------------------------------- Messages

        /// <summary>Message box at the top right, above every screen of the menu.</summary>
        void BuildToast()
        {
            var stage = MenuStage.Create(_root, "messages");
            _toast = MenuKit.Block(stage, "toast", MenuKit.Ink, 760, 36, 1076, 96).rectTransform;
            _toastText = MenuKit.Label(_toast, "", 28, MenuKit.Cream, TextAnchor.MiddleCenter, 24, 6, 1028, 84, false);
        }

        /// <summary>Shows a message (null: none).</summary>
        void SetStatus(string text, bool error = false)
        {
            if (_toast == null) return;
            _toast.gameObject.SetActive(!string.IsNullOrEmpty(text));
            _toastText.text = text ?? "";
            _toastText.color = error ? new Color(1f, 0.65f, 0.55f) : MenuKit.Cream;
        }

        // ---------------------------------------------------------------- "Mon pirate"

        void BuildPirate()
        {
            var p = Profile.Data;
            _pirate = NewScreen("pirate", false);
            var stage = MenuStage.Create(_pirate, "page");
            MenuKit.Inked(MenuKit.Label(stage, "Mon pirate", 104, MenuKit.Cream, TextAnchor.MiddleLeft, 84, 44, 740, 104));
            _hero = MenuKit.Picture(stage, "hero", null, 0, 0, 0, 0);
            _heroLock = MenuKit.Inked(MenuKit.Label(stage, "", 38, new Color(1f, 0.81f, 0.44f), TextAnchor.MiddleCenter, 40, 180, 640, 50));
            Water(stage);

            // name, level, career
            var card = MenuKit.Frame(stage, "profile", 60, 762, 690, 216);
            MenuKit.Label(card, "Pseudo", 28, MenuKit.Ink, TextAnchor.MiddleLeft, 36, 28, 130, 66, false);
            _name = MenuKit.Input(card, "Ton pseudo", p.playerName, 20, 166, 28, 488, 66, 36);
            _name.EndEdit += v => CommitName();
            _level = MenuKit.Label(card, "", 32, MenuKit.Ink, TextAnchor.MiddleLeft, 36, 108, 180, 40);
            MenuKit.Block(card, "xp-line", MenuKit.Ink, 216, 115, 438, 26);
            MenuKit.Block(card, "xp-back", MenuKit.SandLine, 220, 119, 430, 18);
            _xp = MenuKit.Block(card, "xp", new Color(0.31f, 0.6f, 0.23f), 220, 119, 0, 18);
            _stats = MenuKit.Label(card, "", 26, MenuKit.Brown, TextAnchor.MiddleLeft, 36, 156, 618, 36, false);

            var frame = MenuKit.Frame(stage, "wardrobe", 828, 60, 1008, 918);
            MenuKit.Label(frame, "Personnage", 44, MenuKit.Ink, TextAnchor.MiddleLeft, 48, 38, 600, 52);
            const float inner = 912f, gap = 18f;
            int columns = Mathf.Max(3, Mathf.CeilToInt(Db.skins.Length / 2f));
            float w = (inner - gap * (columns - 1)) / columns;
            for (int i = 0; i < Db.skins.Length; i++)
            {
                int index = i;
                var data = Db.Skin(i);
                var c = new CharacterCard { card = MenuKit.MakeCard(frame, "skin-" + i, () => ChooseSkin(index), 48 + (i % columns) * (w + gap), 104 + (i / columns) * 308, w, 290) };
                // the characters keep whole pixels: as big as fits in the card
                float scale = w >= 260f ? 3f : 2f;
                c.portrait = Stand(c.card.Root, "portrait", i, 0, w * 0.5f, 240, scale);
                MenuKit.Label(c.card.Root, data.displayName, 28, MenuKit.Ink, TextAnchor.MiddleCenter, 6, 242, w - 12, 38);
                var badge = MenuKit.Block(c.card.Root, "badge", MenuKit.Ink, w - 142, 16, 126, 42);
                MenuKit.Picture(badge.transform, "lock", Db.lockIcon, 10, 7, 24, 27);
                MenuKit.Label(badge.transform, "Niv. " + data.unlockLevel, 24, MenuKit.Cream, TextAnchor.MiddleLeft, 42, 0, 84, 42, false);
                c.badge = badge.gameObject;
                _characters.Add(c);
            }

            MenuKit.Label(frame, "Tenue", 44, MenuKit.Ink, TextAnchor.MiddleLeft, 48, 724, 300, 52);
            _outfitName = MenuKit.Label(frame, "", 30, MenuKit.Brown, TextAnchor.MiddleRight, 348, 724, 612, 52, false);
            int outfits = Db.variants.Length;
            float o = (inner - 12f * (outfits - 1)) / outfits;
            for (int i = 0; i < outfits; i++)
            {
                int index = i;
                var c = new OutfitCard { card = MenuKit.MakeCard(frame, "outfit-" + i, () => ChooseVariant(index), 48 + i * (o + 12), 790, o, 75), stripes = new Image[3] };
                c.stripes[0] = MenuKit.Block(c.card.Root, "main", Color.white, 6, 6, o - 12, 31);
                c.stripes[1] = MenuKit.Block(c.card.Root, "second", Color.white, 6, 37, o - 12, 16);
                c.stripes[2] = MenuKit.Block(c.card.Root, "third", Color.white, 6, 53, o - 12, 16);
                c.padlock = MenuKit.Picture(c.card.Root, "lock", Db.lockIcon, o * 0.5f - 16, 19, 32, 36);
                _outfits.Add(c);
            }
            Bar(_pirate, true, new PromptBar.Prompt("", "pad_dpad", "Choisir"), new PromptBar.Prompt("mouse_left", "pad_a", "Valider"), new PromptBar.Prompt("key_esc", "pad_b", "Retour"));
        }

        void ChooseSkin(int skin)
        {
            _skin = skin;
            if (Profile.IsSkinUnlocked(skin)) { Profile.Data.skin = skin; Profile.Save(); }
            RefreshPirate();
            Bounce();
        }

        void ChooseVariant(int variant)
        {
            _variant = variant;
            if (Profile.IsVariantUnlocked(variant)) { Profile.Data.variant = variant; Profile.Save(); }
            RefreshPirate();
            Bounce();
        }

        void Bounce()
        {
            var s = _hero.rectTransform.localScale;
            _hero.rectTransform.localScale = new Vector3(Mathf.Sign(s.x) * 1.12f, 0.88f, 1f);
            AudioFx.Play(Db.sfx.taunt, 0.6f, 0.15f);
        }

        void RefreshPirate()
        {
            var skin = Db.Skin(_skin);
            var variant = Db.Variant(_variant);
            bool skinOk = Profile.IsSkinUnlocked(_skin), outfitOk = Profile.IsVariantUnlocked(_variant);
            // on the island's ground, or on the name card
            float feet = Decor == MenuDecor.Ile ? 723 : 762;
            float height = Dress(_hero, _skin, skinOk ? _variant : 0, 360, feet, 6f);
            // an outfit is always previewed in colour, even locked (only a locked character stays a silhouette)
            _hero.color = !skinOk ? new Color(0.1f, 0.1f, 0.12f) : outfitOk ? variant.tint : variant.tint * new Color(0.75f, 0.75f, 0.75f, 0.85f);
            _heroLock.text = !skinOk ? $"Se débloque au niveau {skin.unlockLevel}" : "";
            _heroLock.rectTransform.anchoredPosition = new Vector2(40, -Mathf.Max(156, feet - height - 60));

            for (int i = 0; i < _characters.Count; i++)
            {
                bool ok = Profile.IsSkinUnlocked(i);
                _characters[i].card.SetOn(i == _skin);
                _characters[i].portrait.color = ok ? Color.white : new Color(0.1f, 0.1f, 0.12f);
                _characters[i].badge.SetActive(!ok);
            }
            for (int i = 0; i < _outfits.Count; i++)
            {
                bool ok = Profile.IsVariantUnlocked(i);
                var c = _outfits[i];
                c.card.line.color = i == _variant ? new Color(1f, 0.54f, 0.12f) : MenuKit.Ink;
                c.card.fill.color = MenuKit.Ink;
                for (int s = 0; s < c.stripes.Length; s++)
                {
                    var color = StripeColor(skin, Db.Variant(i), s);
                    c.stripes[s].color = ok ? color : Color.Lerp(MenuKit.Ink, color, 0.4f);
                }
                c.padlock.enabled = !ok;
            }
            _outfitName.text = outfitOk ? variant.name : $"{variant.name}, au niveau {variant.unlockLevel}";

            var p = Profile.Data;
            _name.text = p.playerName;
            _level.text = "Niveau " + p.level;
            _xp.rectTransform.sizeDelta = new Vector2(430 * Profile.LevelProgress(p.xp), 18);
            _stats.text = p.gamesPlayed == 0 ? "Aucune partie jouée" : $"{p.wins} victoire{(p.wins > 1 ? "s" : "")} en {p.gamesPlayed} partie{(p.gamesPlayed > 1 ? "s" : "")}";
        }

        /// <summary>Colour of an outfit's main, second or third piece of clothing; the classic one has the character's own.</summary>
        static Color StripeColor(SkinData skin, SkinVariant variant, int slot)
        {
            if (variant.targets != null && variant.targets.Length > 0) return variant.targets[Mathf.Min(slot, variant.targets.Length - 1)];
            if (skin.palette == null || skin.palette.Length == 0) return MenuKit.Sand;
            var colors = skin.palette[Mathf.Min(slot, skin.palette.Length - 1)].colors;
            return colors != null && colors.Length > 0 ? (Color)colors[0] : MenuKit.Sand;
        }

        /// <summary>Keeps what is in the name field (a random name if it is empty).</summary>
        void CommitName()
        {
            if (_name == null) return;
            string n = _name.text.Trim();
            Profile.Data.playerName = n.Length == 0 ? Profile.RandomName() : n;
            Profile.Save();
            if (_name.text != Profile.Data.playerName) _name.text = Profile.Data.playerName;
        }

        // ----------------------------------------------------------------

        void Update()
        {
            if (_boat != null) _boat.anchoredPosition = new Vector2(666, -826 - Mathf.Sin(Time.unscaledTime * 1.6f) * 5f);
            if (_hero != null)
            {
                var rt = _hero.rectTransform;
                rt.localScale = Vector3.Lerp(rt.localScale, new Vector3(Mathf.Sign(rt.localScale.x), 1f, 1f), 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
            }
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
