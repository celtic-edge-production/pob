using Unity.Netcode;
using UnityEngine;

namespace PirateBomb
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
            float d = PlayerState.Local != null ? Vector2.Distance(PlayerState.Local.transform.position, transform.position) : 10f;
            AudioFx.Play(Db.sfx.cannon, Mathf.Clamp01(1.2f - d / 18f), 0.08f);
        }
    }
}