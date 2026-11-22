using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Phase d'édition façon Ultimate Chicken Horse : une caisse de N+1 objets, chacun en prend un
    /// (premier arrivé, premier servi), puis tout le monde pose son objet en même temps.
    /// </summary>
    public class BuildManager : NetworkBehaviour
    {
        public static BuildManager Instance { get; private set; }
        public const ulong Free = ulong.MaxValue;
        const float SlotSpacing = 2.4f;

        public NetworkList<int> CrateItems;
        public NetworkList<ulong> CrateTaker;
        /// <summary>Blocs du décor détruits par la bombe de démolition (index de cellule), réinitialisés au salon.</summary>
        public NetworkList<int> DestroyedCells;

        static GameConfig C => GameDatabase.Config;
        static GameDatabase Db => GameDatabase.I;

        // visuel local
        readonly List<SpriteRenderer> _slotIcons = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> _slotFrames = new List<SpriteRenderer>();
        readonly Dictionary<ulong, SpriteRenderer> _cursors = new Dictionary<ulong, SpriteRenderer>();
        readonly Dictionary<ulong, SpriteRenderer> _ghosts = new Dictionary<ulong, SpriteRenderer>();
        readonly Dictionary<ulong, SpriteRenderer> _ghostRanges = new Dictionary<ulong, SpriteRenderer>();
        SpriteRenderer _board;
        Vector2 _localCursor;
        /// <summary>Curseur d'édition du joueur local (suivi par la caméra sur les grandes cartes).</summary>
        public Vector2 LocalCursor => _localCursor;
        public bool LocalCursorActive => _cursorInit;
        int _localRot;
        bool _cursorInit;
        int _lastLocalItem = -1;

        void Awake()
        {
            CrateItems = new NetworkList<int>();
            CrateTaker = new NetworkList<ulong>();
            DestroyedCells = new NetworkList<int>();
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            DestroyedCells.OnListChanged += _ => ApplyDestroyedCells();
            if (DestroyedCells.Count > 0) ApplyDestroyedCells();
        }

        public override void OnNetworkDespawn()
        {
            if (Instance == this) Instance = null;
            ClearVisuals();
        }

        static GamePhase Phase => GameManager.Instance != null ? GameManager.Instance.Phase.Value : GamePhase.Lobby;

        // ================================================================ Serveur

        public void ServerBeginPick()
        {
            CrateItems.Clear();
            CrateTaker.Clear();
            var players = GameManager.Instance.Players.ToList();
            int n = Mathf.Clamp(players.Count + C.crateExtraItems, 2, 9);
            bool hasTrap = false;
            for (int i = 0; i < n; i++)
            {
                int item = RollItem();
                if (Db.Item(item).category == ItemCategory.Trap) hasTrap = true;
                CrateItems.Add(item);
                CrateTaker.Add(Free);
            }
            // au moins un piège dans chaque caisse : c'est là que les points se gagnent
            if (!hasTrap)
            {
                var traps = Enumerable.Range(0, Db.items.Length).Where(i => Db.items[i].category == ItemCategory.Trap).ToList();
                if (traps.Count > 0) CrateItems[Random.Range(0, n)] = traps[Random.Range(0, traps.Count)];
            }
            // cartes à salles : toujours de quoi ouvrir un mur
            var arena = ArenaMap.Instance;
            if (arena != null && arena.guaranteeDemolition)
            {
                int tool = System.Array.FindIndex(Db.items, it => it != null && it.isTool);
                bool hasTool = false;
                for (int i = 0; i < CrateItems.Count; i++) if (CrateItems[i] == tool) hasTool = true;
                if (tool >= 0 && !hasTool)
                {
                    var slots = Enumerable.Range(0, n).Where(i => Db.Item(CrateItems[i]).category != ItemCategory.Trap).ToList();
                    if (slots.Count == 0) slots = Enumerable.Range(0, n).ToList();
                    CrateItems[slots[Random.Range(0, slots.Count)]] = tool;
                }
            }
            foreach (var p in players)
            {
                p.HeldItem.Value = -1;
                p.HasPlaced.Value = false;
            }
            CrateOpenRpc();
        }

        int RollItem()
        {
            float total = Db.items.Sum(i => i.weight);
            float r = Random.value * total;
            for (int i = 0; i < Db.items.Length; i++)
            {
                r -= Db.items[i].weight;
                if (r <= 0) return i;
            }
            return Db.items.Length - 1;
        }

        public bool ServerAllPicked() => GameManager.Instance.Players.All(p => p.HeldItem.Value >= 0) || !CrateTaker.Contains(Free);

        /// <summary>Choix dans la caisse (validé serveur), commun aux humains et aux bots.</summary>
        public bool ServerPick(PlayerState p, int slot)
        {
            if (Phase != GamePhase.Pick || p == null || slot < 0 || slot >= CrateItems.Count || CrateTaker[slot] != Free || p.HeldItem.Value >= 0) return false;
            CrateTaker[slot] = p.PlayerId;
            p.HeldItem.Value = CrateItems[slot];
            PickFxRpc(slot, p.PlayerId);
            return true;
        }

        public void ServerFinishPick()
        {
            foreach (var p in GameManager.Instance.Players)
            {
                if (p.HeldItem.Value >= 0) continue;
                var free = new List<int>();
                for (int i = 0; i < CrateTaker.Count; i++) if (CrateTaker[i] == Free) free.Add(i);
                if (free.Count == 0) continue;
                int slot = free[Random.Range(0, free.Count)];
                CrateTaker[slot] = p.PlayerId;
                p.HeldItem.Value = CrateItems[slot];
            }
        }

        public bool ServerAllPlaced() => GameManager.Instance.Players.All(p => p.HeldItem.Value < 0 || p.HasPlaced.Value);

        public void ServerFinishPlace()
        {
            foreach (var p in GameManager.Instance.Players)
            {
                p.HeldItem.Value = -1;
                p.HasPlaced.Value = false;
            }
            CrateItems.Clear();
            CrateTaker.Clear();
        }

        public void ServerResetRoundState()
        {
            foreach (var pl in Placeable.All.ToList()) pl.ServerResetForRound();
        }

        void ApplyDestroyedCells()
        {
            var arena = ArenaMap.Instance;
            if (arena == null) return;
            var list = new List<int>();
            foreach (int i in DestroyedCells) list.Add(i);
            arena.ApplyDestroyed(list);
        }

        /// <summary>Zone carrée (côté <paramref name="size"/> cases) d'une bombe de démolition, centrée sur la case visée.</summary>
        public static RectInt DemolitionArea(Vector2 pos, int size)
        {
            var arena = ArenaMap.Instance;
            var c0 = arena != null ? arena.WorldToCell(pos) : Vector2Int.zero;
            int h = Mathf.Max(0, size - 1) / 2;
            return new RectInt(c0.x - h, c0.y - h, Mathf.Max(1, size), Mathf.Max(1, size));
        }

        /// <summary>Cellules de décor qui seraient détruites par une bombe de démolition (aperçu et serveur).</summary>
        public static List<Vector2Int> DemolitionCells(Vector2 pos, int size)
        {
            var res = new List<Vector2Int>();
            var arena = ArenaMap.Instance;
            if (arena == null) return res;
            var area = DemolitionArea(pos, size);
            for (int x = area.xMin; x < area.xMax; x++)
                for (int y = area.yMin; y < area.yMax; y++)
                {
                    var c = new Vector2Int(x, y);
                    if (arena.IsDestructible(c)) res.Add(c);
                }
            return res;
        }

        /// <summary>L'objet touche-t-il la zone de démolition (<paramref name="area"/> en tuiles) ?</summary>
        public static bool InDemolition(Placeable pl, RectInt area)
        {
            if (pl == null || pl.Item == null) return false;
            var fp = pl.Item.Footprint(pl.Rot.Value);
            if (pl.Item.overlay) fp = Vector2Int.one;
            var r = new RectInt(pl.CellX.Value, pl.CellY.Value, fp.x, fp.y);
            return r.Overlaps(BuildGrid.TilesToCells(area));
        }

        public void ServerClearAll()
        {
            if (DestroyedCells.Count > 0) DestroyedCells.Clear();
            foreach (var pl in Placeable.All.ToList())
                if (pl != null && pl.IsSpawned) pl.NetworkObject.Despawn(true);
        }

        public void ServerOnPlayerLeft(ulong clientId) { }

        /// <summary>Objets prévus par la carte (potions dans les salles fermées...), posés au lancement de la partie.</summary>
        public void ServerSpawnLayoutItems()
        {
            var arena = ArenaMap.Instance;
            if (arena == null) return;
            foreach (var (kind, cell) in arena.ItemSpawns)
            {
                string id = kind == 'H' ? "potion_heal" : kind == 'V' ? "coin" : null;
                int index = System.Array.FindIndex(Db.items, it => it != null && it.id == id);
                if (index < 0) continue;
                var item = Db.items[index];
                // en bas de la tuile prévue par la carte, le plus au centre possible
                var fp = item.Footprint(0);
                var sub = BuildGrid.FromTile(cell) + new Vector2Int(Mathf.Max(0, (BuildGrid.Sub - fp.x) / 2), 0);
                Vector2 center = BuildGrid.FootprintCenter(sub, fp);
                var go = Instantiate(item.prefab, center, Quaternion.identity);
                var pl = go.GetComponent<Placeable>();
                pl.ItemIndex.Value = index;
                pl.CellX.Value = sub.x;
                pl.CellY.Value = sub.y;
                pl.ApplyRotation();
                go.GetComponent<NetworkObject>().Spawn(true);
            }
        }

        /// <summary>Détruit les objets posés dans la zone (tuiles) ; ajoute les cases de pose qu'ils occupaient à <paramref name="gone"/>.</summary>
        public void ServerDestroyInArea(RectInt area, HashSet<Vector2Int> gone = null)
        {
            foreach (var pl in Placeable.All.ToList())
            {
                if (pl == null || !pl.IsSpawned) continue;
                if (InDemolition(pl, area)) ServerRemove(pl, gone);
            }
        }

        void ServerRemove(Placeable pl, HashSet<Vector2Int> gone)
        {
            if (gone != null && pl.Item != null)
            {
                var fp = pl.Item.overlay ? Vector2Int.zero : pl.Item.Footprint(pl.Rot.Value); // le miel ne porte rien
                for (int x = 0; x < fp.x; x++)
                    for (int y = 0; y < fp.y; y++)
                        gone.Add(new Vector2Int(pl.CellX.Value + x, pl.CellY.Value + y));
            }
            DestroyFxRpc(pl.Center);
            pl.NetworkObject.Despawn(true);
        }

        /// <summary>
        /// Côté où un objet est « collé » (pics, ressort : contre leur dos ; flaque, tonneau, potions, porte : posés au sol ;
        /// pendule : accroché au plafond). Null : l'objet tient tout seul (caisse, planche, canon...).
        /// </summary>
        static Vector2Int? SupportDirection(Placeable pl)
        {
            var item = pl.Item;
            if (item == null) return null;
            switch (item.id)
            {
                case "spikes":
                {
                    Vector2 up = ItemData.Up(pl.Rot.Value);
                    return new Vector2Int(-Mathf.RoundToInt(up.x), -Mathf.RoundToInt(up.y));
                }
                case "puddle":
                    return Vector2Int.zero; // le miel est DANS le bloc qui le porte
                case "keg":
                case "potion_heal":
                case "coin":
                case "door":
                    return Vector2Int.down;
                default:
                    return null;
            }
        }

        /// <summary>Les objets collés à un bloc ou à un objet qui vient de disparaître tombent avec (en chaîne).</summary>
        void ServerDestroyDetached(HashSet<Vector2Int> gone)
        {
            bool changed = true;
            int guard = 0;
            while (changed && guard++ < 16)
            {
                changed = false;
                foreach (var pl in Placeable.All.ToList())
                {
                    if (pl == null || !pl.IsSpawned) continue;
                    var dir = SupportDirection(pl);
                    if (dir == null) continue;
                    var fp = pl.Item.Footprint(pl.Rot.Value);
                    var c0 = new Vector2Int(pl.CellX.Value, pl.CellY.Value);
                    bool detached = false;
                    for (int x = 0; x < fp.x && !detached; x++)
                        for (int y = 0; y < fp.y && !detached; y++)
                        {
                            var support = new Vector2Int(c0.x + x, c0.y + y) + dir.Value;
                            bool inside = dir.Value != Vector2Int.zero && support.x >= c0.x && support.x < c0.x + fp.x && support.y >= c0.y && support.y < c0.y + fp.y;
                            if (!inside && gone.Contains(support)) detached = true;
                        }
                    if (!detached) continue;
                    ServerRemove(pl, gone);
                    changed = true;
                }
            }
        }

        [Rpc(SendTo.Server)]
        public void PickRpc(int slot, RpcParams rpcParams = default)
        {
            if (PlayerState.TryGetControlled(rpcParams.Receive.SenderClientId, rpcParams.Receive.SenderClientId, out var p)) ServerPick(p, slot);
        }

        [Rpc(SendTo.Server)]
        public void PlaceRpc(int cellX, int cellY, byte rot, Vector2 cursor, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (PlayerState.TryGetControlled(sender, sender, out var p) && !ServerPlace(p, cellX, cellY, rot, cursor))
                DeniedRpc(RpcTarget.Single(sender, RpcTargetUse.Temp));
        }

        /// <summary>Pose (validée serveur), commune aux humains et aux bots. Faux si l'emplacement est refusé.</summary>
        public bool ServerPlace(PlayerState p, int cellX, int cellY, byte rot, Vector2 cursor)
        {
            if (Phase != GamePhase.Place || p == null || p.HasPlaced.Value) return true;
            ulong sender = p.PlayerId;
            var item = Db.Item(p.HeldItem.Value);
            if (item == null) return true;
            var cell = new Vector2Int(cellX, cellY);

            if (item.isTool)
            {
                // bombe de démolition : objets posés ET blocs du décor (sauf la coque)
                var gone = new HashSet<Vector2Int>();
                var area = DemolitionArea(cursor, item.size.x);
                ServerDestroyInArea(area, gone);
                var arena = ArenaMap.Instance;
                foreach (var c in DemolitionCells(cursor, item.size.x))
                {
                    int idx = arena.CellIndex(c);
                    if (!DestroyedCells.Contains(idx)) DestroyedCells.Add(idx);
                    // la tuile détruite = toutes ses cases de pose
                    var s0 = BuildGrid.FromTile(c);
                    for (int x = 0; x < BuildGrid.Sub; x++)
                        for (int y = 0; y < BuildGrid.Sub; y++)
                            gone.Add(s0 + new Vector2Int(x, y));
                    RubbleFxRpc(arena.CellCenter(c));
                }
                // pics, flaques, tonneaux... collés à ce qui vient de sauter
                ServerDestroyDetached(gone);
                ToolFxRpc(arena.CellCenter(arena.WorldToCell(cursor)), item.size.x);
                p.HasPlaced.Value = true;
                return true;
            }
            if (!CanPlace(item, cell, rot)) return false;
            var fp = item.Footprint(rot);
            Vector2 center = BuildGrid.FootprintCenter(cell, fp);
            var go = Instantiate(item.prefab, center, Quaternion.identity);
            var pl = go.GetComponent<Placeable>();
            pl.ItemIndex.Value = p.HeldItem.Value;
            pl.Owner.Value = sender;
            pl.CellX.Value = cellX;
            pl.CellY.Value = cellY;
            pl.Rot.Value = rot;
            pl.ApplyRotation();
            go.GetComponent<NetworkObject>().Spawn(true);
            if (pl is Door door) Door.ServerPair(door);
            p.HasPlaced.Value = true;
            p.Stats.placed++;
            return true;
        }

        // ================================================================ Règles de placement (tous les pairs)

        public static bool CanPlace(ItemData item, Vector2Int cell, int rot)
        {
            var arena = ArenaMap.Instance;
            if (arena == null || item == null) return false;
            if (item.isTool) return true;
            Vector2 up = ItemData.Up(rot);
            var upI = new Vector2Int(Mathf.RoundToInt(up.x), Mathf.RoundToInt(up.y));

            // miel : se pose DANS un bloc, sur une de ses faces, qui doit donner sur une case libre
            if (item.overlay)
            {
                if (!IsSurface(cell, upI) || !BuildGrid.InBounds(cell + upI) || IsSurface(cell + upI)) return false;
                foreach (var pl in Placeable.All)
                    if (pl != null && pl.Item == item && pl.Cell == cell && pl.Rot.Value == rot) return false;
                return true;
            }

            var fp = item.Footprint(rot);
            for (int x = 0; x < fp.x; x++)
                for (int y = 0; y < fp.y; y++)
                {
                    var c = new Vector2Int(cell.x + x, cell.y + y);
                    if (!BuildGrid.IsBuildable(c) || Placeable.Occupies(c)) return false;
                }

            switch (item.id)
            {
                case "spikes":
                    // seulement contre une surface (sol, mur, plafond, bloc posé, plateforme mobile)
                    return IsSurface(cell - upI, upI);
                case "pendulum":
                    return PendulumArcFree(arena, BuildGrid.FootprintCenter(cell, fp), item.scale);
            }
            return true;
        }

        /// <summary>
        /// Case de pose pleine sur laquelle on peut coller quelque chose : décor, bloc ou plateforme posés (mobile comprise).
        /// <paramref name="face"/> : côté où l'objet se colle (haut = posé dessus). Une plateforme traversable du décor
        /// n'est une surface que par le dessus de sa planche (rangée haute de la tuile) ; zéro = n'importe quel côté.
        /// </summary>
        public static bool IsSurface(Vector2Int c, Vector2Int face = default)
        {
            var arena = ArenaMap.Instance;
            if (arena == null || !BuildGrid.InBounds(c)) return false;
            var tile = BuildGrid.Tile(c);
            if (arena.IsSolid(tile)) return true;
            if (arena.IsOneWay(tile))
                return face == Vector2Int.zero || (face == Vector2Int.up && BuildGrid.RowInTile(c) == BuildGrid.Sub - 1);
            foreach (var pl in Placeable.All)
            {
                if (pl == null || pl.Item == null || pl.Item.overlay || !pl.Item.isSurface) continue;
                var fp = pl.Item.Footprint(pl.Rot.Value);
                var o = pl.Cell;
                if (c.x >= o.x && c.x < o.x + fp.x && c.y >= o.y && c.y < o.y + fp.y) return true;
            }
            return false;
        }

        /// <summary>Le boulet du pendule doit pouvoir se balancer sans toucher le décor ni un point d'apparition.</summary>
        public static bool PendulumArcFree(ArenaMap arena, Vector2 center, float scale)
        {
            Vector2 anchor = Pendulum.AnchorOf(center, scale);
            float len = Pendulum.LengthFor(scale);
            for (float a = -C.pendulumAngle; a <= C.pendulumAngle + 0.01f; a += 5f)
            {
                Vector2 p = anchor + (Vector2)(Quaternion.Euler(0, 0, a) * Vector2.down) * len;
                var cell = arena.WorldToCell(p);
                if (!arena.InBounds(cell) || arena.IsSolid(cell) || arena.IsOneWay(cell)) return false;
                if (Physics2D.OverlapCircle(p, Pendulum.BallRadius * scale * 0.8f, Layers.SolidMask) != null) return false;
                foreach (var sc in arena.SpawnCells)
                    if (Vector2.Distance(arena.CellCenter(sc), p) < 1.3f) return false;
            }
            return true;
        }

        /// <summary>Cellule d'ancrage (bas-gauche) pour que l'objet soit centré sur le curseur.</summary>
        public static Vector2Int AnchorFor(ItemData item, Vector2 cursor, int rot)
        {
            var fp = item != null ? item.Footprint(rot) : Vector2Int.one;
            Vector2 local = (cursor - ArenaMap.Instance.origin) / BuildGrid.Size - new Vector2(fp.x, fp.y) * 0.5f;
            return new Vector2Int(Mathf.RoundToInt(local.x), Mathf.RoundToInt(local.y));
        }

        public Vector2 SlotPosition(int i)
        {
            var arena = ArenaMap.Instance;
            int n = CrateItems.Count;
            float x0 = -(n - 1) * SlotSpacing * 0.5f;
            return arena.Center + new Vector2(x0 + i * SlotSpacing, 0.6f);
        }

        // ================================================================ Entrées locales + visuel

        void Update()
        {
            if (!IsSpawned) return;
            var phase = Phase;
            bool build = phase == GamePhase.Pick || phase == GamePhase.Place;
            if (!build)
            {
                if (_board != null) ClearVisuals();
                _cursorInit = false;
                return;
            }
            var local = PlayerState.Local;
            if (local != null && local.Controller.Input != null && !PlayerController.UiBlocksInput) HandleLocalInput(local, phase);
            DrawBoard(phase);
            _dotIndex = 0;
            DrawCursorsAndGhosts(phase);
            if (phase == GamePhase.Place)
                foreach (var pl in Placeable.All)
                    if (pl != null && pl.Item != null) DrawPreview(pl.Item, pl.Center, pl.Rot.Value, 0.22f);
            for (int i = _dotIndex; i < _dots.Count; i++) if (_dots[i] && _dots[i].enabled) _dots[i].enabled = false;
        }

        void HandleLocalInput(PlayerState local, GamePhase phase)
        {
            var input = local.Controller.Input;
            var arena = ArenaMap.Instance;
            if (!_cursorInit)
            {
                _cursorInit = true;
                _localCursor = arena.Center + new Vector2((local.Slot.Value % 2 == 0 ? -1 : 1) * 3f, -2f);
            }
            if (input.MouseActive) _localCursor = input.MouseWorld(CameraRig.Cam);
            else _localCursor += input.Move.ReadValue<Vector2>() * C.cursorSpeed * Time.unscaledDeltaTime;
            Vector2 min = arena.origin + Vector2.one * 0.5f, max = arena.origin + arena.Size - Vector2.one * 0.5f;
            _localCursor = new Vector2(Mathf.Clamp(_localCursor.x, min.x, max.x), Mathf.Clamp(_localCursor.y, min.y, max.y));
            if ((local.Cursor.Value - _localCursor).sqrMagnitude > 0.0004f) local.Cursor.Value = _localCursor;

            var item = Db.Item(local.HeldItem.Value);
            if (local.HeldItem.Value != _lastLocalItem)
            {
                // nouvel objet : rotation remise à zéro
                _lastLocalItem = local.HeldItem.Value;
                _localRot = 0;
                local.CursorRot.Value = 0;
            }
            if (phase == GamePhase.Place && item != null && input.Rotate.WasPressedThisFrame() && item.rotation != RotationMode.None)
            {
                _localRot = (_localRot + 1) % item.RotationCount;
                local.CursorRot.Value = (byte)_localRot;
                AudioFx.Play(Db.sfx.uiHover, 0.8f);
            }

            if (!input.Confirm.WasPressedThisFrame()) return;
            if (phase == GamePhase.Pick && local.HeldItem.Value < 0)
            {
                int slot = HoveredSlot(_localCursor);
                if (slot >= 0 && CrateTaker[slot] == Free) PickRpc(slot);
                else AudioFx.Play(Db.sfx.denied, 0.5f);
            }
            else if (phase == GamePhase.Place && item != null && !local.HasPlaced.Value)
            {
                var cell = AnchorFor(item, _localCursor, _localRot);
                if (CanPlace(item, cell, _localRot)) PlaceRpc(cell.x, cell.y, (byte)_localRot, _localCursor);
                else { AudioFx.Play(Db.sfx.denied, 0.7f); CameraRig.Shake(0.1f); }
            }
        }

        int HoveredSlot(Vector2 cursor)
        {
            for (int i = 0; i < CrateItems.Count; i++)
                if (Vector2.Distance(cursor, SlotPosition(i)) < 1.05f) return i;
            return -1;
        }

        SpriteRenderer MakeSprite(string name, Sprite sprite, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            return sr;
        }

        void DrawBoard(GamePhase phase)
        {
            var arena = ArenaMap.Instance;
            int n = CrateItems.Count;
            bool show = phase == GamePhase.Pick && n > 0;
            if (_board == null)
            {
                _board = MakeSprite("crate-board", Db.white, 200);
            }
            _board.enabled = show;
            if (show)
            {
                _board.transform.position = arena.Center + new Vector2(0, 0.6f);
                _board.transform.localScale = new Vector3(n * SlotSpacing + 1.2f, 3.6f, 1) * 8f; // sprite blanc de 8 px
                _board.color = new Color(0.06f, 0.05f, 0.09f, 0.88f);
                HudUI.WorldLabel("crate-title", arena.Center + new Vector2(0, 2.7f), "CHOISIS UN OBJET", Color.white, 1.3f);
            }
            while (_slotIcons.Count < n)
            {
                _slotFrames.Add(MakeSprite("slot-frame", Db.panelOutline, 201));
                _slotIcons.Add(MakeSprite("slot-icon", null, 202));
            }
            int hovered = PlayerState.Local != null ? HoveredSlot(_localCursor) : -1;
            for (int i = 0; i < _slotIcons.Count; i++)
            {
                bool on = show && i < n;
                _slotIcons[i].enabled = on;
                _slotFrames[i].enabled = on;
                if (!on) continue;
                var item = Db.Item(CrateItems[i]);
                Vector2 pos = SlotPosition(i);
                ulong taker = CrateTaker[i];
                bool taken = taker != Free;
                float pop = (!taken && i == hovered) ? 1.15f + 0.05f * Mathf.Sin(Time.time * 10f) : 1f;
                var icon = _slotIcons[i];
                icon.sprite = item.icon;
                icon.transform.position = pos + Vector2.up * (taken ? 0f : 0.08f * Mathf.Sin(Time.time * 3f + i));
                float fit = item.icon != null ? 1.5f / Mathf.Max(item.icon.bounds.size.x, item.icon.bounds.size.y) : 1f;
                icon.transform.localScale = Vector3.one * Mathf.Min(fit, 1.6f) * pop;
                icon.color = taken ? new Color(1, 1, 1, 0.3f) : Color.white;
                var frame = _slotFrames[i];
                frame.transform.position = pos;
                frame.transform.localScale = Vector3.one * (2f / 0.375f) * pop; // sprite 24 px = 0,375 u
                Color fc = CategoryColor(item.category);
                if (taken && PlayerState.ById.TryGetValue(taker, out var tp)) fc = tp.Color;
                frame.color = fc;
                HudUI.WorldLabel(("slot", i), pos + Vector2.down * 1.25f, taken && PlayerState.ById.TryGetValue(taker, out var t2) ? t2.Name : item.displayName, taken ? fc : Color.white, 0.75f);
                if (i == hovered && !taken) HudUI.WorldLabel("slot-desc", arena.Center + new Vector2(0, -1.75f), item.description, new Color(1f, 0.9f, 0.7f), 0.7f);
            }
        }

        public static Color CategoryColor(ItemCategory c)
        {
            switch (c)
            {
                case ItemCategory.Trap: return new Color(1f, 0.4f, 0.35f);
                case ItemCategory.Bonus: return new Color(0.45f, 0.9f, 0.5f);
                case ItemCategory.Tool: return new Color(1f, 0.8f, 0.3f);
                default: return new Color(0.75f, 0.65f, 0.55f);
            }
        }

        void DrawCursorsAndGhosts(GamePhase phase)
        {
            var seen = new HashSet<ulong>();
            foreach (var p in PlayerState.ById.Values)
            {
                if (p == null || !p.IsSpawned) continue;
                ulong id = p.PlayerId;
                seen.Add(id);
                bool isLocal = p.IsMe;
                Vector2 target = isLocal ? _localCursor : p.Cursor.Value;

                if (!_cursors.TryGetValue(id, out var cur) || cur == null)
                {
                    cur = MakeSprite("cursor", Db.cursor, 260);
                    cur.transform.position = target;
                    _cursors[id] = cur;
                }
                bool done = phase == GamePhase.Place && (p.HasPlaced.Value || p.HeldItem.Value < 0);
                cur.enabled = !done && !(phase == GamePhase.Pick && p.HeldItem.Value >= 0 && !isLocal);
                cur.color = p.Color;
                cur.sortingOrder = isLocal ? 270 : 260;
                Vector3 pos = isLocal ? (Vector3)target : Vector3.Lerp(cur.transform.position, target, 1f - Mathf.Exp(-18f * Time.deltaTime));
                cur.transform.position = pos;
                cur.transform.localScale = Vector3.one * (isLocal ? 1.15f : 1f);
                if (cur.enabled) HudUI.WorldLabel(("cur", id), (Vector2)pos + new Vector2(0.45f, -0.55f), p.Name, p.Color, 0.6f);

                // fantôme de l'objet tenu
                if (!_ghosts.TryGetValue(id, out var ghost) || ghost == null)
                {
                    ghost = MakeSprite("ghost", null, 150);
                    _ghosts[id] = ghost;
                    _ghostRanges[id] = MakeSprite("ghost-range", Db.ring, 149);
                }
                var range = _ghostRanges[id];
                var item = Db.Item(p.HeldItem.Value);
                bool showGhost = phase == GamePhase.Place && item != null && !p.HasPlaced.Value;
                ghost.enabled = showGhost;
                range.enabled = false; // la zone de démolition est dessinée case par case (DrawPreview)
                if (!showGhost) continue;
                int rot = isLocal ? _localRot : p.CursorRot.Value;
                var cell = AnchorFor(item, (Vector2)pos, rot);
                var fp = item.Footprint(rot);
                Vector2 center = item.isTool ? ArenaMap.Instance.CellCenter(ArenaMap.Instance.WorldToCell(pos)) : BuildGrid.FootprintCenter(cell, fp);
                bool ok = CanPlace(item, cell, rot);
                ghost.sprite = item.icon;
                ghost.transform.position = center;
                ghost.transform.localScale = Vector3.one * (item.isTool ? 1f : item.scale);
                ghost.transform.rotation = item.RotatesTransform ? Quaternion.Euler(0, 0, item.Angle(rot)) : Quaternion.identity;
                ghost.flipX = false;
                ghost.flipY = Placeable.UpsideDownFix(item, rot);
                if (item.rotation == RotationMode.Four && !item.rotateVisual)
                    HudUI.WorldLabel(("axis", id), center + Vector2.up * (0.3f + 0.5f * item.scale), (rot & 1) == 0 ? "<  >" : "^  v", p.Color, 0.8f);
                float a = isLocal ? 0.75f : 0.4f;
                ghost.color = ok ? new Color(1f, 1f, 1f, a) : new Color(1f, 0.3f, 0.3f, a * 0.8f);
                DrawPreview(item, center, rot, isLocal ? 0.9f : 0.4f);
                if (range.enabled)
                {
                    range.transform.position = center;
                    range.transform.localScale = Vector3.one * C.firecrackerRadius * 2f; // anneau 64 px = 1 u
                    range.color = new Color(1f, 0.8f, 0.3f, 0.6f);
                }
            }
            foreach (var id in _cursors.Keys.ToList())
            {
                if (seen.Contains(id)) continue;
                if (_cursors[id]) Destroy(_cursors[id].gameObject);
                if (_ghosts.TryGetValue(id, out var g) && g) Destroy(g.gameObject);
                if (_ghostRanges.TryGetValue(id, out var r) && r) Destroy(r.gameObject);
                _cursors.Remove(id);
                _ghosts.Remove(id);
                _ghostRanges.Remove(id);
            }
        }

        void ClearVisuals()
        {
            if (_board) Destroy(_board.gameObject);
            _board = null;
            foreach (var s in _slotIcons) if (s) Destroy(s.gameObject);
            foreach (var s in _slotFrames) if (s) Destroy(s.gameObject);
            foreach (var s in _cursors.Values) if (s) Destroy(s.gameObject);
            foreach (var s in _ghosts.Values) if (s) Destroy(s.gameObject);
            foreach (var s in _ghostRanges.Values) if (s) Destroy(s.gameObject);
            _slotIcons.Clear(); _slotFrames.Clear(); _cursors.Clear(); _ghosts.Clear(); _ghostRanges.Clear();
            foreach (var d in _dots) if (d) Destroy(d.gameObject);
            _dots.Clear();
        }

        // ================================================================ Aperçus des trajectoires (construction)

        readonly List<SpriteRenderer> _dots = new List<SpriteRenderer>();
        int _dotIndex;

        void Dot(Vector2 p, Color c, float scale = 1f, Sprite sprite = null, float angle = 0f)
        {
            if (_dotIndex >= _dots.Count) _dots.Add(MakeSprite("preview", Db.dot, 148));
            var d = _dots[_dotIndex++];
            d.enabled = true;
            d.sprite = sprite != null ? sprite : Db.dot;
            d.transform.position = p;
            d.transform.rotation = Quaternion.Euler(0, 0, angle);
            d.transform.localScale = Vector3.one * scale;
            d.color = c;
        }

        /// <summary>Pointillés le long d'une polyligne, espacés régulièrement.</summary>
        void Path(List<Vector2> pts, Color c, float spacing = 0.3f, float scale = 0.9f)
        {
            if (pts.Count == 0) return;
            float carry = 0f;
            Dot(pts[0], c, scale);
            for (int i = 1; i < pts.Count; i++)
            {
                Vector2 a = pts[i - 1], b = pts[i];
                float len = Vector2.Distance(a, b);
                float t = spacing - carry;
                while (t <= len) { Dot(Vector2.Lerp(a, b, t / len), c, scale); t += spacing; }
                carry = len - (t - spacing);
            }
        }

        /// <summary>Simulation balistique jusqu'au premier mur.</summary>
        static List<Vector2> Ballistic(Vector2 p, Vector2 v, System.Func<Vector2, Vector2> gravity, float maxTime = 2.2f)
        {
            var pts = new List<Vector2> { p };
            const float dt = 0.02f;
            for (float t = 0; t < maxTime; t += dt)
            {
                v += gravity(v) * dt;
                Vector2 n = p + v * dt;
                var hit = Physics2D.Linecast(p, n, Layers.WallMask);
                if (hit.collider != null) { pts.Add(hit.point); break; }
                p = n;
                pts.Add(p);
            }
            return pts;
        }

        static List<Vector2> Ray(Vector2 from, Vector2 dir, float max)
        {
            var hit = Physics2D.Raycast(from, dir, max, Layers.WallMask);
            return new List<Vector2> { from, hit.collider != null ? hit.point : from + dir * max };
        }

        /// <summary>Montre où l'objet agira : boulet du canon, course de la scie, arc du pendule, souffle, saut du ressort...</summary>
        void DrawPreview(ItemData item, Vector2 center, int rot, float alpha)
        {
            if (item == null) return;
            Quaternion q = Quaternion.Euler(0, 0, item.Angle(rot));
            Vector2 up = ItemData.Up(rot);
            Color trap = new Color(1f, 0.45f, 0.35f, alpha), info = new Color(0.55f, 0.85f, 1f, alpha);
            switch (item.id)
            {
                case "cannon":
                {
                    // même simulation que le boulet réel : vent des ventilateurs, aspiration et recrachat des baleines
                    Vector2 dir = q * Vector3.left;
                    var paths = CannonBall.Simulate(center + dir * 0.6f * item.scale, dir * C.cannonBallSpeed);
                    for (int i = 0; i < paths.Count; i++) Path(paths[i], trap, 0.35f, i == 0 ? 0.9f : 0.75f);
                    break;
                }
                case "spikes":
                {
                    // flèche sous les pics : la surface contre laquelle ils se collent
                    Dot(center - up * 0.62f * item.scale, new Color(1f, 0.9f, 0.4f, alpha), Mathf.Max(0.7f, item.scale), Db.fx.arrow, item.Angle(rot));
                    break;
                }
                case "puddle":
                {
                    // face du bloc couverte de miel
                    Dot(center + up * (0.5f * item.scale + 0.2f), new Color(1f, 0.75f, 0.2f, alpha), Mathf.Max(0.7f, item.scale), Db.fx.arrow, item.Angle(rot) + 180f);
                    break;
                }
                case "pendulum":
                {
                    var pts = new List<Vector2>();
                    Vector2 anchor = Pendulum.AnchorOf(center, item.scale);
                    float len = Pendulum.LengthFor(item.scale);
                    for (float a = -C.pendulumAngle; a <= C.pendulumAngle + 0.01f; a += 4f)
                        pts.Add(anchor + (Vector2)(Quaternion.Euler(0, 0, a) * Vector2.down) * len);
                    Path(pts, trap, 0.3f);
                    break;
                }
                case "fan":
                {
                    Vector2 origin = center + up * 0.3f * item.scale;
                    Vector2 side = new Vector2(up.y, -up.x);
                    for (int s = -2; s <= 2; s++)
                        Path(Ray(origin + side * 0.2f * item.scale * s, up, C.fanRange), info, 0.45f, 0.8f);
                    break;
                }
                case "spring":
                {
                    Vector2 v = up * C.springSpeed;
                    if (Mathf.Abs(up.x) > 0.5f) v += Vector2.up * C.springSpeed * 0.35f;
                    Path(Ballistic(center + up * 0.3f * item.scale, v, vel => Vector2.down * (vel.y > 0 ? C.gravity : C.gravity * C.fallGravityMult)), info, 0.35f);
                    break;
                }
                case "whale":
                {
                    Vector2 dir = q * Vector3.left;
                    Vector2 mouth = center + dir * 0.35f - (Vector2)(q * Vector3.up) * (Placeable.UpsideDownFix(item, rot) ? -0.15f : 0.15f);
                    Vector2 g = Physics2D.gravity * C.bombGravityScale;
                    Path(Ballistic(mouth + dir * 0.5f, dir * C.whaleSpitSpeed + Vector2.up * 2f, _ => g), info, 0.35f);
                    // zone d'aspiration
                    var ring = new List<Vector2>();
                    for (int a = 0; a <= 360; a += 10) ring.Add(mouth + new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)) * C.whaleSuckRadius);
                    Path(ring, new Color(0.5f, 0.95f, 0.7f, alpha * 0.6f), 0.4f, 0.55f);
                    break;
                }
                case "door":
                {
                    // lien vers la porte partenaire (posée) ou vers celle qui l'attend (fantôme)
                    Door target = null;
                    bool placed = false;
                    foreach (var d in Door.AllDoors)
                        if (d != null && Vector2.Distance(d.Center, center) < 0.1f) { target = d.PartnerDoor; placed = true; break; }
                    if (!placed)
                        foreach (var d in Door.AllDoors)
                            if (d != null && d.Partner.Value == 0) { target = d; break; }
                    if (target != null) Path(new List<Vector2> { center, target.Center }, info, 0.45f, 0.7f);
                    break;
                }
                case "platform":
                {
                    Vector2 axis = (rot & 1) == 0 ? Vector2.right : Vector2.up;
                    float sign = rot >= 2 ? -1f : 1f;
                    Path(new List<Vector2> { center - axis * C.platformTravel * sign, center + axis * C.platformTravel * sign }, info, 0.3f, 0.8f);
                    break;
                }
                case "keg":
                {
                    var pts = new List<Vector2>();
                    for (int i = 0; i <= 28; i++) pts.Add(center + (Vector2)(Quaternion.Euler(0, 0, i * 360f / 28f) * Vector2.right) * C.kegRadius);
                    Path(pts, trap, 0.4f, 0.7f);
                    break;
                }
                case "demo1":
                case "demo3":
                case "demo5":
                {
                    var arena = ArenaMap.Instance;
                    var area = DemolitionArea(center, item.size.x);
                    // la zone entière, puis en plus fort ce qui sera vraiment détruit
                    for (int x = area.xMin; x < area.xMax; x++)
                        for (int y = area.yMin; y < area.yMax; y++)
                            Dot(arena.CellCenter(new Vector2Int(x, y)), new Color(1f, 0.6f, 0.3f, alpha * 0.18f), 8f, Db.white);
                    foreach (var c in DemolitionCells(center, item.size.x))
                        Dot(arena.CellCenter(c), new Color(1f, 0.3f, 0.2f, alpha * 0.45f), 8f, Db.white); // sprite blanc 8 px = 1 case
                    foreach (var pl in Placeable.All)
                        if (InDemolition(pl, area))
                            Dot(pl.Center, new Color(1f, 0.3f, 0.2f, alpha * 0.45f), 8f, Db.white);
                    break;
                }
            }
        }

        // ================================================================ Effets

        [Rpc(SendTo.ClientsAndHost)]
        void CrateOpenRpc()
        {
            HudUI.Banner("CONSTRUCTION", new Color(1f, 0.8f, 0.35f), 1.3f, 1f);
            AudioFx.Play(Db.sfx.whoosh, 0.8f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void PickFxRpc(int slot, ulong who)
        {
            Vector2 pos = SlotPosition(slot);
            AudioFx.Play(Db.sfx.pick, PlayerState.Local != null && PlayerState.Local.PlayerId == who ? 1f : 0.5f);
            Color c = PlayerState.ById.TryGetValue(who, out var p) ? p.Color : Color.white;
            Fx.Burst(pos, c, 12, 5f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void DestroyFxRpc(Vector2 pos)
        {
            Fx.Burst(pos, new Color(0.6f, 0.4f, 0.3f), 14, 7f, 0.12f, 0.9f);
            Fx.Play(Db.fx.landDust, pos, 1.3f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void RubbleFxRpc(Vector2 pos)
        {
            Fx.Burst(pos, new Color(0.75f, 0.42f, 0.3f), 14, 7f, 0.14f, 0.9f);
            Fx.Burst(pos, new Color(0.2f, 0.2f, 0.27f), 6, 5f, 0.1f, 0.7f);
            Fx.Play(Db.fx.landDust, pos, 1.6f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ToolFxRpc(Vector2 pos, int size)
        {
            Fx.Play(Db.fx.explosion, pos, 0.7f + 0.25f * size, false, 60);
            AudioFx.Play(Db.sfx.keg, 0.9f);
            CameraRig.Shake(0.25f + 0.08f * size);
            Prop.Blast(pos, size + 1f, 12f);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void DeniedRpc(RpcParams rpcParams = default)
        {
            AudioFx.Play(Db.sfx.denied, 0.8f);
            HudUI.Feed("Emplacement occupé !", new Color(1f, 0.5f, 0.4f));
        }
    }
}
