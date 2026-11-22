using System.Collections.Generic;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Grille logique de l'arène (identique sur tous les pairs, sérialisée dans la scène).
    /// Légende : '#' bloc plein, '~' vide (hors salle), '=' plateforme traversable, 'S' spawn, 'B' bombe d'entraînement,
    /// 'c' bougie, 'w' hublot, 't' table, 'h' chaise, 'k' chaîne, 'x' crâne, '.' vide,
    /// 'W' eau mortelle (niveau fixe), '|' mur invisible sans wall-jump, 'P' palmier de décor, 'F' drapeau,
    /// 'T' palmier-plateforme (feuillage traversable), 'K'/'k' bateau flottant (tourné vers la droite / la gauche).
    /// </summary>
    public class ArenaMap : MonoBehaviour
    {
        public static ArenaMap Instance { get; private set; }

        /// <summary>Habillage des blocs : cale du navire (pack Pirate Bomb) ou îles (pack Treasure Hunters).</summary>
        public enum TileStyle { Ship, Island }
        public TileStyle tileStyle = TileStyle.Ship;

        [TextArea(10, 40)] public string layout;
        [Tooltip("Coin bas-gauche de la cellule (0,0) dans le monde.")]
        public Vector2 origin;
        [Header("Règles de la carte")]
        public string displayName = "Le Navire";
        [Tooltip("Secondes d'immunité offertes aux non-porteurs au début de manche (utile quand tout le monde apparaît au même endroit).")]
        public float startGrace;
        [Tooltip("Chaque caisse contient au moins une bombe de démolition (cartes à salles à ouvrir).")]
        public bool guaranteeDemolition;

        [Header("Rendu (pour reconstruire le décor détruit)")]
        public UnityEngine.Tilemaps.Tilemap groundTilemap;
        public UnityEngine.Tilemaps.Tilemap backgroundTilemap;
        public UnityEngine.Tilemaps.TileBase backgroundTile;
        public TileEntry[] wallTiles = new TileEntry[0];

        [System.Serializable]
        public class TileEntry
        {
            public string key;
            public UnityEngine.Tilemaps.TileBase tile;
        }

        GameObject _colliders;
        Dictionary<string, UnityEngine.Tilemaps.TileBase> _tileLookup;

        [Header("Eau (carte des îles)")]
        [Tooltip("Eau dont le niveau change d'une manche à l'autre : basse aux manches impaires, haute aux manches paires.")]
        public bool tidalWater;
        [Tooltip("Surface de l'eau basse / haute (monde).")]
        public float waterLow = 5f, waterHigh = 15f;
        [Tooltip("Durée de la montée ou de la descente (s).")]
        public float waterChangeTime = 3f;

        /// <summary>La carte a de l'eau en bas : la toucher tue, la bombe qui y tombe revient à son propriétaire.</summary>
        public bool HasWater { get; private set; }
        /// <summary>Hauteur (monde) de la surface de l'eau (variable sur l'Archipel : marée d'une manche à l'autre).</summary>
        public float WaterSurface { get; private set; } = float.NegativeInfinity;
        /// <summary>L'eau est-elle en train de monter ou de descendre ?</summary>
        public bool WaterMoving { get; private set; }
        bool _waterInit;

        /// <summary>
        /// Niveau visé : celui de la manche en cours, ou de la prochaine pendant le choix et la pose des objets
        /// (on construit en voyant l'eau de la manche à venir). Manche 1 basse, 2 haute, 3 basse...
        /// </summary>
        public float WaterTarget()
        {
            var gm = GameManager.Instance;
            if (gm == null) return waterLow;
            int round = gm.Round.Value;
            var ph = gm.Phase.Value;
            if (ph == GamePhase.Pick || ph == GamePhase.Place) round++;
            if (ph == GamePhase.Lobby || ph == GamePhase.Results) round = 1;
            return round % 2 == 0 ? waterHigh : waterLow;
        }

        void Update()
        {
            if (!tidalWater) return;
            float target = WaterTarget();
            if (!_waterInit) { _waterInit = true; WaterSurface = target; }
            float speed = Mathf.Abs(waterHigh - waterLow) / Mathf.Max(0.1f, waterChangeTime);
            WaterMoving = !Mathf.Approximately(WaterSurface, target);
            WaterSurface = Mathf.MoveTowards(WaterSurface, target, speed * Time.deltaTime);
        }
        /// <summary>Le point est-il sous la surface (avec une marge de <paramref name="depth"/>) ?</summary>
        public bool IsUnderWater(Vector2 p, float depth = 0f) => HasWater && p.y < WaterSurface - depth;

        public int Width { get; private set; }
        public int Height { get; private set; }
        public Vector2 Size => new Vector2(Width, Height);
        public Vector2 Center => origin + Size * 0.5f;
        public IReadOnlyList<Vector2Int> SpawnCells => _spawns;
        public Vector2 PracticeBombSpot { get; private set; }
        /// <summary>Objets posés d'office au lancement de la partie ('H' potion de vie, 'V' potion de vitesse).</summary>
        public IReadOnlyList<(char kind, Vector2Int cell)> ItemSpawns => _itemSpawns;
        readonly List<(char, Vector2Int)> _itemSpawns = new List<(char, Vector2Int)>();

        char[,] _cells;
        readonly List<Vector2Int> _spawns = new List<Vector2Int>();
        readonly HashSet<Vector2Int> _protected = new HashSet<Vector2Int>();

        void Awake()
        {
            Instance = this;
            Parse();
            BuildColliders();
        }

        /// <summary>
        /// Collisions du décor construites à partir du layout (identiques sur tous les pairs) :
        /// les blocs '#' sont fusionnés en grands rectangles (moins de jointures, pas d'accroche).
        /// Les colliders de tilemap éventuels sont désactivés : leur génération différée est peu fiable.
        /// </summary>
        void BuildColliders()
        {
            foreach (var c in FindObjectsByType<CompositeCollider2D>(FindObjectsSortMode.None)) c.enabled = false;
            foreach (var c in FindObjectsByType<UnityEngine.Tilemaps.TilemapCollider2D>(FindObjectsSortMode.None)) c.enabled = false;

            if (_colliders != null) Destroy(_colliders);
            // murs invisibles : calque à part, hors du masque des murs (pas de wall-jump ni de glissade dessus)
            var barrier = new GameObject("ArenaBarriers") { layer = Layers.Barrier };
            barrier.transform.SetParent(transform, false);
            barrier.transform.position = origin;
            for (int x = 0; x < Width; x++)
            {
                int y = 0;
                while (y < Height)
                {
                    if (_cells[x, y] != '|') { y++; continue; }
                    int y0 = y;
                    while (y < Height && _cells[x, y] == '|') y++;
                    var b = barrier.AddComponent<BoxCollider2D>();
                    b.size = new Vector2(1f, y - y0 + 40f); // dépasse en haut : on ne passe pas par-dessus
                    b.offset = new Vector2(x + 0.5f, y0 + (y - y0 + 40f) * 0.5f);
                }
            }

            var go = new GameObject("ArenaColliders") { layer = Layers.Ground };
            _colliders = go;
            go.transform.SetParent(transform, false);
            go.transform.position = origin;
            var covered = new bool[Width, Height];
            int boxes = 0;
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    if (covered[x, y] || _cells[x, y] != '#') continue;
                    // étend horizontalement
                    int w = 1;
                    while (x + w < Width && _cells[x + w, y] == '#' && !covered[x + w, y]) w++;
                    // étend verticalement tant que la rangée entière est pleine
                    int h = 1;
                    while (y + h < Height)
                    {
                        bool full = true;
                        for (int i = 0; i < w && full; i++) full = _cells[x + i, y + h] == '#' && !covered[x + i, y + h];
                        if (!full) break;
                        h++;
                    }
                    for (int i = 0; i < w; i++)
                        for (int j = 0; j < h; j++)
                            covered[x + i, y + j] = true;
                    var box = go.AddComponent<BoxCollider2D>();
                    box.size = new Vector2(w, h);
                    box.offset = new Vector2(x + w * 0.5f, y + h * 0.5f);
                    boxes++;
                }
            }
            Debug.Log($"[PirateBomb] Arène : {boxes} colliders générés.");
        }

        // ================================================================ Décor destructible

        /// <summary>
        /// Bloc destructible par la bombe de démolition : pas la coque (aucun voisin vide ni bord de carte)
        /// et pas le sol directement sous un spawn.
        /// </summary>
        public bool IsDestructible(Vector2Int c)
        {
            if (At(c) != '#') return false; // les murs invisibles ne cassent pas
            if (c.x <= 0 || c.y <= 0 || c.x >= Width - 1 || c.y >= Height - 1) return false;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (IsVoid(new Vector2Int(c.x + dx, c.y + dy))) return false;
            foreach (var s in _spawns)
                if (s.x == c.x && s.y == c.y + 1) return false;
            return true;
        }

        public int CellIndex(Vector2Int c) => c.y * Width + c.x;
        public Vector2Int IndexCell(int i) => new Vector2Int(i % Width, i / Width);

        /// <summary>Repart du layout d'origine, retire les blocs détruits, puis reconstruit collisions et tuiles.</summary>
        public void ApplyDestroyed(IEnumerable<int> destroyed)
        {
            Parse();
            if (destroyed != null)
                foreach (int i in destroyed)
                {
                    var c = IndexCell(i);
                    if (InBounds(c) && _cells[c.x, c.y] == '#') _cells[c.x, c.y] = '.';
                }
            BuildColliders();
            Retile();
        }

        char Kind(int x, int y)
        {
            var c = At(new Vector2Int(x, y));
            if (x < 0 || y < 0 || x >= Width || y >= Height) return 'v';
            return c == '#' ? 's' : (c == '~' || c == '|') ? 'v' : 'i';
        }

        /// <summary>Clé d'une tuile d'île : s = bloc, a = air (eau, ciel, murs invisibles compris).</summary>
        char IsleKind(int x, int y) => At(new Vector2Int(x, y)) == '#' ? 's' : 'a';

        void Retile()
        {
            if (groundTilemap == null) return;
            if (_tileLookup == null)
            {
                _tileLookup = new Dictionary<string, UnityEngine.Tilemaps.TileBase>();
                foreach (var e in wallTiles) if (e != null && e.tile != null) _tileLookup[e.key] = e.tile;
            }
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    var pos = new Vector3Int(x, y, 0);
                    if (Kind(x, y) == 's')
                    {
                        string key = tileStyle == TileStyle.Island
                            ? "" + IsleKind(x, y + 1) + IsleKind(x + 1, y) + IsleKind(x, y - 1) + IsleKind(x - 1, y)
                            : "" + Kind(x, y + 1) + Kind(x + 1, y) + Kind(x, y - 1) + Kind(x - 1, y);
                        _tileLookup.TryGetValue(key, out var t);
                        groundTilemap.SetTile(pos, t);
                    }
                    else groundTilemap.SetTile(pos, null);
                    if (backgroundTilemap != null && backgroundTile != null && Kind(x, y) == 'i' && backgroundTilemap.GetTile(pos) == null)
                        backgroundTilemap.SetTile(pos, backgroundTile);
                }
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        public void Parse()
        {
            var rows = new List<string>();
            foreach (var r in (layout ?? "").Replace("\r", "").Split('\n'))
                if (r.Trim().Length > 0) rows.Add(r.TrimEnd());
            Height = rows.Count;
            Width = 0;
            foreach (var r in rows) Width = Mathf.Max(Width, r.Length);
            _cells = new char[Width, Height];
            _spawns.Clear();
            _protected.Clear();
            _itemSpawns.Clear();
            PracticeBombSpot = Center;
            int waterTop = -1;
            for (int row = 0; row < Height; row++)
            {
                int y = Height - 1 - row;
                for (int x = 0; x < Width; x++)
                {
                    char c = x < rows[row].Length ? rows[row][x] : '.';
                    _cells[x, y] = c;
                    if (c == 'S') _spawns.Add(new Vector2Int(x, y));
                    if (c == 'B') PracticeBombSpot = CellCenter(new Vector2Int(x, y));
                    if (c == 'H' || c == 'V') _itemSpawns.Add((c, new Vector2Int(x, y)));
                    if (c == 'W') waterTop = Mathf.Max(waterTop, y);
                }
            }
            HasWater = waterTop >= 0 || tidalWater;
            // la crête des vagues est un peu sous le haut de la rangée d'eau
            if (tidalWater) { WaterSurface = waterLow; _waterInit = false; }
            else WaterSurface = waterTop >= 0 ? origin.y + waterTop + 1f - 0.2f : float.NegativeInfinity;
            // ordre des spawns : alternance gauche/droite pour bien répartir les joueurs
            _spawns.Sort((a, b) => a.x.CompareTo(b.x));
            var ordered = new List<Vector2Int>();
            for (int i = 0, j = _spawns.Count - 1; i <= j; i++, j--)
            {
                ordered.Add(_spawns[i]);
                if (i != j) ordered.Add(_spawns[j]);
            }
            _spawns.Clear();
            _spawns.AddRange(ordered);
            foreach (var s in _spawns)
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = 0; dy <= 1; dy++)
                        _protected.Add(new Vector2Int(s.x + dx, s.y + dy));
        }

        public char At(Vector2Int c) => InBounds(c) ? _cells[c.x, c.y] : '#';
        public bool InBounds(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < Width && c.y < Height;
        static bool IsSolidChar(char c) => c == '#' || c == '|';
        public bool IsSolid(Vector2Int c) => IsSolidChar(At(c));
        public bool IsWater(Vector2Int c) => At(c) == 'W';
        public bool IsOneWay(Vector2Int c) => At(c) == '=' || At(c) == 'T';
        public bool IsVoid(Vector2Int c) => At(c) == '~';

        /// <summary>Cellule libre pour poser un objet (hors bordure, hors décor solide, hors zone de spawn).</summary>
        public bool IsBuildable(Vector2Int c)
        {
            if (c.x <= 0 || c.y <= 0 || c.x >= Width - 1 || c.y >= Height - 1) return false;
            if (IsSolid(c) || IsOneWay(c) || IsVoid(c) || IsWater(c)) return false;
            if (HasWater && CellCenter(c).y < WaterSurface + 0.3f) return false; // rien sous l'eau
            // la colonne au-dessus des bateaux reste libre (ils montent et descendent avec la marée)
            foreach (var boat in FloatingBoat.All)
                if (boat != null && Mathf.Abs(CellCenter(c).x - boat.X) < 1.9f && CellCenter(c).y < Mathf.Max(waterHigh, WaterSurface) + 3f) return false;
            return !_protected.Contains(c);
        }

        public Vector2 CellCenter(Vector2Int c) => origin + new Vector2(c.x + 0.5f, c.y + 0.5f);
        public Vector2 CellCorner(Vector2Int c) => origin + new Vector2(c.x, c.y);

        public Vector2Int WorldToCell(Vector2 w)
        {
            Vector2 l = w - origin;
            return new Vector2Int(Mathf.FloorToInt(l.x), Mathf.FloorToInt(l.y));
        }

        /// <summary>Position des pieds pour un emplacement de spawn.</summary>
        public Vector2 SpawnPosition(int slot)
        {
            if (_spawns.Count == 0) return Center;
            int n = _spawns.Count, i = Mathf.Abs(slot);
            var c = _spawns[i % n];
            // plusieurs joueurs sur le même point de départ (carte à 2 spawns) : on les écarte un peu
            int k = i / n;
            float dx = k == 0 ? 0f : (k % 2 == 1 ? -1f : 1f) * ((k + 1) / 2) * 0.8f;
            return CellCorner(c) + new Vector2(0.5f + dx, 0.02f);
        }
    }
}
