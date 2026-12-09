using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace PirateBomb
{
    /// <summary>Main menu: profile (name, character, colour, level) and connection (Steam with a room code, Relay if Steam is not running, LAN).</summary>
    public class MenuUI : MonoBehaviour
    {
        RectTransform _root;
        Text _status, _skinName, _variantName, _levelText, _lockText;
        Image _preview, _lock, _xpFill, _titleBomb;
        SpriteAnimator _previewAnim;
        TextField _name, _code, _ip;
        Text _onlineLabel, _steamHint;
        Button _steamTab, _relayTab, _onlineHost, _onlineJoin;
        RectTransform _title;
        readonly List<Button> _buttons = new List<Button>();
        // Buttons of a connection that is not available here (Steam not running...): never re-enabled.
        readonly HashSet<Button> _unavailable = new HashSet<Button>();
        int _skin, _variant;
        bool _busy;

        static GameDatabase Db => GameDatabase.I;

        void Start()
        {
            TimeFx.ResetTime();
            PlayerController.UiBlocksInput = false;
            var canvas = UI.Canvas("Menu", 0);
            canvas.transform.SetParent(transform, false);
            _root = (RectTransform)canvas.transform;
            Build();
            MenuFocus.Push(_root, null, _onlineHost != null && _onlineHost.interactable ? _onlineHost : null);
            AudioFx.Music(Db.sfx.music);

            var b = NetBootstrap.I;
            if (b != null && !string.IsNullOrEmpty(b.PendingMessage))
            {
                SetStatus(b.PendingMessage, new Color(1f, 0.55f, 0.45f));
                b.PendingMessage = null;
            }
        }

        void Build()
        {
            var bg = UI.Image(_root, "bg", Db.white, new Color(0.13f, 0.11f, 0.16f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4000, 3000));
            bg.preserveAspect = false;

            _title = UI.Rect(_root, "title", new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -40), new Vector2(1400, 220));
            var t1 = UI.Text(_title, "PIRATE BOMB", 150, UI.Paper, TextAnchor.UpperCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(1400, 170), true);
            t1.GetComponent<Outline>().effectDistance = new Vector2(7, -7);
            var t2 = UI.Text(_title, "PARTY", 72, UI.Accent, TextAnchor.UpperCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -150), new Vector2(600, 90), true);
            t2.GetComponent<Outline>().effectDistance = new Vector2(5, -5);
            _titleBomb = UI.Image(_title, "bomb", null, Color.white, new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-120, -80), new Vector2(170, 190));
            var ta = _titleBomb.gameObject.AddComponent<SpriteAnimator>();
            ta.image = _titleBomb;
            ta.unscaledTime = true;
            ta.Play(Db.fx.bombOn);

            BuildProfileCard();
            BuildPlayCard();

            _status = UI.Text(_root, "", 30, UI.Paper, TextAnchor.MiddleCenter, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 60), new Vector2(1600, 50), false);
            UI.Text(_root, "v" + Application.version + "  ·  assets Pirate Bomb par Pixel Frog  ·  police Pixelify Sans (OFL)", 18, UI.Muted, TextAnchor.LowerRight, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-20, 12), new Vector2(1000, 30), false, false);
        }

        void BuildProfileCard()
        {
            var p = Profile.Data;
            _skin = Profile.IsSkinUnlocked(p.skin) ? p.skin : 0;
            _variant = Profile.IsVariantUnlocked(p.variant) ? p.variant : 0;

            var card = UI.Panel(_root, "profile", UI.Ink, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-430, -110), new Vector2(640, 640)).transform;
            UI.Text(card, "TON PIRATE", 40, UI.Accent, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(600, 50), true);

            _preview = UI.Image(card, "preview", null, Color.white, new Vector2(0.5f, 1), new Vector2(0.5f, 0), new Vector2(0, -330), new Vector2(240, 240));
            _previewAnim = _preview.gameObject.AddComponent<SpriteAnimator>();
            _previewAnim.image = _preview;
            _previewAnim.unscaledTime = true;
            _lock = UI.Image(card, "lock", Db.lockIcon, Color.white, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -210), new Vector2(64, 72));
            _lockText = UI.Text(card, "", 26, new Color(1f, 0.8f, 0.4f), TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -268), new Vector2(400, 40), true);

            _skinName = UI.Text(card, "", 34, UI.Paper, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -345), new Vector2(360, 46), true);
            _buttons.Add(UI.Button(card, "<", () => ChangeSkin(-1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-230, -340), new Vector2(64, 56)));
            _buttons.Add(UI.Button(card, ">", () => ChangeSkin(1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(230, -340), new Vector2(64, 56)));

            _variantName = UI.Text(card, "", 26, UI.Muted, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -400), new Vector2(360, 40), false);
            _buttons.Add(UI.Button(card, "<", () => ChangeVariant(-1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-170, -397), new Vector2(50, 44), UI.Muted));
            _buttons.Add(UI.Button(card, ">", () => ChangeVariant(1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(170, -397), new Vector2(50, 44), UI.Muted));

            UI.Text(card, "Pseudo", 22, UI.Muted, TextAnchor.MiddleLeft, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-170, -462), new Vector2(200, 28), false);
            _name = UI.Input(card, "Ton pseudo", p.playerName, 20, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -492), new Vector2(520, 54));
            _name.EndEdit += v =>
            {
                Profile.Data.playerName = string.IsNullOrWhiteSpace(v) ? Profile.RandomName() : v.Trim();
                _name.text = Profile.Data.playerName;
                Profile.Save();
            };

            _levelText = UI.Text(card, "", 26, UI.Paper, TextAnchor.MiddleLeft, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -560), new Vector2(520, 36), true);
            UI.Panel(card, "xp-bg", new Color(0.25f, 0.22f, 0.3f), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -606), new Vector2(520, 16));
            _xpFill = UI.Panel(card, "xp", new Color(0.6f, 1f, 0.5f), new Vector2(0.5f, 1), new Vector2(0, 1), new Vector2(-260, -606), new Vector2(520 * Profile.LevelProgress(p.xp), 16));
            RefreshProfile(false);
        }

        void BuildPlayCard()
        {
            var b = NetBootstrap.I;
            var top = new Vector2(0.5f, 1);
            var card = UI.Panel(_root, "play", UI.Ink, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(380, -110), new Vector2(760, 640)).transform;
            UI.Text(card, "JOUER", 40, UI.Accent, TextAnchor.MiddleCenter, top, top, new Vector2(0, -24), new Vector2(700, 50), true);

            // Online, by room code: Steam. In the editor, Unity Relay too (tabs), to test without Steam.
            _onlineLabel = UI.Text(card, "", 24, UI.Muted, TextAnchor.MiddleLeft, top, top, new Vector2(-130, -90), new Vector2(460, 30), false);
            _steamTab = UI.Button(card, "Steam", () => ChooseOnline(b.Steam), top, top, new Vector2(200, -90), new Vector2(110, 40), null, 22);
            _relayTab = UI.Button(card, "Relay", () => ChooseOnline(b.Relay), top, top, new Vector2(315, -90), new Vector2(110, 40), null, 22);
            _onlineHost = UI.Button(card, "Créer un salon", () => Run(() => b.Host(b.Online), "Création du salon..."), top, top, new Vector2(-180, -150), new Vector2(320, 64));
            _code = UI.Input(card, "CODE", Profile.Data.lastJoinCode, 12, top, top, new Vector2(90, -150), new Vector2(190, 64), true);
            _onlineJoin = UI.Button(card, "Rejoindre", () => { Profile.Data.lastJoinCode = _code.text.Trim(); Profile.Save(); Run(() => b.Join(b.Online, _code.text), "Connexion au salon..."); }, top, top, new Vector2(275, -150), new Vector2(160, 64));
            _steamHint = UI.Text(card, "Tes amis Steam peuvent aussi te rejoindre par invitation (Maj+Tab).", 20, UI.Muted, TextAnchor.MiddleLeft, top, top, new Vector2(-10, -222), new Vector2(700, 28), false);
            _buttons.Add(_steamTab); _buttons.Add(_relayTab); _buttons.Add(_onlineHost); _buttons.Add(_onlineJoin);

            // LAN / direct IP
            UI.Text(card, "RÉSEAU LOCAL / IP  ·  port 7777", 24, UI.Muted, TextAnchor.MiddleLeft, top, top, new Vector2(-40, -258), new Vector2(640, 30), false);
            _buttons.Add(UI.Button(card, "Héberger", () => Run(() => b.Host(b.Direct), "Démarrage de l'hôte..."), top, top, new Vector2(-180, -300), new Vector2(320, 64)));
            _ip = UI.Input(card, "127.0.0.1", Profile.Data.lastIp, 40, top, top, new Vector2(90, -300), new Vector2(190, 64));
            _buttons.Add(UI.Button(card, "Rejoindre", () => { Profile.Data.lastIp = _ip.text.Trim(); Profile.Save(); Run(() => b.Join(b.Direct, _ip.text), "Connexion..."); }, top, top, new Vector2(275, -300), new Vector2(160, 64)));

            // map (chosen by whoever hosts)
            var mapName = UI.Text(card, "", 26, UI.Paper, TextAnchor.MiddleCenter, top, top, new Vector2(0, -408), new Vector2(520, 40), false);
            var mapDesc = UI.Text(card, "", 20, UI.Muted, TextAnchor.UpperCenter, top, top, new Vector2(0, -448), new Vector2(660, 56), false);
            void ShowMap()
            {
                var m = NetBootstrap.Maps[NetBootstrap.SelectedMap];
                mapName.text = "Carte (hôte) : " + m.name;
                mapDesc.text = m.desc;
            }
            ShowMap();
            _buttons.Add(UI.Button(card, "<", () => { NetBootstrap.SelectedMap--; ShowMap(); AudioFx.Play(Db.sfx.uiClick, 0.7f); }, top, top, new Vector2(-300, -405), new Vector2(50, 44), UI.Muted));
            _buttons.Add(UI.Button(card, ">", () => { NetBootstrap.SelectedMap++; ShowMap(); AudioFx.Play(Db.sfx.uiClick, 0.7f); }, top, top, new Vector2(300, -405), new Vector2(50, 44), UI.Muted));

            _buttons.Add(UI.Button(card, "Options", () => OptionsPanel.Open(_root), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-170, 30), new Vector2(300, 60), UI.Muted));
            _buttons.Add(UI.Button(card, "Quitter", Quit, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(170, 30), new Vector2(300, 60), new Color(1f, 0.45f, 0.4f)));

            RefreshOnline();
        }

        void ChooseOnline(IOnlineService service)
        {
            if (_busy || NetBootstrap.I == null) return;
            NetBootstrap.I.ChooseOnline(service);
            RefreshOnline();
        }

        // The online section follows the chosen service: highlighted tab, label, buttons, Steam hint.
        void RefreshOnline()
        {
            var b = NetBootstrap.I;
            if (b == null) return;
            var online = b.Online;
            bool ready = online.IsAvailable;
            _onlineLabel.text = ready ? "EN LIGNE  ·  code de salon" : "EN LIGNE  ·  " + online.UnavailableReason;
            // the choice only exists where Relay does (the editor)
            bool choice = b.Relay.IsAvailable;
            _steamTab.gameObject.SetActive(choice);
            _relayTab.gameObject.SetActive(choice);
            SetTab(_steamTab, online == b.Steam, b.Steam.IsAvailable);
            SetTab(_relayTab, online == b.Relay, b.Relay.IsAvailable);
            SetAvailable(_onlineHost, ready);
            SetAvailable(_onlineJoin, ready);
            _steamHint.gameObject.SetActive(ready && online == b.Steam);
        }

        void SetTab(Button tab, bool selected, bool available)
        {
            tab.image.color = selected ? UI.Accent : UI.Muted;
            SetAvailable(tab, available);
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
            SetStatus(pending, UI.Paper);
            string error = null;
            try { error = await action(); }
            catch (System.Exception e) { error = e.Message; }
            if (this == null) return; // scene changed
            _busy = false;
            foreach (var btn in _buttons) btn.interactable = !_unavailable.Contains(btn);
            if (error != null) SetStatus(error, new Color(1f, 0.55f, 0.45f));
            else SetStatus("Connecté ! Chargement de l'arène...", new Color(0.6f, 1f, 0.5f));
        }

        void CommitName()
        {
            if (_name == null) return;
            string n = _name.text.Trim();
            Profile.Data.playerName = string.IsNullOrWhiteSpace(n) ? Profile.RandomName() : n;
            Profile.Save();
        }

        void SetStatus(string text, Color color)
        {
            _status.text = text;
            _status.color = color;
        }

        void ChangeSkin(int dir)
        {
            _skin = (_skin + dir + Db.skins.Length) % Db.skins.Length;
            if (Profile.IsSkinUnlocked(_skin)) { Profile.Data.skin = _skin; Profile.Save(); }
            RefreshProfile(true);
        }

        void ChangeVariant(int dir)
        {
            _variant = (_variant + dir + Db.variants.Length) % Db.variants.Length;
            if (Profile.IsVariantUnlocked(_variant)) { Profile.Data.variant = _variant; Profile.Save(); }
            RefreshProfile(true);
        }

        void RefreshProfile(bool bounce)
        {
            var skin = Db.Skin(_skin);
            var variant = Db.Variant(_variant);
            bool skinOk = Profile.IsSkinUnlocked(_skin), varOk = Profile.IsVariantUnlocked(_variant);
            // the chroma is always previewed in colour, even locked (only the locked character stays a silhouette)
            _previewAnim.Play(skinOk ? SkinPalette.Get(_skin, _variant, AnimKey.Idle) : skin.Get(AnimKey.Idle), true);
            _preview.transform.localScale = new Vector3(skin.facesRight ? 1 : -1, 1, 1);
            _preview.color = skinOk ? (varOk ? variant.tint : variant.tint * new Color(0.75f, 0.75f, 0.75f, 0.85f)) : new Color(0.1f, 0.1f, 0.12f);
            _lock.enabled = !skinOk;
            _lockText.text = skinOk ? "" : $"Niveau {skin.unlockLevel}";
            _skinName.text = skin.displayName;
            _variantName.text = varOk ? variant.name : $"{variant.name}  ·  verrouillé (niv. {variant.unlockLevel})";
            _variantName.color = varOk ? UI.Muted : new Color(1f, 0.7f, 0.4f, 0.8f);
            var p = Profile.Data;
            _levelText.text = $"Niveau {p.level}   ·   {p.wins} victoire{(p.wins > 1 ? "s" : "")} / {p.gamesPlayed} partie{(p.gamesPlayed > 1 ? "s" : "")}";
            if (bounce)
            {
                _preview.rectTransform.localScale = new Vector3((skin.facesRight ? 1 : -1) * 1.15f, 0.85f, 1);
                AudioFx.Play(Db.sfx.taunt, 0.6f, 0.15f);
            }
        }

        void Update()
        {
            if (_title != null) _title.anchoredPosition = new Vector2(0, -40 + Mathf.Sin(Time.unscaledTime * 1.6f) * 6f);
            if (_titleBomb != null) _titleBomb.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(Time.unscaledTime * 3f) * 8f);
            if (_preview != null)
            {
                var s = _preview.rectTransform.localScale;
                float sign = Mathf.Sign(s.x);
                _preview.rectTransform.localScale = Vector3.Lerp(s, new Vector3(sign, 1, 1), Time.unscaledDeltaTime * 10f);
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