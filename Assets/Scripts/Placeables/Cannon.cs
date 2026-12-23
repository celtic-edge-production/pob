using Unity.Netcode;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Cannon: fires periodically (server clock). Cannon balls are simulated locally on every peer
    /// (no network object) and only the local player tests his collision.
    /// </summary>
    public class Cannon : Placeable
    {
        public SpriteAnimator animator;
        double _nextShot;

        // Its balls fly anywhere (fans, whales): no distance check on their hits.
        protected override float HitReach => 0f;

        protected override void OnPlacedSpawn()
        {
            if (IsServer) _nextShot = Now + C.cannonPeriod * Random.Range(0.4f, 1f);
            if (animator != null) animator.spriteRenderer.sprite = Db.fx.cannonIdle;
        }

        public override void ServerResetForRound()
        {
            _nextShot = Now + C.cannonPeriod * Random.Range(0.5f, 1.1f) + C.roundCountdown;
        }

        protected override void Update()
        {
            base.Update();
            if (!IsServer || !IsSpawned || !Playing) return;
            if (Now >= _nextShot)
            {
                _nextShot = Now + C.cannonPeriod;
                FireRpc();
            }
        }

        /// <summary>The sprite faces left at rotation 0; the rotation (4 directions) turns the whole item.</summary>
        Vector2 Direction => (Vector2)(transform.rotation * Vector3.left);

        [Rpc(SendTo.ClientsAndHost)]
        void FireRpc()
        {
            if (animator != null) animator.Play(Db.fx.cannonFire, true);
            Vector2 muzzle = (Vector2)transform.position + Direction * 0.6f * Scale;
            var go = new GameObject("cannonball");
            go.transform.position = muzzle;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Db.fx.cannonBall;
            sr.sortingOrder = 30;
            go.transform.localScale = Vector3.one * Mathf.Clamp(Scale + 0.25f, 0.7f, 1f); // ball scaled like the cannon
            var ball = go.AddComponent<CannonBall>();
            ball.Init(Direction * C.cannonBallSpeed, this);
            Fx.Burst(muzzle, new Color(0.9f, 0.85f, 0.75f), 6, 3f, 0.08f, 0.4f);
            // as loud as it is close to the nearest player of this screen
            float d = float.MaxValue;
            foreach (var p in PlayerState.Simulated)
                if (p != null && p.IsHere) d = Mathf.Min(d, Vector2.Distance(p.transform.position, transform.position));
            if (d == float.MaxValue) d = 10f;
            AudioFx.Play(Db.sfx.cannon, Mathf.Clamp01(1.2f - d / 18f), 0.08f);
        }

        // ================================================================ Item behaviour (called on the prefab too)

        // same simulation as the real ball: fans' wind, whales' suction and spitting
        public override void DrawPreview(BuildPreview preview, ItemData item, Vector2 center, int rot, float alpha)
        {
            Vector2 dir = Quaternion.Euler(0, 0, item.Angle(rot)) * Vector3.left;
            var paths = CannonBall.Simulate(center + dir * 0.6f * item.scale, dir * C.cannonBallSpeed);
            for (int i = 0; i < paths.Count; i++) preview.Path(paths[i], BuildPreview.TrapColor(alpha), 0.35f, i == 0 ? 0.9f : 0.75f);
        }

        public override void MarkDanger()
        {
            var arena = ArenaMap.Instance;
            Vector2 dir = transform.rotation * Vector3.left;
            Vector2 p = Center + dir * 0.6f * Scale;
            for (int k = 0; k < 14; k++)
            {
                var cell = arena.WorldToCell(p + dir * k);
                if (!arena.InBounds(cell) || BotNav.IsSolid(cell)) break;
                BotNav.Stamp(p + dir * k, 0.5f, 2.5f);
            }
        }

        public override float BotPlacementScore(BotPlacementQuery q, ItemData item, Vector2 center, int rot)
        {
            Vector2 dir = Quaternion.Euler(0, 0, item.Angle(rot)) * Vector3.left;
            float s = 0f;
            for (int k = 1; k <= 12; k++)
            {
                Vector2 p = center + dir * k;
                if (q.SolidAt(p)) break;
                s += q.Traffic(p, 0.9f) * 0.8f;
            }
            if (q.SolidAt(center + dir * 0.9f)) return BotPlacementQuery.Never; // cannon facing a wall
            return s;
        }
    }
}
