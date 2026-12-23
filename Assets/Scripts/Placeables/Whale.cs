using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Hungry whale, like a black hole: sucks in the bomb and cannon balls passing in range,
    /// swallows them, then spits them out in its direction. The bomb stays its last holder's
    /// (the fuse keeps burning in the belly!), the ball keeps its shooter.
    /// </summary>
    public class Whale : Placeable
    {
        public static readonly List<Whale> AllWhales = new List<Whale>();
        public SpriteAnimator animator;
        double _readyAt;

        protected override void OnPlacedSpawn()
        {
            AllWhales.Add(this);
            if (animator != null) animator.Play(Db.fx.whaleIdle, true);
        }

        protected override void OnPlacedDespawn() { AllWhales.Remove(this); BallsInside = 0; }

        /// <summary>The sprite faces left at rotation 0.</summary>
        public Vector2 SpitDirection => (Vector2)(transform.rotation * Vector3.left);
        public Vector2 MouthPosition => (Vector2)transform.position + SpitDirection * 0.35f - (Vector2)(transform.rotation * Vector3.up) * (UpsideDownFix(Item, Rot.Value) ? -0.15f : 0.15f);

        /// <summary>Ready to swallow the bomb (delay after a spit).</summary>
        public bool Ready => Now >= _readyAt;
        /// <summary>Cannon balls in the belly right now (local simulation of the balls).</summary>
        [System.NonSerialized] public int BallsInside;
        public bool HasBomb => Bomb.Instance != null && Bomb.Instance.State.Value == BombState.Swallowed && Bomb.Instance.SwallowedBy.Value == NetworkObjectId;
        /// <summary>Mouth full: sucks in and swallows nothing until it has spat out.</summary>
        public bool Busy => BallsInside > 0 || HasBomb;

        /// <summary>
        /// Total suction at a position (acceleration toward the mouth, stronger up close).
        /// <paramref name="ignore"/>: whale that just spat the object out.
        /// </summary>
        public static Vector2 SuctionAt(Vector2 p, Whale ignore = null, bool anyPhase = false)
        {
            Vector2 total = Vector2.zero;
            if (AllWhales.Count == 0) return total;
            var gm = GameManager.Instance;
            if (!anyPhase && gm != null && gm.Phase.Value != GamePhase.Playing) return total;
            foreach (var w in AllWhales)
            {
                if (w == null || w == ignore || w.Busy) continue;
                Vector2 rel = w.MouthPosition - p;
                float d = rel.magnitude;
                if (d > C.whaleSuckRadius || d < 0.05f) continue;
                float k = 1f - d / C.whaleSuckRadius;
                total += rel / d * C.whaleSuckForce * (0.35f + 0.65f * k * k * 2f);
            }
            return total;
        }

        /// <summary>Whale whose mouth is in range, no delay (cannon balls).</summary>
        public static Whale MouthAt(Vector2 pos, float radius, Whale ignore = null)
        {
            foreach (var w in AllWhales)
                if (w != null && w != ignore && !w.Busy && Vector2.Distance(w.MouthPosition, pos) < radius) return w;
            return null;
        }

        public static Whale Near(Vector2 pos, float radius)
        {
            foreach (var w in AllWhales)
                if (w != null && Now >= w._readyAt && !w.Busy && Vector2.Distance(w.MouthPosition, pos) < radius) return w;
            return null;
        }

        public void ServerOnSpit()
        {
            _readyAt = Now + 0.9f;
            SpitFxRpc();
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void SwallowFxRpc() => SwallowFx(true);

        [Rpc(SendTo.ClientsAndHost)]
        void SpitFxRpc() => SpitFx(true);

        /// <summary>Local effects (cannon balls are simulated on every machine, no RPC needed).</summary>
        public void SwallowFx(bool big)
        {
            if (animator != null) animator.Play(Db.fx.whaleSwallow, true);
            AudioFx.Play(Db.sfx.gulp, big ? 1f : 0.7f, 0.08f, big ? 1f : 1.15f);
            Fx.Burst(MouthPosition, new Color(0.5f, 0.95f, 0.7f), big ? 6 : 4, 3f);
            HudUI.FloatingText(MouthPosition + Vector2.up * 0.9f, big ? Loc.T("fx.gulp") : Loc.T("fx.gulp.small"), new Color(0.5f, 0.95f, 0.7f), big ? 1f : 0.7f);
        }

        public void SpitFx(bool big)
        {
            if (animator != null) animator.Play(Db.fx.whaleSpit, true);
            AudioFx.Play(Db.sfx.spit, big ? 1f : 0.75f, 0.05f, big ? 1f : 1.1f);
            Fx.Burst(MouthPosition, new Color(0.6f, 0.85f, 1f), big ? 12 : 8, 6f, 0.07f, 0.5f);
            CameraRig.Shake(big ? 0.2f : 0.1f);
        }

        float _suckFx;

        protected override void Update()
        {
            base.Update();
            if (animator != null && animator.IsDone) animator.Play(Db.fx.whaleIdle, true);
            // suction streaks toward the mouth (to read the "black hole")
            if (!Playing || (_suckFx -= Time.deltaTime) > 0f) return;
            _suckFx = 0.09f;
            float a = Random.Range(0f, Mathf.PI * 2f);
            Vector2 from = MouthPosition + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * C.whaleSuckRadius * Random.Range(0.55f, 0.95f);
            Fx.Streak(from, (MouthPosition - from) * 2.2f, 0.4f, new Color(0.6f, 0.95f, 0.85f, 0.3f));
        }

        // ================================================================ Item behaviour (called on the prefab too)

        public override void DrawPreview(BuildPreview preview, ItemData item, Vector2 center, int rot, float alpha)
        {
            Quaternion q = Quaternion.Euler(0, 0, item.Angle(rot));
            Vector2 dir = q * Vector3.left;
            Vector2 mouth = center + dir * 0.35f - (Vector2)(q * Vector3.up) * (UpsideDownFix(item, rot) ? -0.15f : 0.15f);
            Vector2 g = Physics2D.gravity * C.bombGravityScale;
            preview.Path(BuildPreview.Ballistic(mouth + dir * 0.5f, dir * C.whaleSpitSpeed + Vector2.up * 2f, _ => g), BuildPreview.InfoColor(alpha), 0.35f);
            // suction area
            var ring = new List<Vector2>();
            for (int a = 0; a <= 360; a += 10) ring.Add(mouth + new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)) * C.whaleSuckRadius);
            preview.Path(ring, new Color(0.5f, 0.95f, 0.7f, alpha * 0.6f), 0.4f, 0.55f);
        }

        public override float BotPlacementScore(BotPlacementQuery q, ItemData item, Vector2 center, int rot)
        {
            Vector2 dir = Quaternion.Euler(0, 0, item.Angle(rot)) * Vector3.left;
            var arena = q.Arena;
            return Vector2.Dot(dir, (arena.Center - center).normalized) * 4f - Vector2.Distance(center, arena.Center) * 0.15f;
        }
    }
}
