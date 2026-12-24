using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>Single access point to the data (loaded from Resources/PanicOnBoardDatabase).</summary>
    [CreateAssetMenu(menuName = "Panic on Board/Database", fileName = "PanicOnBoardDatabase")]
    public class GameDatabase : ScriptableObject
    {
        public const string ResourcePath = "PanicOnBoardDatabase";
        static GameDatabase _instance;

        public static GameDatabase I
        {
            get
            {
                if (_instance == null) _instance = Resources.Load<GameDatabase>(ResourcePath);
                if (_instance == null) Debug.LogError("[PanicOnBoard] Database introuvable : lance 'Panic on Board > Setup complet du projet'.");
                return _instance;
            }
        }

        public static GameConfig Config => I.config;

        public GameConfig config;
        public SkinData[] skins;
        public SkinVariant[] variants;
        public ItemData[] items;
        public Color[] playerColors =
        {
            new Color(1f, 0.36f, 0.33f), new Color(0.3f, 0.65f, 1f), new Color(0.45f, 0.9f, 0.4f), new Color(1f, 0.82f, 0.25f),
            new Color(0.8f, 0.45f, 1f), new Color(1f, 0.55f, 0.15f), new Color(0.3f, 0.95f, 0.9f), new Color(1f, 0.5f, 0.8f)
        };

        [Header("Prefabs réseau")]
        public GameObject gameManagerPrefab;
        public GameObject playerPrefab;
        public GameObject bombPrefab;

        [Header("Présentation")]
        public Font font;
        public Font fontBold;
        public FxLibrary fx = new FxLibrary();
        public SfxLibrary sfx = new SfxLibrary();
        public Sprite white, circle, ring, glow, dot, vignette, cursor, indicator, panel, panelOutline, lockIcon, crown;
        public Sprite heart, heartEmpty;
        [Tooltip("Icônes de touches et de boutons (Kenney Input Prompts Pixel, CC0), retrouvées par leur nom : pad_a, key_r, mouse_left...")]
        public Sprite[] inputPrompts;

        System.Collections.Generic.Dictionary<string, Sprite> _prompts;

        // the icon list changed (editor, sync on import): rebuild the lookup on next use
        void OnValidate() => _prompts = null;
        public void RefreshPrompts() => _prompts = null;

        /// <summary>Input prompt icon by name (null if missing). The buttons of a gamepad are those of the one in use (<see cref="PadStyle"/>).</summary>
        public Sprite Prompt(string name)
        {
            if (_prompts == null)
            {
                _prompts = new System.Collections.Generic.Dictionary<string, Sprite>();
                if (inputPrompts != null)
                    foreach (var s in inputPrompts) if (s != null) _prompts[s.name] = s;
            }
            return _prompts.TryGetValue(PadStyle.Icon(name), out var sprite) || _prompts.TryGetValue(name, out sprite) ? sprite : null;
        }

        public Color PlayerColor(int slot) => playerColors[Mathf.Abs(slot) % playerColors.Length];
        public SkinData Skin(int i) => skins[Mathf.Clamp(i, 0, skins.Length - 1)];
        public SkinVariant Variant(int i) => variants[Mathf.Clamp(i, 0, variants.Length - 1)];
        public ItemData Item(int i) => (i >= 0 && i < items.Length) ? items[i] : null;
    }
}
