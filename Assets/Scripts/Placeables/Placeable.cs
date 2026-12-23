using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Item placed during the build phase (basic obstacle). Static, server authority.
    /// Traps and bonuses derive from it and react when the local player touches them.
    /// </summary>
    public class Placeable : NetworkBehaviour
    {
        public static readonly List<Placeable> All = new List<Placeable>();

        public readonly NetworkVariable<int> ItemIndex = new NetworkVariable<int>(-1);
        public readonly NetworkVariable<ulong> Owner = new NetworkVariable<ulong>(ulong.MaxValue);
        public readonly NetworkVariable<int> CellX = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> CellY = new NetworkVariable<int>(0);
        public readonly NetworkVariable<byte> Rot = new NetworkVariable<byte>(0);

        [Tooltip("Enfant contenant sprites et colliders, tourné/retourné selon Rot.")]
        public Transform visualRoot;

        protected static GameConfig C => GameDatabase.Config;
        protected static GameDatabase Db => GameDatabase.I;
        protected static double Now => PlayerState.Now;

        float _spawnTime;
        Vector3 _placedPos;

        /// <summary>Moving platform carrying this item (null: fixed). See <see cref="Attachments"/>.</summary>
        [System.NonSerialized] public MovingPlatform Carrier;
        /// <summary>Placed position (before any move by a platform).</summary>
        public Vector2 PlacedPosition => _placedPos;

        public ItemData Item => Db.Item(ItemIndex.Value);
        /// <summary>World scale of the item (0.5 small item, 1 tile-sized item): internal distances take it into account.</summary>
        public float Scale => Item != null ? Item.scale : 1f;
        public Vector2Int Cell => new Vector2Int(CellX.Value, CellY.Value);
        public Vector2 Center => transform.position;
        /// <summary>"Up" direction of the item for its rotation (0 up, 1 left, 2 down, 3 right).</summary>
        public Vector2 Up => ItemData.Up(Rot.Value);
        /// <summary>Deterministic seed, the same on every peer (movements synced on the server clock).</summary>
        protected float Seed => CellX.Value * 0.73f + CellY.Value * 1.37f;

        /// <summary>+1: facing right, -1: facing left (Flip mode).</summary>
        public int FlipSign => Rot.Value == 2 ? -1 : 1;

        /// <summary>
        /// Distance from the trap within which it can hurt a player, checked by the server on a reported hit;
        /// 0 = anywhere (a cannon's balls fly across the map). Generous: covers the pendulum, the keg's blast,
        /// the saw's travel and multi-cell items.
        /// </summary>
        protected virtual float HitReach => 5f;

        /// <summary>Server: can this trap have hit a player at <paramref name="playerPos"/>? Allows for the
        /// delay with which the server sees a client's position.</summary>
        public bool CanHitAt(Vector2 playerPos)
        {
            if (HitReach <= 0f) return true;
            float lagAllowance = GameDatabase.Config.moveSpeed * 0.3f;
            return Vector2.Distance(transform.position, playerPos) <= HitReach + lagAllowance;
        }

        public Color OwnerColor => PlayerState.ById.TryGetValue(Owner.Value, out var p) && p != null ? p.Color : Color.white;

        /// <summary>Network state given before Spawn, written in OnNetworkSpawn (writing a NetworkVariable before
        /// the object is spawned warns in Netcode). Still part of what clients receive with the spawn.</summary>
        struct SpawnState
        {
            public int itemIndex, cellX, cellY;
            public ulong owner;
            public byte rot;
        }
        SpawnState? _spawnState;

        /// <summary>Server, before Spawn: what this item is, who placed it and where.</summary>
        public void ServerSetSpawnState(int itemIndex, ulong owner, Vector2Int cell, byte rot)
        {
            _spawnState = new SpawnState { itemIndex = itemIndex, owner = owner, cellX = cell.x, cellY = cell.y, rot = rot };
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer && _spawnState is SpawnState s)
            {
                ItemIndex.Value = s.itemIndex;
                Owner.Value = s.owner;
                CellX.Value = s.cellX;
                CellY.Value = s.cellY;
                Rot.Value = s.rot;
                _spawnState = null;
            }
            All.Add(this);
            ApplyRotation();
            _placedPos = transform.position;
            Attachments.Dirty();
            _spawnTime = Time.time;
            if (visualRoot != null) visualRoot.localScale = new Vector3(0.2f * FlipScale, 0.2f * FlipY, 1f);
            Fx.Play(Db.fx.landDust, (Vector2)transform.position + Vector2.down * 0.4f * Scale, 1.2f * Mathf.Max(0.6f, Scale));
            Fx.Burst(transform.position, OwnerColor, 10, 4f);
            AudioFx.Play(Db.sfx.place, 0.8f);
            OnPlacedSpawn();
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            Attachments.Dirty();
            OnPlacedDespawn();
        }

        protected virtual void OnPlacedDespawn() { }

        float FlipScale => (Item != null && Item.rotation == RotationMode.Flip) ? FlipSign : 1f;
        /// <summary>Sideways item turned 180°: flip it vertically so that it stays upright.</summary>
        public static bool UpsideDownFix(ItemData item, int rot)
        {
            if (item == null || !item.facesSideways || !item.RotatesTransform) return false;
            float a = Mathf.Repeat(item.Angle(rot), 360f);
            return a > 90.5f && a < 269.5f; // facing right (the sprite faces left): flip it
        }
        float FlipY => UpsideDownFix(Item, Rot.Value) ? -1f : 1f;

        /// <summary>Applies the rotation (every peer on spawn).</summary>
        public void ApplyRotation()
        {
            var item = Item;
            if (item == null) return;
            if (item.RotatesTransform) transform.rotation = Quaternion.Euler(0, 0, item.Angle(Rot.Value));
            else transform.rotation = Quaternion.identity;
            transform.localScale = Vector3.one * item.scale; // prefab drawn at 1 u per item cell
            if (visualRoot != null) visualRoot.localScale = new Vector3(FlipScale, FlipY, 1f);
        }

        /// <summary>Follows the moving platform carrying it (same computation on every peer).</summary>
        protected virtual void LateUpdate()
        {
            Attachments.Refresh();
            if (this is MovingPlatform) return;
            if (Carrier != null) transform.position = _placedPos + (Vector3)Carrier.Offset;
            else if ((transform.position - _placedPos).sqrMagnitude > 1e-6f && !MovesItself) transform.position = _placedPos;
        }

        /// <summary>Item handling its own position (carried or dropped coin): the platform does not move it.</summary>
        protected virtual bool MovesItself => false;

        protected virtual void Update()
        {
            // "pop" appearance with a bounce
            if (visualRoot == null) return;
            float t = (Time.time - _spawnTime) / 0.35f;
            if (t <= 1.2f)
            {
                float s = Mathf.Lerp(0.2f, 1f, Mathf.Clamp01(t * 1.6f)) * (t < 1f ? 1f + Mathf.Sin(t * Mathf.PI) * 0.2f : 1f);
                visualRoot.localScale = new Vector3(s * FlipScale, s * FlipY, 1f);
            }
        }

        public static bool Occupies(Vector2Int cell)
        {
            foreach (var p in All)
            {
                if (p == null || p.Item == null || p.Item.overlay) continue;
                var fp = p.Item.Footprint(p.Rot.Value);
                var c = p.Cell;
                if (cell.x >= c.x && cell.x < c.x + fp.x && cell.y >= c.y && cell.y < c.y + fp.y) return true;
            }
            return false;
        }

        protected virtual void OnPlacedSpawn() { }

        /// <summary>Start of round reset (server): kegs re-armed, potions put back...</summary>
        public virtual void ServerResetForRound() { }

        /// <summary>Contact with the local player (called only on the player's owner).</summary>
        public virtual void OnLocalPlayerTouch(PlayerState player, Collider2D collider) { }

        protected static bool Playing => GameManager.Instance != null && GameManager.Instance.Phase.Value == GamePhase.Playing;

        // ================================================================ Item behaviour (called on the prefab too)

        // These describe what the item does. They are called on placed items and on the item's prefab (through
        // ItemData.Behaviour) before it is placed: they must only use their arguments, never the network state.

        /// <summary>
        /// Cell offset of what holds this item for rotation <paramref name="rot"/>, from each of its cells: the item
        /// falls when that cell is destroyed. Null: holds by itself. Zero: inside the block it coats (honey).
        /// </summary>
        public virtual Vector2Int? SupportSide(int rot) => null;

        /// <summary>Follows a moving platform it holds on to through <see cref="SupportSide"/>.</summary>
        public virtual bool RidesPlatforms => false;

        /// <summary>Placing rule on top of free cells (spikes need a surface behind them, a pendulum a free arc).</summary>
        public virtual bool PlacementAllowed(ItemData item, Vector2Int cell, int rot, Vector2 center) => true;

        /// <summary>Build preview: shows where the item will act.</summary>
        public virtual void DrawPreview(BuildPreview preview, ItemData item, Vector2 center, int rot, float alpha) { }

        /// <summary>Bots: marks the cells this placed item makes dangerous (<see cref="BotNav.Stamp"/>).</summary>
        public virtual void MarkDanger() { }

        /// <summary>Bots: how good this spot is for this item; <see cref="BotPlacementQuery.Never"/> to rule it out.</summary>
        public virtual float BotPlacementScore(BotPlacementQuery q, ItemData item, Vector2 center, int rot)
        {
            // walkways (planks, platforms): where players go, rather off the floor
            if (IsWalkway) return (q.OnFloor(item, center) ? -3f : 0f) + Mathf.Min(q.Traffic(center, 3f), 6) * 0.3f;
            return Mathf.Min(q.Traffic(center, 2.5f), 8) * 0.4f;
        }

        /// <summary>A plank or platform players walk on, passable from below.</summary>
        protected virtual bool IsWalkway => GetComponentInChildren<PlatformEffector2D>(true) != null;

        protected static Vector2Int ToCell(Vector2 v) => new Vector2Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y));
    }
}
