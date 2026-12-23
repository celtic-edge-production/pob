using System.Collections.Generic;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Logical grid of the arena (same on every peer, serialized in the scene).
    /// Legend: '#' solid block, '~' void (outside rooms), '=' pass-through platform, 'S' spawn, 'B' practice bomb,
    /// 'c' candle, 'w' porthole, 't' table, 'h' chair, 'k' chain, 'x' skull, '.' empty,
    /// 'W' deadly water (fixed level), '|' invisible wall without wall-jump, 'P' decorative palm, 'F' flag,
    /// 'T' palm platform (pass-through foliage), 'K'/'k' floating boat (facing right / left).
    /// </summary>
    public class ArenaMap : MonoBehaviour
    {
        public static ArenaMap Instance { get; private set; }

        /// <summary>Block skin: ship's hold (Pirate Bomb pack) or islands (Treasure Hunters pack).</summary>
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

        GameObject _colliders, _barriers;

        /// <summary>Blocks were destroyed or put back: what stands on them follows (see <see cref="Rooted"/>).</summary>
        public static event System.Action SceneryChanged;
        Dictionary<string, UnityEngine.Tilemaps.TileBase> _tileLookup;

        [Header("Eau (carte des îles)")]
        [Tooltip("Eau dont le niveau change d'une manche à l'autre : basse aux manches impaires, haute aux manches paires.")]
        public bool tidalWater;
        [Tooltip("Surface de l'eau basse / haute (monde).")]
        public float waterLow = 5f, waterHigh = 15f;
        [Tooltip("Durée de la montée ou de la descente (s).")]
        public float waterChangeTime = 3f;

        /// <summary>The map has water at the bottom: touching it kills, a bomb that falls in goes back to its owner.</summary>
        public bool HasWater { get; private set; }
        /// <summary>World height of the water surface (changes on the Archipelago: tide from one round to the next).</summary>
        public float WaterSurface { get; private set; } = float.NegativeInfinity;
        /// <summary>Is the water rising or falling?</summary>
        public bool WaterMoving { get; private set; }
        bool _waterInit;

        /// <summary>
        /// Target level: the current round's, or the next one's while picking and placing items
        /// (you build seeing the coming round's water). Round 1 low, 2 high, 3 low...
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
        /// <summary>Is the point under the surface (with a margin of <paramref name="depth"/>)?</summary>
        public bool IsUnderWater(Vector2 p, float depth = 0f) => HasWater && p.y < WaterSurface - depth;

        public int Width { get; private set; }
        public int Height { get; private set; }
        public Vector2 Size => new Vector2(Width, Height);
        public Vector2 Center => origin + Size * 0.5f;
        public IReadOnlyList<Vector2Int> SpawnCells => _spawns;
        public Vector2 PracticeBombSpot { get; private set; }
        /// <summary>Items placed by the map when the game starts ('H' health potion, 'V' gold coin).</summary>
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
        /// Scenery collisions built from the layout (same on every peer):
        /// '#' blocks are merged into big rectangles (fewer seams, nothing to catch on).
        /// Any tilemap colliders are disabled: their deferred generation is unreliable.
        /// </summary>
        void BuildColliders()
        {
            foreach (var c in FindObjectsByType<CompositeCollider2D>(FindObjectsSortMode.None)) c.enabled = false;
            foreach (var c in FindObjectsByType<UnityEngine.Tilemaps.TilemapCollider2D>(FindObjectsSortMode.None)) c.enabled = false;

            if (_colliders != null) Destroy(_colliders);
            if (_barriers != null) Destroy(_barriers);
            // invisible walls: their own layer, outside the wall mask (no wall-jump or wall-slide on them)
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
                    b.size = new Vector2(1f, y - y0 + 40f); // sticks out at the top: no way over it
                    b.offset = new Vector2(x + 0.5f, y0 + (y - y0 + 40f) * 0.5f);
                }
            }

            // islands: open sea all around, so the sides are only closed at the edge of the map, out of the camera's sight
            if (tileStyle == TileStyle.Island)
                foreach (float x in new[] { -0.5f, Width + 0.5f })
                {
                    var b = barrier.AddComponent<BoxCollider2D>();
                    b.size = new Vector2(1f, Height + 40f);
                    b.offset = new Vector2(x, (Height + 40f) * 0.5f);
                }
            _barriers = barrier;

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
                    // extend horizontally
                    int w = 1;
                    while (x + w < Width && _cells[x + w, y] == '#' && !covered[x + w, y]) w++;
                    // extend vertically while the whole row is solid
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
            Debug.Log($"[PanicOnBoard] Arène : {boxes} colliders générés.");
        }

        // ================================================================ Destructible scenery

        /// <summary>
        /// Block the demolition bomb can destroy: not the hull (no empty neighbour or map edge)
        /// and not the floor right under a spawn.
        /// </summary>
        public bool IsDestructible(Vector2Int c)
        {
            if (At(c) != '#') return false; // invisible walls do not break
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

        /// <summary>Starts again from the original layout, removes the destroyed blocks, then rebuilds collisions and tiles.</summary>
        public void ApplyDestroyed(IEnumerable<int> destroyed)
        {
            Parse();
            if (destroyed != null)
            {
                // the palms first: each one is looked for from its block, before any is gone
                var palms = new List<Vector2Int>();
                foreach (int i in destroyed)
                    if (PalmOn(IndexCell(i)) is Vector2Int palm) palms.Add(palm);
                foreach (var p in palms) _cells[p.x, p.y] = '.';
                foreach (int i in destroyed)
                {
                    var c = IndexCell(i);
                    if (InBounds(c) && _cells[c.x, c.y] == '#') _cells[c.x, c.y] = '.';
                }
            }
            BuildColliders();
            Retile();
            SceneryChanged?.Invoke();
        }

        /// <summary>The palm platform whose trunk stands on this block (null: none): it falls with the block.</summary>
        public Vector2Int? PalmOn(Vector2Int ground)
        {
            if (At(ground) != '#') return null;
            for (int y = ground.y + 1; y < Height; y++)
            {
                char c = At(new Vector2Int(ground.x, y));
                if (c == 'T') return new Vector2Int(ground.x, y);
                if (c == '#') return null;
            }
            return null;
        }

        char Kind(int x, int y)
        {
            var c = At(new Vector2Int(x, y));
            if (x < 0 || y < 0 || x >= Width || y >= Height) return 'v';
            return c == '#' ? 's' : (c == '~' || c == '|') ? 'v' : 'i';
        }

        /// <summary>Island tile key: s = block, a = air (water, sky and invisible walls included).</summary>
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
            // the wave crest is a bit below the top of the water row
            if (tidalWater) { WaterSurface = waterLow; _waterInit = false; }
            else WaterSurface = waterTop >= 0 ? origin.y + waterTop + 1f - 0.2f : float.NegativeInfinity;
            // spawn order: alternate left/right to spread the players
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

        /// <summary>Free cell to place an item (off the border, off solid scenery, off the spawn area).</summary>
        public bool IsBuildable(Vector2Int c)
        {
            if (c.x <= 0 || c.y <= 0 || c.x >= Width - 1 || c.y >= Height - 1) return false;
            if (IsSolid(c) || IsOneWay(c) || IsVoid(c) || IsWater(c)) return false;
            if (HasWater && CellCenter(c).y < WaterSurface + 0.3f) return false; // nothing under water
            // the column above the boats stays free (they rise and fall with the tide)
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

        /// <summary>Feet position for a spawn slot.</summary>
        public Vector2 SpawnPosition(int slot)
        {
            if (_spawns.Count == 0) return Center;
            int n = _spawns.Count, i = Mathf.Abs(slot);
            var c = _spawns[i % n];
            // several players on the same start point (map with 2 spawns): spread them a little
            int k = i / n;
            float dx = k == 0 ? 0f : (k % 2 == 1 ? -1f : 1f) * ((k + 1) / 2) * 0.8f;
            return CellCorner(c) + new Vector2(0.5f + dx, 0.02f);
        }
    }
}
