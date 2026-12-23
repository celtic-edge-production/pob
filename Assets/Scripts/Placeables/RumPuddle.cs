using System.Collections.Generic;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Rum honey (like Ultimate Chicken Horse's honey): coats one face of a block (4 orientations),
    /// takes no cell. A player touching the coated face is slowed (on the ground as against a wall).
    /// Whatever is placed against the coated face of a block carried by a moving platform follows the platform.
    /// </summary>
    public class RumPuddle : Placeable
    {
        static readonly List<RumPuddle> AllPuddles = new List<RumPuddle>();
        const float Depth = 0.28f; // thickness of the sticky zone (world)
        float _bubble;

        protected override void OnPlacedSpawn() => AllPuddles.Add(this);
        protected override void OnPlacedDespawn() => AllPuddles.Remove(this);

        /// <summary>"Sticky" zone in front of the coated face (world).</summary>
        public Rect Zone
        {
            get
            {
                Vector2 up = Up;
                float w = Scale; // width of the coated face
                Vector2 c = (Vector2)transform.position + up * (0.5f * w + Depth * 0.5f);
                Vector2 size = new Vector2(Mathf.Abs(up.x) * Depth + Mathf.Abs(up.y) * w, Mathf.Abs(up.y) * Depth + Mathf.Abs(up.x) * w);
                return new Rect(c - size * 0.5f, size);
            }
        }

        /// <summary>Speed multiplier for a player whose collision box is <paramref name="body"/> (1 = normal).</summary>
        public static float SlowAt(Bounds body)
        {
            var r = new Rect((Vector2)body.min - Vector2.one * 0.04f, (Vector2)body.size + Vector2.one * 0.08f);
            foreach (var p in AllPuddles)
                if (p != null && p.Zone.Overlaps(r)) return C.puddleSlow;
            return 1f;
        }

        protected override void Update()
        {
            base.Update();
            if ((_bubble -= Time.deltaTime) > 0f) return;
            _bubble = Random.Range(0.5f, 1.4f);
            Vector2 up = Up;
            Vector2 side = new Vector2(up.y, -up.x) * Random.Range(-0.4f, 0.4f) * Scale;
            Fx.Burst((Vector2)transform.position + up * 0.52f * Scale + side, new Color(1f, 0.78f, 0.25f), 1, 0.8f, 0.05f, 0.45f);
        }

        // ================================================================ Item behaviour (called on the prefab too)

        // honey is INSIDE the block carrying it
        public override Vector2Int? SupportSide(int rot) => Vector2Int.zero;

        // face of the block covered with honey
        public override void DrawPreview(BuildPreview preview, ItemData item, Vector2 center, int rot, float alpha)
            => preview.Dot(center + ItemData.Up(rot) * (0.5f * item.scale + 0.2f), new Color(1f, 0.75f, 0.2f, alpha), Mathf.Max(0.7f, item.scale), Db.fx.arrow, item.Angle(rot) + 180f);

        public override void MarkDanger() => BotNav.Stamp(Center + Up * 0.6f * Scale, 0.7f, 1f);

        // honey is inside the block: aim at a face people walk on
        public override float BotPlacementScore(BotPlacementQuery q, ItemData item, Vector2 center, int rot)
            => q.Traffic(center + ItemData.Up(rot) * 0.7f, 1.2f) * 1.1f;
    }
}
