using System.Collections.Generic;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>Ventilateur : souffle joueurs, bombe et décor dans sa direction sur quelques cases (les murs coupent le vent).</summary>
    public class Fan : Placeable
    {
        public static readonly List<Fan> AllFans = new List<Fan>();
        public SpriteAnimator animator;
        float _streak;

        protected override void OnPlacedSpawn()
        {
            AllFans.Add(this);
            if (animator != null) animator.Play(Db.fx.fanSpin, true);
        }

        protected override void OnPlacedDespawn() => AllFans.Remove(this);

        /// <summary>Demi-largeur du couloir de vent en cases d'objet (ventilateur d'une case), multipliée par l'échelle.</summary>
        public const float HalfWidth = 0.6f;
        Vector2 Origin => (Vector2)transform.position + Up * 0.3f * Scale;

        /// <summary>Force de vent cumulée à une position (accélération, unités/s²).</summary>
        /// <param name="anyPhase">Vrai pour les aperçus de construction (le vent est coupé hors manche).</param>
        public static Vector2 ForceAt(Vector2 p, bool anyPhase = false)
        {
            Vector2 total = Vector2.zero;
            if (AllFans.Count == 0) return total;
            var gm = GameManager.Instance;
            if (!anyPhase && gm != null && gm.Phase.Value != GamePhase.Playing && gm.Phase.Value != GamePhase.Lobby) return total;
            foreach (var f in AllFans)
            {
                if (f == null) continue;
                Vector2 up = f.Up;
                Vector2 rel = p - f.Origin;
                float along = Vector2.Dot(rel, up);
                if (along < -0.2f || along > C.fanRange) continue;
                float side = Mathf.Abs(rel.x * up.y - rel.y * up.x);
                if (side > HalfWidth * f.Scale) continue;
                if (Physics2D.Linecast(f.Origin + up * 0.35f * f.Scale, p, Layers.WallMask).collider != null) continue;
                float k = 1f - Mathf.Clamp01(along / C.fanRange) * 0.6f;
                total += up * C.fanForce * k;
            }
            return total;
        }

        protected override void Update()
        {
            base.Update();
            // traînées de vent
            if ((_streak -= Time.deltaTime) > 0f) return;
            _streak = 0.04f;
            Vector2 up = Up;
            Vector2 side = new Vector2(up.y, -up.x) * Random.Range(-0.45f, 0.45f) * Scale;
            Fx.Streak(Origin + side + up * Random.Range(0f, 0.5f), up * Random.Range(5f, 8f), 0.45f, new Color(1f, 1f, 1f, 0.35f));
        }
    }
}
