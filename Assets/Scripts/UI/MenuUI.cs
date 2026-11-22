using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace PirateBomb
{
    /// <summary>Menu principal : profil (pseudo, personnage, couleur, niveau) et connexion (Relay, LAN, Steam).</summary>
    public class MenuUI : MonoBehaviour
    {
        RectTransform _root;
        Text _status, _skinName, _variantName, _levelText, _lockText;
        Image _preview, _lock, _xpFill, _titleBomb;
        SpriteAnimator _previewAnim;
        TextField _name, _code, _ip;
        RectTransform _title;
        readonly List<Button> _buttons = new List<Button>();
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

            UI.Text(card, "Pseudo", 22, UI.Muted, TextAnchor.MiddleLeft, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-170, -488), new Vector2(200, 28), false);
            _name = UI.Input(card, "Ton pseudo", p.playerName, 20, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -520), new Vector2(520, 54));
            _name.EndEdit += v =>
            {
                Profile.Data.playerName = string.IsNullOrWhiteSpace(v) ? Profile.RandomName() : v.Trim();
                _name.text = Profile.Data.playerName;
                Profile.Save();
            };

            _levelText = UI.Text(card, "", 26, UI.Paper, TextAnchor.MiddleLeft, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-50, -585), new Vector2(520, 36), true);
            UI.Panel(card, "xp-bg", new Color(0.25f, 0.22f, 0.3f), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -615), new Vector2(520, 16));
            _xpFill = UI.Panel(card, "xp", new Color(0.6f, 1f, 0.5f), new Vector2(0.5f, 1), new Vector2(0, 1), new Vector2(-260, -615), new Vector2(520 * Profile.LevelProgress(p.xp), 16));
            RefreshProfile(false);
        }

        void BuildPlayCard()
        {
            var b = NetBootstrap.I;
            var card = UI.Panel(_root, "play", UI.Ink, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(380, -110), new Vector2(760, 640)).transform;
            UI.Text(card, "JOUER", 40, UI.Accent, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(700, 50), true);

            // En ligne (Unity Relay)
            bool relay = b != null && b.Relay.IsAvailable;
            UI.Text(card, relay ? "EN LIGNE  ·  code de salon" : "EN LIGNE  ·  " + (b != null ? b.Relay.UnavailableReason : ""), 24, UI.Muted, TextAnchor.MiddleLeft, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-40, -90), new Vector2(640, 30), false);
            // carte (choisie par celui qui héberge)
            var mapName = UI.Text(card, "", 26, UI.Paper, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -500), new Vector2(520, 40), false);
            var mapDesc = UI.Text(card, "", 20, UI.Muted, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -534), new Vector2(700, 30), false);
            void ShowMap()
            {
                var m = NetBootstrap.Maps[NetBootstrap.SelectedMap];
                mapName.text = "Carte (hôte) : " + m.name;
                mapDesc.text = m.desc;
            }
            ShowMap();
            _buttons.Add(UI.Button(card, "<", () => { NetBootstrap.SelectedMap--; ShowMap(); AudioFx.Play(Db.sfx.uiClick, 0.7f); }, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-300, -497), new Vector2(50, 44), UI.Muted));
            _buttons.Add(UI.Button(card, ">", () => { NetBootstrap.SelectedMap++; ShowMap(); AudioFx.Play(Db.sfx.uiClick, 0.7f); }, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(300, -497), new Vector2(50, 44), UI.Muted));

            var host = UI.Button(card, "Créer un salon", () => Run(() => b.Host(b.Relay), "Création du salon..."), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-180, -150), new Vector2(320, 64));
            _code = UI.Input(card, "CODE", Profile.Data.lastJoinCode, 12, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(90, -150), new Vector2(190, 64), true);
            var join = UI.Button(card, "Rejoindre", () => { Profile.Data.lastJoinCode = _code.text.Trim(); Profile.Save(); Run(() => b.Join(b.Relay, _code.text), "Connexion au salon..."); }, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(275, -150), new Vector2(160, 64));
            host.interactable = join.interactable = relay;
            _buttons.Add(host); _buttons.Add(join);

            // LAN / IP directe
            UI.Text(card, "RÉSEAU LOCAL / IP  ·  port 7777", 24, UI.Muted, TextAnchor.MiddleLeft, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-40, -230), new Vector2(640, 30), false);
            _buttons.Add(UI.Button(card, "Héberger", () => Run(() => b.Host(b.Direct), "Démarrage de l'hôte..."), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-180, -290), new Vector2(320, 64)));
            _ip = UI.Input(card, "127.0.0.1", Profile.Data.lastIp, 40, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(90, -290), new Vector2(190, 64));
            _buttons.Add(UI.Button(card, "Rejoindre", () => { Profile.Data.lastIp = _ip.text.Trim(); Profile.Save(); Run(() => b.Join(b.Direct, _ip.text), "Connexion..."); }, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(275, -290), new Vector2(160, 64)));

            // Steam
            bool steam = b != null && b.Steam.IsAvailable;
            UI.Text(card, steam ? "STEAM  ·  invite tes amis" : "STEAM  ·  " + (b != null ? b.Steam.UnavailableReason : ""), 24, UI.Muted, TextAnchor.MiddleLeft, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-40, -370), new Vector2(640, 30), false);
            var steamBtn = UI.Button(card, "Créer un salon Steam", () => Run(() => b.Host(b.Steam), "Création du lobby Steam..."), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -430), new Vector2(680, 64), new Color(0.55f, 0.75f, 1f));
            steamBtn.interactable = steam;
            _buttons.Add(steamBtn);

            _buttons.Add(UI.Button(card, "Quitter", Quit, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(300, 60), new Color(1f, 0.45f, 0.4f)));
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
            if (this == null) return; // scène changée
            _busy = false;
            foreach (var btn in _buttons) btn.interactable = true;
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
            // le chroma est toujours prévisualisé en couleur, même verrouillé (seul le personnage verrouillé reste en silhouette)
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
