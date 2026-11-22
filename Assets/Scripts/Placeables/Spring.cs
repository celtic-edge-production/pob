using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Ressort : socle plein (on peut s'y appuyer), plateau qui propulse joueurs et bombe dans sa direction
    /// (4 orientations). Les boulets de canon ne rebondissent pas dessus.
    /// </summary>
    public class Spring : Placeable
    {
        public static readonly List<Spring> AllSprings = new List<Spring>();
        public SpriteAnimator animator;
        float _cooldown;

        protected override void OnPlacedSpawn()
        {
            AllSprings.Add(this);
            if (animator != null) animator.Play(Db.fx.springIdle, true);
        }

        protected override void OnPlacedDespawn() => AllSprings.Remove(this);

        /// <summary>Ressort le plus proche d'une position (serveur, pour la bombe).</summary>
        public static Spring At(Vector2 pos, float radius)
        {
            Spring best = null;
            float bd = radius;
            foreach (var s in AllSprings)
            {
                if (s == null) continue;
                // seulement côté plateau, pas en touchant le socle
                if (Vector2.Dot(pos - (Vector2)s.transform.position, s.Up) < 0f) continue;
                float d = Vector2.Distance((Vector2)s.transform.position + s.Up * 0.25f * s.Scale, pos) + (1f - s.Scale) * 0.3f; // petit ressort : zone plus courte
                if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        public override void OnLocalPlayerTouch(PlayerState player, Collider2D collider)
        {
            if (Time.time < _cooldown || collider == null || !collider.isTrigger) return;
            _cooldown = Time.time + 0.25f;
            Vector2 up = Up;
            Vector2 v = up * C.springSpeed;
            if (Mathf.Abs(up.x) > 0.5f) v += Vector2.up * C.springSpeed * 0.35f; // ressort latéral : un peu de hauteur
            player.Controller.Launch(v);
            PlayBounce(player.IsMe);
            RemoteBounceRpc();
        }

        void PlayBounce(bool local)
        {
            if (animator != null) animator.Play(Db.fx.springBounce, true);
            AudioFx.Play(Db.sfx.boing, local ? 1f : 0.5f, 0.1f);
            Fx.Burst((Vector2)transform.position + Up * 0.3f * Scale, new Color(1f, 0.6f, 0.5f), 6, 3f, 0.06f, 0.3f);
            Prop.Blast(transform.position, 1.2f, 3f);
            if (local) CameraRig.Punch(0.2f);
        }

        [Rpc(SendTo.NotMe)]
        void RemoteBounceRpc() => PlayBounce(false);

        [Rpc(SendTo.ClientsAndHost)]
        public void BounceFxRpc() => PlayBounce(false);

        protected override void Update()
        {
            base.Update();
            if (animator != null && animator.IsDone) animator.Play(Db.fx.springIdle, true);
        }
    }
}
