using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Magic door: two placed doors link up (in placing order) and open / close
    /// in rhythm, together. Open door = walk in, come out of the other one with your momentum.
    /// Closed (or alone): it does nothing. Only players teleport (not the bomb or cannon balls).
    /// The opening follows the server clock: the same on every machine.
    /// </summary>
    public class Door : Placeable
    {
        public static readonly List<Door> AllDoors = new List<Door>();

        /// <summary>NetworkObjectId of the linked door (0 = no partner yet).</summary>
        public readonly NetworkVariable<ulong> Partner = new NetworkVariable<ulong>(0);

        public SpriteRenderer sprite;
        public SpriteAnimator animator;
        public SpriteRenderer glow;

        bool _wasOpen;
        // player who just came through this door: no going straight back while he stays in it
        static readonly Dictionary<PlayerState, (Door door, float until)> Arrivals = new Dictionary<PlayerState, (Door, float)>();

        public Door PartnerDoor
        {
            get
            {
                ulong id = Partner.Value;
                if (id == 0) return null;
                foreach (var d in AllDoors)
                    if (d != null && d.IsSpawned && d.NetworkObjectId == id) return d;
                return null;
            }
        }

        /// <summary>Bottom of the door (the item takes 1 x 2 cells, centred).</summary>
        public Vector2 Bottom => (Vector2)transform.position + Vector2.down;
        /// <summary>Height of a player's body standing in the door.</summary>
        public Vector2 Middle => Bottom + new Vector2(0f, 0.45f);

        ulong PairKey => Partner.Value == 0 ? NetworkObjectId : System.Math.Min(NetworkObjectId, Partner.Value);
        public Color PairColor => Color.HSVToRGB(PairKey * 0.618034f % 1f, 0.55f, 1f);

        public bool IsOpenAt(double t)
        {
            if (Partner.Value == 0 || PartnerDoor == null) return false;
            float period = Mathf.Max(0.5f, C.doorPeriod);
            double phase = (t + (PairKey % 7) * 0.71) % period / period;
            return phase < C.doorOpenRatio;
        }

        public bool IsOpen => IsOpenAt(Now);

        protected override void OnPlacedSpawn()
        {
            AllDoors.Add(this);
            if (animator != null) animator.Stop();
            if (sprite != null && Db.fx.doorOpening != null && Db.fx.doorOpening.IsValid) sprite.sprite = Db.fx.doorOpening.frames[0];
            _wasOpen = false;
        }

        protected override void OnPlacedDespawn()
        {
            AllDoors.Remove(this);
            if (!IsServer) return;
            // the partner is free again and links to the next door available
            var other = PartnerDoor;
            if (other != null && other.IsSpawned)
            {
                other.Partner.Value = 0;
                ServerPair(other);
            }
        }

        /// <summary>Links a freshly placed door to the oldest door still alone.</summary>
        public static void ServerPair(Door door)
        {
            if (door == null || door.Partner.Value != 0) return;
            foreach (var d in AllDoors)
            {
                if (d == null || d == door || !d.IsSpawned || d.Partner.Value != 0) continue;
                d.Partner.Value = door.NetworkObjectId;
                door.Partner.Value = d.NetworkObjectId;
                return;
            }
        }

        public override void OnLocalPlayerTouch(PlayerState player, Collider2D collider)
        {
            if (!Playing) return;
            // just came through here: wait until he leaves the door
            if (Arrivals.TryGetValue(player, out var a) && a.door == this && Time.time < a.until)
            {
                Arrivals[player] = (this, Time.time + 0.25f);
                return;
            }
            if (!IsOpen) return;
            var other = PartnerDoor;
            if (other == null) return;
            Vector2 offset = (Vector2)player.transform.position - Bottom;
            Vector2 dest = other.Bottom + new Vector2(Mathf.Clamp(offset.x, -0.3f, 0.3f), Mathf.Clamp(offset.y, 0.02f, 0.9f));
            player.Controller.Teleport(dest, true);
            Arrivals[player] = (other, Time.time + 0.4f);
            if (player.IsHere) CameraRig.Punch(0.25f);
            TeleportFxRpc(Middle, other.Middle);
        }

        /// <summary>Does a point go through an open door? Returns the exit position (tool, no longer used by the bomb or cannon balls).</summary>
        public static bool TryPass(Vector2 pos, float radius, out Vector2 exit, out Door from, out Door to)
        {
            exit = pos;
            from = to = null;
            foreach (var d in AllDoors)
            {
                if (d == null || !d.IsOpen) continue;
                if (Vector2.Distance(pos, d.Middle) > radius) continue;
                var o = d.PartnerDoor;
                if (o == null) continue;
                exit = o.Middle + (pos - d.Middle);
                from = d;
                to = o;
                return true;
            }
            return false;
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void TeleportFxRpc(Vector2 from, Vector2 to) => TeleportFx(from, to);

        public void TeleportFx(Vector2 from, Vector2 to)
        {
            Color c = PairColor;
            Fx.Burst(from, c, 12, 5f, 0.08f, 0.45f);
            Fx.Burst(to, c, 12, 5f, 0.08f, 0.45f);
            Fx.Play(Db.fx.landDust, to + Vector2.down * 0.4f, 1.1f);
            AudioFx.Play(Db.sfx.whoosh, 0.7f, 0.1f, 1.3f);
        }

        protected override void Update()
        {
            base.Update();
            var gm = GameManager.Instance;
            bool visible = gm != null && (gm.Phase.Value == GamePhase.Playing || gm.Phase.Value == GamePhase.Place || gm.Phase.Value == GamePhase.Countdown);
            bool paired = PartnerDoor != null;
            bool open = visible && IsOpen;
            if (open != _wasOpen && animator != null)
            {
                animator.Play(open ? Db.fx.doorOpening : Db.fx.doorClosing, true);
                _wasOpen = open;
            }
            if (sprite != null) sprite.color = paired ? Color.white : new Color(0.6f, 0.6f, 0.65f);
            if (glow != null)
            {
                Color c = PairColor;
                c.a = paired ? (open ? 0.55f + 0.2f * Mathf.Sin(Time.time * 8f) : 0.18f) : 0f;
                glow.color = c;
            }
            if (!paired && visible) HudUI.WorldLabel(("door", NetworkObjectId), (Vector2)transform.position + Vector2.up * 1.3f, "?", new Color(0.8f, 0.8f, 0.9f), 0.7f);
        }

        // ================================================================ Item behaviour (called on the prefab too)

        public override Vector2Int? SupportSide(int rot) => Vector2Int.down;
        public override bool RidesPlatforms => true;

        // link to the partner door (placed), or to the door waiting for one (ghost)
        public override void DrawPreview(BuildPreview preview, ItemData item, Vector2 center, int rot, float alpha)
        {
            Door target = null;
            bool placed = false;
            foreach (var d in AllDoors)
                if (d != null && Vector2.Distance(d.Center, center) < 0.1f) { target = d.PartnerDoor; placed = true; break; }
            if (!placed)
                foreach (var d in AllDoors)
                    if (d != null && d.Partner.Value == 0) { target = d; break; }
            if (target != null) preview.Path(new List<Vector2> { center, target.Center }, BuildPreview.InfoColor(alpha), 0.45f, 0.7f);
        }
    }
}
