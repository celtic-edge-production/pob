using System.Collections.Generic;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Graphe de navigation des bots, construit sur la grille de l'arène (1 case = 1 unité) :
    /// nœuds = cases où l'on peut se tenir debout, arêtes = marcher, se laisser tomber, traverser
    /// une plateforme vers le bas, sauter (simple ou double), escalader un mur trop haut en wall-jump.
    /// Le coût des cases proches des pièges
    /// est majoré pour que les bots les contournent. Reconstruit dès que la carte change.
    /// </summary>
    public static class BotNav
    {
        public enum Move : byte { Walk, Fall, Drop, Jump, DoubleJump, WallClimb }

        public struct Edge
        {
            public int to;
            public Move kind;
            public float cost;
        }

        public const int MaxJumpUp = 4, MaxJumpDx = 5, MaxJumpDown = 7, MaxClimb = 10;

        static int _w, _h, _signature = int.MinValue, _pendingSig = int.MinValue;
        static float _builtAt = -100f, _pendingAt;
        static bool[] _solid, _platform, _standable, _noSupport, _blockUp;
        // arêtes où un bot s'est retrouvé coincé (obstacle mal modélisé) : très chères pendant quelques secondes
        static readonly Dictionary<long, float> _penalties = new Dictionary<long, float>();
        static float[] _danger;
        static List<Edge>[] _edges;
        static readonly List<int> _nodes = new List<int>();

        // cache des Dijkstra (plusieurs bots partagent souvent le même point de départ)
        class Result { public int start; public float time; public float[] dist; public int[] prev; public Move[] prevKind; }
        static readonly Dictionary<int, Result> _cache = new Dictionary<int, Result>();

        static GameConfig C => GameDatabase.Config;
        public static int Width => _w;
        public static IReadOnlyList<int> Nodes => _nodes;
        public static bool Ready => _edges != null;

        public static Vector2Int CellOf(int i) => new Vector2Int(i % _w, i / _w);
        public static int Index(Vector2Int c) => c.y * _w + c.x;
        public static bool IsStandable(int i) => _standable != null && i >= 0 && i < _standable.Length && _standable[i];
        public static float Danger(int i) => _danger != null && i >= 0 && i < _danger.Length ? _danger[i] : 0f;
        public static List<Edge> EdgesOf(int i) => _edges[i];
        public static Vector2 FeetOf(int i)
        {
            var a = ArenaMap.Instance;
            var c = CellOf(i);
            return a.CellCorner(c) + new Vector2(0.5f, 0.02f);
        }

        // ================================================================ Construction

        /// <summary>Signature de la carte : objets posés et blocs détruits.</summary>
        static int Signature()
        {
            int s = 17;
            foreach (var p in Placeable.All)
                if (p != null) s = s * 31 + p.CellX.Value * 97 + p.CellY.Value * 13 + p.ItemIndex.Value + p.Rot.Value * 7;
            var bm = BuildManager.Instance;
            if (bm != null && bm.DestroyedCells != null) s = s * 31 + bm.DestroyedCells.Count;
            // marée : on reconstruit quand l'eau s'est posée à un autre niveau (les bateaux ont bougé)
            var arena = ArenaMap.Instance;
            if (arena != null && arena.HasWater) s = s * 31 + Mathf.RoundToInt(arena.WaterSurface * 2f) + (arena.WaterMoving ? 7919 : 0);
            return s;
        }

        /// <summary>Reconstruit si la carte a changé (ou toutes les 6 s par sécurité).</summary>
        public static void EnsureFresh()
        {
            var arena = ArenaMap.Instance;
            if (arena == null) return;
            int sig = Signature();
            bool sameSize = arena.Width == _w && arena.Height == _h;
            if (_edges != null && sameSize)
            {
                if (sig == _signature && Time.time - _builtAt < 6f) return;
                // la carte vient de changer : on laisse les colliders s'installer (destructions différées à la fin d'image)
                if (sig != _signature)
                {
                    if (sig != _pendingSig) { _pendingSig = sig; _pendingAt = Time.time + 0.25f; }
                    if (Time.time < _pendingAt) return;
                }
            }
            _signature = sig;
            Build(arena);
        }

        static void Build(ArenaMap arena)
        {
            Physics2D.SyncTransforms();
            _builtAt = Time.time;
            _cache.Clear();
            _w = arena.Width;
            _h = arena.Height;
            int n = _w * _h;
            _solid = new bool[n];
            _platform = new bool[n];
            _noSupport = new bool[n];
            _blockUp = new bool[n];
            _standable = new bool[n];
            _danger = new float[n];
            _edges = new List<Edge>[n];
            _nodes.Clear();

            for (int y = 0; y < _h; y++)
                for (int x = 0; x < _w; x++)
                {
                    var c = new Vector2Int(x, y);
                    int i = Index(c);
                    Vector2 center = arena.CellCenter(c);
                    _solid[i] = arena.IsSolid(c) || Physics2D.OverlapBox(center, new Vector2(0.7f, 0.7f), 0f, Layers.WallMask) != null;
                }
            ClassifyOneWays(arena);
            for (int y = 1; y < _h; y++)
                for (int x = 0; x < _w; x++)
                {
                    int i = y * _w + x, below = i - _w;
                    if (_solid[i] || _platform[i]) continue;
                    if (!((_solid[below] && !_noSupport[below]) || _platform[below])) continue;
                    if (arena.IsVoid(new Vector2Int(x, y))) continue;
                    if (arena.IsUnderWater(arena.CellCorner(new Vector2Int(x, y)) + new Vector2(0.5f, 0.05f))) continue; // noyé
                    _standable[i] = true;
                    _nodes.Add(i);
                }

            ComputeDanger(arena);
            foreach (int i in _nodes) _edges[i] = BuildEdges(i);
        }

        /// <summary>
        /// Plateformes à sens unique selon l'orientation de leur effecteur (planches tournées par les joueurs) :
        /// vers le haut = sol traversable, vers le bas = plafond qu'on ne traverse pas en sautant,
        /// sur le côté = mur (on ne compte pas dessus pour passer). Les plateformes mobiles sont ignorées.
        /// </summary>
        static void ClassifyOneWays(ArenaMap arena)
        {
            var all = Physics2D.OverlapAreaAll(arena.origin - Vector2.one, arena.origin + new Vector2(_w, _h) + Vector2.one, 1 << Layers.OneWay);
            foreach (var col in all)
            {
                if (col == null || col.isTrigger || !col.enabled) continue;
                if (col.GetComponentInParent<MovingPlatform>() != null) continue;
                var eff = col.GetComponent<PlatformEffector2D>();
                if (eff == null && col.attachedRigidbody != null) eff = col.attachedRigidbody.GetComponent<PlatformEffector2D>();
                Vector2 up = col.transform.up;
                if (eff != null) up = Quaternion.Euler(0f, 0f, eff.rotationalOffset) * up;
                var b = col.bounds;
                int x0 = Mathf.FloorToInt(b.min.x + 0.05f - arena.origin.x), x1 = Mathf.FloorToInt(b.max.x - 0.05f - arena.origin.x);
                int y0 = Mathf.FloorToInt(b.min.y + 0.05f - arena.origin.y), y1 = Mathf.FloorToInt(b.max.y - 0.05f - arena.origin.y);
                for (int y = Mathf.Max(0, y0); y <= Mathf.Min(_h - 1, y1); y++)
                    for (int x = Mathf.Max(0, x0); x <= Mathf.Min(_w - 1, x1); x++)
                    {
                        int i = y * _w + x;
                        if (_solid[i] && !_noSupport[i]) continue;
                        if (up.y > 0.7f) _platform[i] = true;
                        else if (up.y < -0.7f) _blockUp[i] = true;
                        else { _solid[i] = true; _noSupport[i] = true; }
                    }
            }
        }

        static bool BlockUp(int x, int y) => x >= 0 && y >= 0 && x < _w && y < _h && _blockUp[y * _w + x];

        /// <summary>Un bot s'est coincé sur cette arête : on la rend très chère quelques secondes pour qu'il cherche un autre chemin.</summary>
        public static void Penalize(int from, int to, float seconds)
        {
            if (from < 0 || to < 0) return;
            _penalties[(long)from << 32 | (uint)to] = Time.time + seconds;
            _cache.Clear();
        }

        static float Penalty(int from, int to)
        {
            if (_penalties.Count == 0) return 0f;
            long key = (long)from << 32 | (uint)to;
            if (!_penalties.TryGetValue(key, out float until)) return 0f;
            if (until > Time.time) return 40f;
            _penalties.Remove(key);
            return 0f;
        }

        static bool Free(int x, int y) => x >= 0 && y >= 0 && x < _w && y < _h && !_solid[y * _w + x];
        static bool Plat(int x, int y) => x >= 0 && y >= 0 && x < _w && y < _h && _platform[y * _w + x];
        static bool Stand(int x, int y) => x >= 0 && y >= 0 && x < _w && y < _h && _standable[y * _w + x];

        /// <summary>Première case où l'on atterrit en tombant dans la colonne x à partir de y (inclus).</summary>
        static int LandBelow(int x, int y)
        {
            for (int k = y; k >= 1; k--)
            {
                if (!Free(x, k)) return -1;
                if (Stand(x, k)) return k;
            }
            return -1;
        }

        static List<Edge> BuildEdges(int i)
        {
            var list = new List<Edge>();
            var c = CellOf(i);
            int x = c.x, y = c.y;
            // marcher / tomber
            for (int s = -1; s <= 1; s += 2)
            {
                int nx = x + s;
                if (!Free(nx, y)) continue;
                if (Stand(nx, y)) { Add(list, nx, y, Move.Walk, 1f); continue; }
                int land = LandBelow(nx, y);
                if (land >= 0) Add(list, nx, land, Move.Fall, 1f + (y - land) * 0.35f);
            }
            // traverser la plateforme vers le bas
            if (Plat(x, y - 1))
            {
                int land = LandBelow(x, y - 2);
                if (land >= 0 && Free(x, y - 1)) Add(list, x, land, Move.Drop, 1.4f + (y - land) * 0.35f);
            }
            // sauts
            for (int dy = -MaxJumpDown; dy <= MaxJumpUp; dy++)
                for (int dx = -MaxJumpDx; dx <= MaxJumpDx; dx++)
                {
                    if (dx == 0 && dy <= 0) continue;
                    if (dy == 0 && Mathf.Abs(dx) == 1) continue;
                    int tx = x + dx, ty = y + dy;
                    if (!Stand(tx, ty)) continue;
                    if (dy < 0 && Mathf.Abs(dx) < 2) continue; // une chute suffit
                    if (dy <= 0 && Mathf.Abs(dx) > MaxJumpDx) continue;
                    bool dbl = dy >= 3 || (Mathf.Abs(dx) >= 4 && dy >= 1) || (Mathf.Abs(dx) >= 5 && dy >= 0);
                    if (!JumpClear(x, y, tx, ty)) continue;
                    Add(list, tx, ty, dbl ? Move.DoubleJump : Move.Jump, 2f + Mathf.Abs(dx) * 0.9f + Mathf.Max(0, dy) * 1.2f + Mathf.Max(0, -dy) * 0.3f + (dbl ? 1.5f : 0f));
                }
            // escalade en wall-jump : mur collé, trop haut pour un saut, avec une case libre au sommet
            for (int s = -1; s <= 1; s += 2)
            {
                int wx = x + s;
                if (Free(wx, y)) continue; // pas de mur à côté
                int top = y;
                while (top < _h && !Free(wx, top)) top++;
                int dy = top - y;
                if (dy <= MaxJumpUp - 1 || dy > MaxClimb || !Stand(wx, top)) continue;
                bool ok = true;
                for (int k = y; k <= top + 1 && ok; k++)
                {
                    if (!Free(x, k) || (k > y && BlockUp(x, k))) ok = false;
                    else if (k > y && k < top && Plat(x, k)) ok = false; // une plateforme nous arrêterait en route
                }
                if (ok) Add(list, wx, top, Move.WallClimb, 6f + dy * 1.6f);
            }
            return list;
        }

        /// <summary>Couloir en L : montée dans la colonne de départ, traversée à l'apex, descente dans la colonne d'arrivée.</summary>
        static bool JumpClear(int x, int y, int tx, int ty)
        {
            int apex = Mathf.Max(y, ty) + 1;
            if (apex >= _h) return false;
            for (int k = y; k <= apex; k++) if (!Free(x, k) || (k > y && BlockUp(x, k))) return false;
            int step = tx > x ? 1 : -1;
            if (tx != x)
                for (int k = x; k != tx + step; k += step)
                {
                    if (!Free(k, apex)) return false;
                    // sous l'apex on doit pouvoir passer aussi (le corps fait presque une case)
                    if (k != x && k != tx && !Free(k, apex - 1) && apex - 1 > Mathf.Min(y, ty)) return false;
                }
            for (int k = apex; k > ty; k--)
            {
                if (!Free(tx, k)) return false;
                if (k - 1 > ty && Plat(tx, k - 1)) return false; // on atterrirait trop tôt
            }
            return true;
        }

        static void Add(List<Edge> list, int x, int y, Move kind, float cost)
        {
            int to = y * _w + x;
            for (int i = 0; i < list.Count; i++)
                if (list[i].to == to)
                {
                    if (list[i].cost <= cost) return;
                    list[i] = new Edge { to = to, kind = kind, cost = cost };
                    return;
                }
            list.Add(new Edge { to = to, kind = kind, cost = cost });
        }

        // ================================================================ Dangers

        static void ComputeDanger(ArenaMap arena)
        {
            foreach (var pl in Placeable.All)
            {
                if (pl == null || pl.Item == null) continue;
                Vector2 c = pl.Center;
                switch (pl.Item.id)
                {
                    case "spikes": Stamp(arena, c, 0.6f + 0.5f * pl.Scale, 10f); break;
                    case "keg": Stamp(arena, c, C.kegRadius, 5f); break;
                    case "puddle": Stamp(arena, c + pl.Up * 0.6f * pl.Scale, 0.7f, 1f); break;
                    case "saw":
                    {
                        // la lame parcourt la rangée du haut de la barre
                        Vector2 axis = pl.transform.rotation * Vector3.right;
                        Vector2 rail = c + pl.Up * Saw.BladeLocalY * pl.Scale;
                        float travel = C.sawTrackTravel * pl.Scale;
                        for (float t = -travel; t <= travel + 0.01f; t += 0.5f) Stamp(arena, rail + axis * t, 0.9f, 8f);
                        break;
                    }
                    case "pendulum":
                    {
                        var pen = pl as Pendulum;
                        if (pen == null) break;
                        double now = PlayerState.Now;
                        for (int k = 0; k < 24; k++) Stamp(arena, pen.BallPosition(now + k * 0.15), 0.9f, 7f);
                        break;
                    }
                    case "cannon":
                    {
                        Vector2 dir = pl.transform.rotation * Vector3.left;
                        Vector2 p = c + dir * 0.6f * pl.Scale;
                        for (int k = 0; k < 14; k++)
                        {
                            var cell = arena.WorldToCell(p + dir * k);
                            if (!arena.InBounds(cell) || _solid[Index(cell)]) break;
                            Stamp(arena, p + dir * k, 0.5f, 2.5f);
                        }
                        break;
                    }
                }
            }
        }

        static void Stamp(ArenaMap arena, Vector2 pos, float radius, float value)
        {
            var c0 = arena.WorldToCell(pos);
            int r = Mathf.CeilToInt(radius) + 1;
            for (int dx = -r; dx <= r; dx++)
                for (int dy = -r; dy <= r; dy++)
                {
                    var c = new Vector2Int(c0.x + dx, c0.y + dy);
                    if (!arena.InBounds(c)) continue;
                    // la case où se tiennent les pieds : on mesure au niveau du corps
                    float d = Vector2.Distance(arena.CellCenter(c), pos);
                    if (d > radius + 0.5f) continue;
                    int i = Index(c);
                    _danger[i] = Mathf.Max(_danger[i], value * (d <= radius ? 1f : 0.4f));
                }
        }

        // ================================================================ Requêtes

        /// <summary>Nœud debout le plus proche d'une position (en dessous de préférence : un joueur en l'air retombe).</summary>
        public static int NearestNode(Vector2 feet)
        {
            var arena = ArenaMap.Instance;
            if (arena == null || _standable == null) return -1;
            var c = arena.WorldToCell(feet + new Vector2(0, 0.25f));
            if (arena.InBounds(c))
            {
                if (_standable[Index(c)]) return Index(c);
                for (int k = c.y; k >= 0 && k > c.y - 8; k--)
                {
                    if (c.x < 0 || c.x >= _w) break;
                    int i = k * _w + c.x;
                    if (_solid[i]) break;
                    if (_standable[i]) return i;
                }
            }
            int best = -1;
            float bd = float.MaxValue;
            foreach (int i in _nodes)
            {
                var cc = CellOf(i);
                float d = (new Vector2(cc.x + 0.5f, cc.y) + arena.origin - feet).sqrMagnitude;
                if (cc.y > c.y + 1) d += 4f; // éviter de choisir une case au-dessus
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        /// <summary>Dijkstra depuis <paramref name="start"/> (mis en cache ~0,15 s).</summary>
        public static float[] DistancesFrom(int start, float dangerWeight, out int[] prev, out Move[] prevKind)
        {
            prev = null;
            prevKind = null;
            if (!Ready || start < 0) return null;
            int key = start * 4 + Mathf.Clamp(Mathf.RoundToInt(dangerWeight * 2f), 0, 3);
            if (_cache.TryGetValue(key, out var r) && Time.time - r.time < 0.15f)
            {
                prev = r.prev;
                prevKind = r.prevKind;
                return r.dist;
            }
            int n = _w * _h;
            var dist = new float[n];
            prev = new int[n];
            prevKind = new Move[n];
            for (int i = 0; i < n; i++) { dist[i] = float.PositiveInfinity; prev[i] = -1; }
            dist[start] = 0f;
            var heap = new MinHeap(256);
            heap.Push(start, 0f);
            while (heap.Count > 0)
            {
                heap.Pop(out int u, out float du);
                if (du > dist[u]) continue;
                var edges = _edges[u];
                if (edges == null) continue;
                for (int k = 0; k < edges.Count; k++)
                {
                    var e = edges[k];
                    float nd = du + e.cost + _danger[e.to] * dangerWeight + Penalty(u, e.to);
                    if (nd >= dist[e.to]) continue;
                    dist[e.to] = nd;
                    prev[e.to] = u;
                    prevKind[e.to] = e.kind;
                    heap.Push(e.to, nd);
                }
            }
            _cache[key] = new Result { start = start, time = Time.time, dist = dist, prev = prev, prevKind = prevKind };
            if (_cache.Count > 64) _cache.Clear();
            return dist;
        }

        public struct Step
        {
            public int node;
            public Move kind;
        }

        /// <summary>Chemin (nœud de départ exclu) reconstruit à partir d'un Dijkstra.</summary>
        public static List<Step> PathTo(int goal, int[] prev, Move[] prevKind)
        {
            var path = new List<Step>();
            if (prev == null || goal < 0) return path;
            int cur = goal, guard = 0;
            while (cur >= 0 && prev[cur] >= 0 && guard++ < 512)
            {
                path.Add(new Step { node = cur, kind = prevKind[cur] });
                cur = prev[cur];
            }
            path.Reverse();
            return path;
        }

        /// <summary>Tas binaire minimal (indices de nœuds triés par coût).</summary>
        class MinHeap
        {
            int[] _ids;
            float[] _keys;
            public int Count { get; private set; }

            public MinHeap(int cap) { _ids = new int[cap]; _keys = new float[cap]; }

            public void Push(int id, float key)
            {
                if (Count == _ids.Length)
                {
                    System.Array.Resize(ref _ids, Count * 2);
                    System.Array.Resize(ref _keys, Count * 2);
                }
                int i = Count++;
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (_keys[p] <= key) break;
                    _ids[i] = _ids[p];
                    _keys[i] = _keys[p];
                    i = p;
                }
                _ids[i] = id;
                _keys[i] = key;
            }

            public void Pop(out int id, out float key)
            {
                id = _ids[0];
                key = _keys[0];
                int lastId = _ids[--Count];
                float lastKey = _keys[Count];
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1;
                    if (l >= Count) break;
                    int r = l + 1;
                    int m = r < Count && _keys[r] < _keys[l] ? r : l;
                    if (_keys[m] >= lastKey) break;
                    _ids[i] = _ids[m];
                    _keys[i] = _keys[m];
                    i = m;
                }
                _ids[i] = lastId;
                _keys[i] = lastKey;
            }
        }
    }
}
