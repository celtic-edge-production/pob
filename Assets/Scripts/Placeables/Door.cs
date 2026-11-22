using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Porte magique : deux portes posées se relient (dans l'ordre de pose) et s'ouvrent / se ferment
    /// en rythme, en même temps. Porte ouverte = on entre, on ressort par l'autre avec son élan.
    /// Fermée (ou seule) : elle ne fait rien. Seuls les joueurs se téléportent (pas la bombe ni les boulets).
    /// L'ouverture est calculée depuis l'horloge serveur : identique sur toutes les machines.
    /// </summary>
    public class Door : Placeable
    {
        public static readonly List<Door> AllDoors = new List<Door>();

        /// <summary>NetworkObjectId de la porte reliée (0 = pas encore de partenaire).</summary>
        public readonly NetworkVariable<ulong> Partner = new NetworkVariable<ulong>(0);

        public SpriteRenderer sprite;
        public SpriteAnimator animator;
        public SpriteRenderer glow;

        bool _wasOpen;
        // joueur qui vient d'arriver par cette porte : pas de retour immédiat tant qu'il reste dedans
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

        /// <summary>Bas de la porte (l'objet occupe 1 x 2 cases, centré).</summary>
        public Vector2 Bottom => (Vector2)transform.position + Vector2.down;
        /// <summary>Hauteur du corps d'un joueur debout dans la porte.</summary>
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
            // la partenaire redevient libre et se relie à la prochaine porte disponible
            var other = PartnerDoor;
            if (other != null && other.IsSpawned)
            {
                other.Partner.Value = 0;
                ServerPair(other);
            }
        }

        /// <summary>Relie une porte fraîchement posée à la plus ancienne porte encore seule.</summary>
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
            // vient d'arriver par ici : on attend qu'il sorte de la porte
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
            if (player.IsMe) CameraRig.Punch(0.25f);
            TeleportFxRpc(Middle, other.Middle);
        }

        /// <summary>Un point traverse-t-il une porte ouverte ? Renvoie la position de sortie (outil, plus utilisé par la bombe ni les boulets).</summary>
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
    }
}
