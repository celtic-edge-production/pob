using System.Collections.Generic;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>Fan: blows players, the bomb and props in its direction over a few cells (walls cut the wind).</summary>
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

        /// <summary>Half width of the wind corridor in item cells (one-cell fan), times the scale.</summary>
        public const float HalfWidth = 0.6f;
        Vector2 Origin => (Vector2)transform.position + Up * 0.3f * Scale;

        /// <summary>Total wind force at a position (acceleration, units/s²).</summary>
        /// <param name="anyPhase">True for build previews (the wind is off outside rounds).</param>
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
            // wind streaks
            if ((_streak -= Time.deltaTime) > 0f) return;
            _streak = 0.04f;
            Vector2 up = Up;
            Vector2 side = new Vector2(up.y, -up.x) * Random.Range(-0.45f, 0.45f) * Scale;
            Fx.Streak(Origin + side + up * Random.Range(0f, 0.5f), up * Random.Range(5f, 8f), 0.45f, new Color(1f, 1f, 1f, 0.35f));
        }

        // ================================================================ Item behaviour (called on the prefab too)

        public override void DrawPreview(BuildPreview preview, ItemData item, Vector2 center, int rot, float alpha)
        {
            Vector2 up = ItemData.Up(rot);
            Vector2 origin = center + up * 0.3f * item.scale;
            Vector2 side = new Vector2(up.y, -up.x);
            for (int s = -2; s <= 2; s++)
                preview.Path(BuildPreview.Ray(origin + side * 0.2f * item.scale * s, up, C.fanRange), BuildPreview.InfoColor(alpha), 0.45f, 0.8f);
        }

        public override float BotPlacementScore(BotPlacementQuery q, ItemData item, Vector2 center, int rot)
            => q.Traffic(center + ItemData.Up(rot) * 2f, 2f) * 0.5f;
    }
}
