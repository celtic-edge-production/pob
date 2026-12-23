using System.Collections.Generic;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Build phase previews, drawn with a pool of dots: where an item will act (each item draws its own, see
    /// <see cref="Placeable.DrawPreview"/>) and what a demolition bomb will take away. Owned by <see cref="BuildView"/>.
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

        /// <summary>Shows where the item will act: the demolition area for a tool, the item's own preview otherwise.</summary>
        public void Draw(ItemData item, Vector2 center, int rot, float alpha)
        {
            if (item == null) return;
            if (item.isTool) { DrawDemolition(item, center, alpha); return; }
            item.Behaviour?.DrawPreview(this, item, center, rot, alpha);
        }

        /// <summary>Colour of a trap's preview (where it hurts).</summary>
        public static Color TrapColor(float alpha) => new Color(1f, 0.45f, 0.35f, alpha);

        /// <summary>Colour of an obstacle's or bonus's preview (where it sends you).</summary>
        public static Color InfoColor(float alpha) => new Color(0.55f, 0.85f, 1f, alpha);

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

        public void Dot(Vector2 p, Color c, float scale = 1f, Sprite sprite = null, float angle = 0f)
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
        public void Path(List<Vector2> pts, Color c, float spacing = 0.3f, float scale = 0.9f)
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
        public static List<Vector2> Ballistic(Vector2 p, Vector2 v, System.Func<Vector2, Vector2> gravity, float maxTime = 2.2f)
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

        public static List<Vector2> Ray(Vector2 from, Vector2 dir, float max)
        {
            var hit = Physics2D.Raycast(from, dir, max, Layers.WallMask);
            return new List<Vector2> { from, hit.collider != null ? hit.point : from + dir * max };
        }
    }
}
