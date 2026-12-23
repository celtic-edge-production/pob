using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Pendulum: thin beam (passable from below, you can stand on it) with a ball on a chain swinging below
    /// (server clock). The ball hurts, knocks the bomb away and bounces cannon balls.
    /// </summary>
    public class Pendulum : Placeable
    {
        public static readonly System.Collections.Generic.List<Pendulum> AllPendulums = new System.Collections.Generic.List<Pendulum>();
        public Transform ball;
        /// <summary>Ball radius in item cells (times the scale).</summary>
        public const float BallRadius = 0.42f;
        float Radius => BallRadius * Scale;
        /// <summary>Chain length (world), proportional to the item's size.</summary>
        public static float LengthFor(float scale) => C.pendulumChain * scale;
        float Length => LengthFor(Scale);
        SpriteRenderer[] _links;
        float _bump;

        protected override void OnPlacedDespawn() => AllPendulums.Remove(this);

        /// <summary>Chain anchor (ring under the beam, at the top of the cell) for a cell centred on <paramref name="center"/>.</summary>
        public static Vector2 AnchorOf(Vector2 center, float scale) => center + Vector2.up * 0.15f * scale;

        Vector2 Anchor => AnchorOf(transform.position, Scale);

        float Angle(double t) => C.pendulumAngle * Mathf.Sin((float)t * C.pendulumSpeed + Seed);

        /// <summary>Ball position at a time (server clock): the same on every peer.</summary>
        public Vector2 BallPosition(double t)
        {
            Vector2 dir = Quaternion.Euler(0, 0, Angle(t)) * Vector2.down;
            return Anchor + dir * Length;
        }

        /// <summary>Ball velocity (derived from the angle), to knock the bomb and cannon balls away.</summary>
        public Vector2 BallVelocity(double t)
        {
            float w = C.pendulumAngle * Mathf.Deg2Rad * C.pendulumSpeed * Mathf.Cos((float)t * C.pendulumSpeed + Seed);
            Vector2 dir = Quaternion.Euler(0, 0, Angle(t)) * Vector2.down;
            Vector2 tangent = new Vector2(-dir.y, dir.x);
            return tangent * w * Length;
        }

        /// <summary>Pendulum whose ball touches this point (radius added to the ball's).</summary>
        public static Pendulum BallAt(Vector2 p, float radius, out Vector2 ballPos)
        {
            ballPos = default;
            foreach (var pen in AllPendulums)
            {
                if (pen == null) continue;
                Vector2 bp = pen.BallPosition(Now);
                if (Vector2.Distance(bp, p) < pen.Radius + radius) { ballPos = bp; return pen; }
            }
            return null;
        }

        protected override void OnPlacedSpawn()
        {
            AllPendulums.Add(this);
            _links = new SpriteRenderer[5];
            for (int i = 0; i < _links.Length; i++)
            {
                var go = new GameObject("link");
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = Db.fx.chainLink;
                sr.sortingOrder = 4;
                go.transform.localScale = Vector3.one * 0.55f;
                _links[i] = sr;
            }
        }

        protected override void Update()
        {
            base.Update();
            if (ball == null || _links == null) return;
            float angle = Angle(Now);
            Vector2 anchor = Anchor;
            Vector2 ballPos = BallPosition(Now);
            ball.position = ballPos;
            ball.rotation = Quaternion.Euler(0, 0, angle);
            for (int i = 0; i < _links.Length; i++)
            {
                float t = (i + 0.5f) / _links.Length;
                _links[i].transform.position = Vector2.Lerp(anchor, ballPos, t);
                _links[i].transform.rotation = Quaternion.Euler(0, 0, angle);
            }

            if ((_bump -= Time.deltaTime) <= 0f) { _bump = 0.1f; Prop.Blast(ballPos, 0.8f * Scale + 0.2f, 3.5f); }

            if (!Playing) return;
            foreach (var local in PlayerState.Simulated)
                if (local != null && !local.Dead.Value && Vector2.Distance(local.BodyCenter, ballPos) < Radius + 0.2f)
                    local.LocalHit(ballPos, this, 14f);
        }

        // ================================================================ Item behaviour (called on the prefab too)

        public override bool PlacementAllowed(ItemData item, Vector2Int cell, int rot, Vector2 center)
            => PlacementRules.PendulumArcFree(ArenaMap.Instance, center, item.scale);

        public override void DrawPreview(BuildPreview preview, ItemData item, Vector2 center, int rot, float alpha)
        {
            var pts = new System.Collections.Generic.List<Vector2>();
            Vector2 anchor = AnchorOf(center, item.scale);
            float len = LengthFor(item.scale);
            for (float a = -C.pendulumAngle; a <= C.pendulumAngle + 0.01f; a += 4f)
                pts.Add(anchor + (Vector2)(Quaternion.Euler(0, 0, a) * Vector2.down) * len);
            preview.Path(pts, BuildPreview.TrapColor(alpha), 0.3f);
        }

        public override void MarkDanger()
        {
            double now = PlayerState.Now;
            for (int k = 0; k < 24; k++) BotNav.Stamp(BallPosition(now + k * 0.15), 0.9f, 7f);
        }

        public override float BotPlacementScore(BotPlacementQuery q, ItemData item, Vector2 center, int rot)
            => q.Traffic(center + Vector2.down * LengthFor(item.scale) * 0.8f, 2.2f) * 1.5f;
    }
}
