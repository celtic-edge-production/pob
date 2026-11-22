using Unity.Netcode;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>Tonneau de poudre : on peut monter dessus... mais il explose peu après le premier contact, puis disparaît pour de bon.</summary>
    public class PowderKeg : Placeable
    {
        public readonly NetworkVariable<bool> Armed = new NetworkVariable<bool>(true);
        public SpriteRenderer sprite;
        public Collider2D solid;

        double _blastAt = -1, _despawnAt = -1;
        bool _fusing;

        public override void OnLocalPlayerTouch(PlayerState player, Collider2D collider)
        {
            if (!Playing || !Armed.Value || _fusing) return;
            _fusing = true;
            TriggerRpc();
        }

        [Rpc(SendTo.Server)]
        void TriggerRpc()
        {
            if (!Armed.Value || _blastAt > 0 || !Playing) return;
            _blastAt = Now + C.kegFuse;
            FuseFxRpc();
        }

        [Rpc(SendTo.ClientsAndHost)]
        void FuseFxRpc()
        {
            _fusing = true;
            AudioFx.Play(Db.sfx.tickHot, 0.9f, 0f, 1.3f);
        }

        protected override void Update()
        {
            base.Update();
            if (sprite != null)
            {
                bool on = Armed.Value;
                sprite.enabled = on;
                if (solid != null) solid.enabled = on;
                if (on && _fusing)
                {
                    float f = Mathf.PingPong(Time.time * 20f, 1f);
                    sprite.color = Color.Lerp(Color.white, new Color(1f, 0.3f, 0.2f), f);
                    sprite.transform.localPosition = new Vector3(Random.Range(-0.04f, 0.04f), 0, 0);
                }
                else
                {
                    sprite.color = Color.white;
                    sprite.transform.localPosition = Vector3.zero;
                    if (!on) _fusing = false;
                }
            }
            if (!IsServer) return;
            if (_despawnAt > 0 && Now >= _despawnAt) { _despawnAt = -1; if (IsSpawned) NetworkObject.Despawn(true); return; }
            if (_blastAt < 0 || Now < _blastAt) return;
            _blastAt = -1;
            Armed.Value = false;
            _despawnAt = Now + 0.25; // le temps que l'explosion parte chez tout le monde
            BlastRpc(transform.position);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void BlastRpc(Vector2 pos)
        {
            _fusing = false;
            Fx.Play(Db.fx.explosion, pos, 1.2f, false, 60);
            Fx.Burst(pos, new Color(0.6f, 0.4f, 0.25f), 16, 8f, 0.12f, 0.9f);
            AudioFx.Play(Db.sfx.keg, 1f);
            CameraRig.Shake(0.55f);
            Prop.Blast(pos, C.kegRadius * 2f, 14f);
            foreach (var local in PlayerState.Simulated)
                if (local != null && Vector2.Distance(local.BodyCenter, pos) < C.kegRadius)
                    local.LocalHit(pos, Owner.Value, 14f);
        }
    }
}
