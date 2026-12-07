using System.Collections.Generic;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Build phase previews, drawn with a pool of dots: where an item will act (cannon ball, saw run, pendulum arc,
    /// fan blast, spring jump...) and what a demolition bomb will take away. Owned by <see cref="BuildView"/>.
    /// Call <see cref="BeginFrame"/>, draw, then <see cref="EndFrame"/> to hide the dots left unused.
    /// </summary>
    public class BuildPreview
    {
        static GameConfig C => GameDatabase.Config;
        static GameDatabase Db => GameDatabase.I;

        readonly Transform _parent;
        readonly List<SpriteRenderer> _dots = new List<SpriteRenderer>();
        int _dotIndex;

        public BuildPreview(Transform parent) => _parent = parent;

        public void BeginFrame() => _dotIndex = 0;

        public void EndFrame()
        {
            for (int i = _dotIndex; i < _dots.Count; i++) if (_dots[i] && _dots[i].enabled) _dots[i].enabled = false;
        }

        public void Clear()
        {
            foreach (var d in _dots) if (d) Object.Destroy(d.gameObject);
            _dots.Clear();
            _dotIndex = 0;
        }

        /// <summary>Shows where the item will act.</summary>
        public void Draw(ItemData item, Vector2 center, int rot, float alpha)
        {
            if (item == null) return;
            Quaternion q = Quaternion.Euler(0, 0, item.Angle(rot));
            Vector2 up = ItemData.Up(rot);
            Color trap = new Color(1f, 0.45f, 0.35f, alpha), info = new Color(0.55f, 0.85f, 1f, alpha);
            switch (item.id)
            {
                case "cannon":
                {
                    // same simulation as the real ball: fans' wind, whales' suction and spitting
                    Vector2 dir = q * Vector3.left;
                    var paths = CannonBall.Simulate(center + dir * 0.6f * item.scale, dir * C.cannonBallSpeed);
                    for (int i = 0; i < paths.Count; i++) Path(paths[i], trap, 0.35f, i == 0 ? 0.9f : 0.75f);
                    break;
                }
                case "spikes":
                {
                    // arrow under the spikes: the surface they stick to
                    Dot(center - up * 0.62f * item.scale, new Color(1f, 0.9f, 0.4f, alpha), Mathf.Max(0.7f, item.scale), Db.fx.arrow, item.Angle(rot));
                    break;
                }
                case "puddle":
                {
                    // face of the block covered with honey
                    Dot(center + up * (0.5f * item.scale + 0.2f), new Color(1f, 0.75f, 0.2f, alpha), Mathf.Max(0.7f, item.scale), Db.fx.arrow, item.Angle(rot) + 180f);
                    break;
                }
                case "pendulum":
                {
                    var pts = new List<Vector2>();
                    Vector2 anchor = Pendulum.AnchorOf(center, item.scale);
                    float len = Pendulum.LengthFor(item.scale);
                    for (float a = -C.pendulumAngle; a <= C.pendulumAngle + 0.01f; a += 4f)
                        pts.Add(anchor + (Vector2)(Quaternion.Euler(0, 0, a) * Vector2.down) * len);
                    Path(pts, trap, 0.3f);
                    break;
                }
                case "fan":
                {
                    Vector2 origin = center + up * 0.3f * item.scale;
                    Vector2 side = new Vector2(up.y, -up.x);
                    for (int s = -2; s <= 2; s++)
                        Path(Ray(origin + side * 0.2f * item.scale * s, up, C.fanRange), info, 0.45f, 0.8f);
                    break;
                }
                case "spring":
                {
                    Vector2 v = up * C.springSpeed;
                    if (Mathf.Abs(up.x) > 0.5f) v += Vector2.up * C.springSpeed * 0.35f;
                    Path(Ballistic(center + up * 0.3f * item.scale, v, vel => Vector2.down * (vel.y > 0 ? C.gravity : C.gravity * C.fallGravityMult)), info, 0.35f);
                    break;
                }
                case "whale":
                {
                    Vector2 dir = q * Vector3.left;
                    Vector2 mouth = center + dir * 0.35f - (Vector2)(q * Vector3.up) * (Placeable.UpsideDownFix(item, rot) ? -0.15f : 0.15f);
                    Vector2 g = Physics2D.gravity * C.bombGravityScale;
                    Path(Ballistic(mouth + dir * 0.5f, dir * C.whaleSpitSpeed + Vector2.up * 2f, _ => g), info, 0.35f);
                    // suction area
                    var ring = new List<Vector2>();
                    for (int a = 0; a <= 360; a += 10) ring.Add(mouth + new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)) * C.whaleSuckRadius);
                    Path(ring, new Color(0.5f, 0.95f, 0.7f, alpha * 0.6f), 0.4f, 0.55f);
                    break;
                }
                case "door":
                {
                    // link to the partner door (placed), or to the door waiting for one (ghost)
                    Door target = null;
                    bool placed = false;
                    foreach (var d in Door.AllDoors)
                        if (d != null && Vector2.Distance(d.Center, center) < 0.1f) { target = d.PartnerDoor; placed = true; break; }
                    if (!placed)
                        foreach (var d in Door.AllDoors)
                            if (d != null && d.Partner.Value == 0) { target = d; break; }
                    if (target != null) Path(new List<Vector2> { center, target.Center }, info, 0.45f, 0.7f);
                    break;
                }
                case "platform":
                {
                    Vector2 axis = (rot & 1) == 0 ? Vector2.right : Vector2.up;
                    float sign = rot >= 2 ? -1f : 1f;
                    Path(new List<Vector2> { center - axis * C.platformTravel * sign, center + axis * C.platformTravel * sign }, info, 0.3f, 0.8f);
                    break;
                }
                case "keg":
                {
                    var pts = new List<Vector2>();
                    for (int i = 0; i <= 28; i++) pts.Add(center + (Vector2)(Quaternion.Euler(0, 0, i * 360f / 28f) * Vector2.right) * C.kegRadius);
                    Path(pts, trap, 0.4f, 0.7f);
                    break;
                }
                case "demo1":
                case "demo3":
                case "demo5":
                    DrawDemolition(item, center, alpha);
                    break;
            }
        }

        /// <summary>The whole area, then stronger what will really be destroyed.</summary>
        void DrawDemolition(ItemData item, Vector2 center, float alpha)
        {
            var arena = ArenaMap.Instance;
            var area = PlacementRules.DemolitionArea(center, item.size.x);
            for (int x = area.xMin; x < area.xMax; x++)
                for (int y = area.yMin; y < area.yMax; y++)
                    Dot(arena.CellCenter(new Vector2Int(x, y)), new Color(1f, 0.6f, 0.3f, alpha * 0.18f), 8f, Db.white);
            foreach (var c in PlacementRules.DemolitionCells(center, item.size.x))
                Dot(arena.CellCenter(c), new Color(1f, 0.3f, 0.2f, alpha * 0.45f), 8f, Db.white); // white sprite 8 px = 1 tile
            foreach (var pl in Placeable.All)
                if (PlacementRules.InDemolition(pl, area))
                    Dot(pl.Center, new Color(1f, 0.3f, 0.2f, alpha * 0.45f), 8f, Db.white);
        }

        void Dot(Vector2 p, Color c, float scale = 1f, Sprite sprite = null, float angle = 0f)
        {
            if (_dotIndex >= _dots.Count) _dots.Add(BuildView.MakeSprite(_parent, "preview", Db.dot, 148));
            var d = _dots[_dotIndex++];
            d.enabled = true;
            d.sprite = sprite != null ? sprite : Db.dot;
            d.transform.position = p;
            d.transform.rotation = Quaternion.Euler(0, 0, angle);
            d.transform.localScale = Vector3.one * scale;
            d.color = c;
        }

        /// <summary>Evenly spaced dots along a polyline.</summary>
        void Path(List<Vector2> pts, Color c, float spacing = 0.3f, float scale = 0.9f)
        {
            if (pts.Count == 0) return;
            float carry = 0f;
            Dot(pts[0], c, scale);
            for (int i = 1; i < pts.Count; i++)
            {
                Vector2 a = pts[i - 1], b = pts[i];
                float len = Vector2.Distance(a, b);
                float t = spacing - carry;
                while (t <= len) { Dot(Vector2.Lerp(a, b, t / len), c, scale); t += spacing; }
                carry = len - (t - spacing);
            }
        }

        /// <summary>Ballistic simulation up to the first wall.</summary>
        static List<Vector2> Ballistic(Vector2 p, Vector2 v, System.Func<Vector2, Vector2> gravity, float maxTime = 2.2f)
        {
            var pts = new List<Vector2> { p };
            const float dt = 0.02f;
            for (float t = 0; t < maxTime; t += dt)
            {
                v += gravity(v) * dt;
                Vector2 n = p + v * dt;
                var hit = Physics2D.Linecast(p, n, Layers.WallMask);
                if (hit.collider != null) { pts.Add(hit.point); break; }
                p = n;
                pts.Add(p);
            }
            return pts;
        }

        static List<Vector2> Ray(Vector2 from, Vector2 dir, float max)
        {
            var hit = Physics2D.Raycast(from, dir, max, Layers.WallMask);
            return new List<Vector2> { from, hit.collider != null ? hit.point : from + dir * max };
        }
    }
}
