using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Objet posé pendant la phase d'édition (obstacle de base). Statique, autorité serveur.
    /// Les pièges/bonus en dérivent et réagissent au contact du joueur local.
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

        /// <summary>Plateforme mobile qui transporte cet objet (null : fixe). Voir <see cref="Attachments"/>.</summary>
        [System.NonSerialized] public MovingPlatform Carrier;
        /// <summary>Position de pose (avant tout déplacement par une plateforme).</summary>
        public Vector2 PlacedPosition => _placedPos;

        public ItemData Item => Db.Item(ItemIndex.Value);
        /// <summary>Échelle monde de l'objet (0,5 petit objet, 1 objet à l'échelle d'une tuile) : les distances internes en tiennent compte.</summary>
        public float Scale => Item != null ? Item.scale : 1f;
        public Vector2Int Cell => new Vector2Int(CellX.Value, CellY.Value);
        public Vector2 Center => transform.position;
        /// <summary>Direction « haut » de l'objet selon sa rotation (0 haut, 1 gauche, 2 bas, 3 droite).</summary>
        public Vector2 Up => ItemData.Up(Rot.Value);
        /// <summary>Graine déterministe identique sur tous les pairs (mouvements synchronisés sur l'horloge serveur).</summary>
        protected float Seed => CellX.Value * 0.73f + CellY.Value * 1.37f;

        /// <summary>+1 : orienté vers la droite, -1 : vers la gauche (mode Flip).</summary>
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
        /// <summary>Objet orienté de côté tourné à 180° : on le retourne verticalement pour qu'il reste à l'endroit.</summary>
        public static bool UpsideDownFix(ItemData item, int rot)
        {
            if (item == null || !item.facesSideways || !item.RotatesTransform) return false;
            float a = Mathf.Repeat(item.Angle(rot), 360f);
            return a > 90.5f && a < 269.5f; // tourné vers la droite (le sprite regarde à gauche) : on le retourne
        }
        float FlipY => UpsideDownFix(Item, Rot.Value) ? -1f : 1f;

        /// <summary>Applique la rotation (chaque pair au spawn).</summary>
        public void ApplyRotation()
        {
            var item = Item;
            if (item == null) return;
            if (item.RotatesTransform) transform.rotation = Quaternion.Euler(0, 0, item.Angle(Rot.Value));
            else transform.rotation = Quaternion.identity;
            transform.localScale = Vector3.one * item.scale; // prefab dessiné à 1 u par case d'objet
            if (visualRoot != null) visualRoot.localScale = new Vector3(FlipScale, FlipY, 1f);
        }

        /// <summary>Suit la plateforme mobile qui le porte (même calcul sur tous les pairs).</summary>
        protected virtual void LateUpdate()
        {
            Attachments.Refresh();
            if (this is MovingPlatform) return;
            if (Carrier != null) transform.position = _placedPos + (Vector3)Carrier.Offset;
            else if ((transform.position - _placedPos).sqrMagnitude > 1e-6f && !MovesItself) transform.position = _placedPos;
        }

        /// <summary>Objet qui gère lui-même sa position (pièce portée ou tombée) : la plateforme ne le replace pas.</summary>
        protected virtual bool MovesItself => false;

        protected virtual void Update()
        {
            // apparition « pop » avec rebond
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

        /// <summary>Réinitialisation de début de manche (serveur) : tonneaux réarmés, potions remises...</summary>
        public virtual void ServerResetForRound() { }

        /// <summary>Contact avec le joueur local (appelé uniquement chez le propriétaire du joueur).</summary>
        public virtual void OnLocalPlayerTouch(PlayerState player, Collider2D collider) { }

        protected static bool Playing => GameManager.Instance != null && GameManager.Instance.Phase.Value == GamePhase.Playing;
    }
}