using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Build phase, Ultimate Chicken Horse style: a crate of N+1 items, everyone takes one (first come, first
    /// served), then everyone places his item at the same time. Server side here; where an item may go is in
    /// <see cref="PlacementRules"/>; the crate, cursors, ghosts and previews on each screen are in <see cref="BuildView"/>.
    /// </summary>
    public class BuildManager : NetworkBehaviour
    {
        public static BuildManager Instance { get; private set; }
        public const ulong Free = ulong.MaxValue;
        public const float SlotSpacing = 2.4f;

        public NetworkList<int> CrateItems;
        public NetworkList<ulong> CrateTaker;
        /// <summary>Scenery tiles destroyed by demolition bombs (cell index), reset in the lobby.</summary>
        public NetworkList<int> DestroyedCells;

        static GameConfig C => GameDatabase.Config;
        static GameDatabase Db => GameDatabase.I;

        BuildView _view;

        /// <summary>The build cursors of the players of this screen (followed by the camera on big maps).</summary>
        public IEnumerable<Vector2> LocalCursors => _view.LocalCursors;

        void Awake()
        {
            CrateItems = new NetworkList<int>();
            CrateTaker = new NetworkList<ulong>();
            DestroyedCells = new NetworkList<int>();
            if (!TryGetComponent(out _view)) _view = gameObject.AddComponent<BuildView>();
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
            if (_view) _view.Clear();
        }

        public static GamePhase Phase => GameManager.Instance != null ? GameManager.Instance.Phase.Value : GamePhase.Lobby;

        public Vector2 SlotPosition(int i)
        {
            var arena = ArenaMap.Instance;
            int n = CrateItems.Count;
            float x0 = -(n - 1) * SlotSpacing * 0.5f;
            return arena.Center + new Vector2(x0 + i * SlotSpacing, 0.6f);
        }

        // ================================================================ Server: crate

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
            // at least one trap in every crate: that is where points are won
            if (!hasTrap)
            {
                var traps = Enumerable.Range(0, Db.items.Length).Where(i => Db.items[i].category == ItemCategory.Trap).ToList();
                if (traps.Count > 0) CrateItems[Random.Range(0, n)] = traps[Random.Range(0, traps.Count)];
            }
            // maps with rooms: always something to open a wall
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

        /// <summary>Pick from the crate (checked by the server), for humans and bots alike.</summary>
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

        // ================================================================ Server: placing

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

        public void ServerClearAll()
        {
            if (DestroyedCells.Count > 0) DestroyedCells.Clear();
            foreach (var pl in Placeable.All.ToList())
                if (pl != null && pl.IsSpawned) pl.NetworkObject.Despawn(true);
        }

        public void ServerOnPlayerLeft(ulong clientId) { }

        /// <summary>Items set by the map (potions in closed rooms...), placed when the game starts.</summary>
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
                // at the bottom of the tile set by the map, as centred as possible
                var fp = item.Footprint(0);
                var sub = BuildGrid.FromTile(cell) + new Vector2Int(Mathf.Max(0, (BuildGrid.Sub - fp.x) / 2), 0);
                ServerSpawnItem(index, ulong.MaxValue, sub, 0);
            }
        }

        /// <summary>Spawns an item. Its network state is written when it spawns (writing it before warns in Netcode).</summary>
        Placeable ServerSpawnItem(int itemIndex, ulong owner, Vector2Int cell, byte rot)
        {
            var item = Db.items[itemIndex];
            Vector2 center = BuildGrid.FootprintCenter(cell, item.Footprint(rot));
            var go = Instantiate(item.prefab, center, Quaternion.identity);
            var pl = go.GetComponent<Placeable>();
            pl.ServerSetSpawnState(itemIndex, owner, cell, rot);
            go.GetComponent<NetworkObject>().Spawn(true);
            return pl;
        }

        [Rpc(SendTo.Server)]
        public void PickRpc(ulong actor, int slot, RpcParams rpcParams = default)
        {
            if (PlayerState.TryGetControlled(actor, rpcParams.Receive.SenderClientId, out var p)) ServerPick(p, slot);
        }

        [Rpc(SendTo.Server)]
        public void PlaceRpc(ulong actor, int cellX, int cellY, byte rot, Vector2 cursor, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (PlayerState.TryGetControlled(actor, sender, out var p) && !ServerPlace(p, cellX, cellY, rot, cursor))
                DeniedRpc(RpcTarget.Single(sender, RpcTargetUse.Temp));
        }

        /// <summary>Placing (checked by the server), for humans and bots alike. False if the spot is refused.</summary>
        public bool ServerPlace(PlayerState p, int cellX, int cellY, byte rot, Vector2 cursor)
        {
            if (Phase != GamePhase.Place || p == null || p.HasPlaced.Value) return true;
            var item = Db.Item(p.HeldItem.Value);
            if (item == null) return true;
            var cell = new Vector2Int(cellX, cellY);

            if (item.isTool)
            {
                _removed = 0;
                ServerDemolish(cursor, item.size.x);
                p.ServerFeat(Feat.Demolished, _removed);
                p.HasPlaced.Value = true;
                return true;
            }
            if (!PlacementRules.CanPlace(item, cell, rot)) return false;
            var pl = ServerSpawnItem(p.HeldItem.Value, p.PlayerId, cell, rot);
            if (pl is Door door) Door.ServerPair(door);
            p.HasPlaced.Value = true;
            p.Stats.placed++;
            p.ServerFeat(Feat.Placed);
            return true;
        }

        // ================================================================ Server: demolition

        /// <summary>Demolition bomb: placed items AND scenery blocks (except the hull), then whatever was stuck to them.</summary>
        void ServerDemolish(Vector2 cursor, int size)
        {
            var gone = new HashSet<Vector2Int>();
            var area = PlacementRules.DemolitionArea(cursor, size);
            ServerDestroyInArea(area, gone);
            var arena = ArenaMap.Instance;
            foreach (var c in PlacementRules.DemolitionCells(cursor, size))
            {
                // looked for before the block goes: the change of the list is applied at once
                var palm = arena.PalmOn(c);
                int idx = arena.CellIndex(c);
                if (!DestroyedCells.Contains(idx)) DestroyedCells.Add(idx);
                AddTile(c, gone);
                // what was put on a palm falls with it
                if (palm.HasValue) AddTile(palm.Value, gone);
                RubbleFxRpc(arena.CellCenter(c));
            }
            // spikes, puddles, kegs... stuck to what just blew up
            ServerDestroyDetached(gone);
            ToolFxRpc(arena.CellCenter(arena.WorldToCell(cursor)), size);
        }

        /// <summary>A destroyed tile = all its build cells.</summary>
        static void AddTile(Vector2Int tile, HashSet<Vector2Int> cells)
        {
            var s0 = BuildGrid.FromTile(tile);
            for (int x = 0; x < BuildGrid.Sub; x++)
                for (int y = 0; y < BuildGrid.Sub; y++)
                    cells.Add(s0 + new Vector2Int(x, y));
        }

        /// <summary>Destroys the placed items in the area (tiles); adds the build cells they used to <paramref name="gone"/>.</summary>
        public void ServerDestroyInArea(RectInt area, HashSet<Vector2Int> gone = null)
        {
            foreach (var pl in Placeable.All.ToList())
            {
                if (pl == null || !pl.IsSpawned) continue;
                if (PlacementRules.InDemolition(pl, area)) ServerRemove(pl, gone);
            }
        }

        /// <summary>Items gone with the last demolition.</summary>
        int _removed;

        void ServerRemove(Placeable pl, HashSet<Vector2Int> gone)
        {
            _removed++;
            if (gone != null && pl.Item != null)
            {
                var fp = pl.Item.overlay ? Vector2Int.zero : pl.Item.Footprint(pl.Rot.Value); // honey carries nothing
                for (int x = 0; x < fp.x; x++)
                    for (int y = 0; y < fp.y; y++)
                        gone.Add(new Vector2Int(pl.CellX.Value + x, pl.CellY.Value + y));
            }
            DestroyFxRpc(pl.Center);
            pl.NetworkObject.Despawn(true);
        }

        /// <summary>Items stuck to a block or an item that just disappeared fall with it (in a chain).</summary>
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
                    var dir = PlacementRules.SupportDirection(pl);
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

        void ApplyDestroyedCells()
        {
            var arena = ArenaMap.Instance;
            if (arena == null) return;
            var list = new List<int>();
            foreach (int i in DestroyedCells) list.Add(i);
            arena.ApplyDestroyed(list);
        }

        // ================================================================ Effects (every peer)

        [Rpc(SendTo.ClientsAndHost)]
        void CrateOpenRpc()
        {
            HudUI.Banner(Loc.T("fx.build"), new Color(1f, 0.8f, 0.35f), 1.3f, 1f);
            AudioFx.Play(Db.sfx.whoosh, 0.8f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void PickFxRpc(int slot, ulong who)
        {
            Vector2 pos = SlotPosition(slot);
            PlayerState.ById.TryGetValue(who, out var p);
            AudioFx.Play(Db.sfx.pick, p != null && p.IsHere ? 1f : 0.5f);
            Color c = p != null ? p.Color : Color.white;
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
            HudUI.Feed(Loc.T("msg.occupied"), new Color(1f, 0.5f, 0.4f));
        }
    }
}
