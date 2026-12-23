using System.Collections.Generic;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Moving platform (passable from below): back and forth horizontally (rotation 0/2) or vertically (1/3),
    /// set on the server clock so the same for everyone. Players standing on it are carried,
    /// and items stuck on it (spikes, keg, door...) or stuck to the honey covering it follow its movement.
    /// </summary>
    public class MovingPlatform : Placeable
    {
        public static readonly List<MovingPlatform> AllPlatforms = new List<MovingPlatform>();

        public Rigidbody2D mover;
        public Vector2 Velocity { get; private set; }
        /// <summary>Current offset of the platform from where it was placed.</summary>
        public Vector2 Offset => mover != null ? (Vector2)mover.transform.position - (Vector2)transform.position : Vector2.zero;

        Vector2 _last;
        bool _init;

        Vector2 Axis => (Rot.Value & 1) == 0 ? Vector2.right : Vector2.up;
        float Sign => Rot.Value >= 2 ? -1f : 1f;

        protected override void OnPlacedSpawn() { AllPlatforms.Add(this); Attachments.Dirty(); }
        protected override void OnPlacedDespawn() { AllPlatforms.Remove(this); Attachments.Dirty(); }

        Vector2 TargetPosition()
        {
            float off = Mathf.Sin((float)Now * C.platformSpeed + Seed) * C.platformTravel * Sign;
            return (Vector2)transform.position + Axis * off;
        }

        void FixedUpdate()
        {
            if (mover == null || !IsSpawned) return;
            Vector2 target = TargetPosition();
            if (!_init) { _init = true; _last = target; mover.position = target; }
            mover.MovePosition(target);
            Velocity = (target - _last) / Mathf.Max(Time.fixedDeltaTime, 0.0001f);
            _last = target;
        }

        /// <summary>Does this platform take (where it was placed) the given cell?</summary>
        public bool Covers(Vector2Int c)
        {
            var item = Item;
            if (item == null) return false;
            var fp = item.Footprint(Rot.Value);
            return c.x >= CellX.Value && c.x < CellX.Value + fp.x && c.y >= CellY.Value && c.y < CellY.Value + fp.y;
        }

        // ================================================================ Item behaviour (called on the prefab too)

        public override void DrawPreview(BuildPreview preview, ItemData item, Vector2 center, int rot, float alpha)
        {
            Vector2 axis = (rot & 1) == 0 ? Vector2.right : Vector2.up;
            float sign = rot >= 2 ? -1f : 1f;
            preview.Path(new List<Vector2> { center - axis * C.platformTravel * sign, center + axis * C.platformTravel * sign }, BuildPreview.InfoColor(alpha), 0.3f, 0.8f);
        }
    }

    /// <summary>
    /// Who is carried by which moving platform. Computed the same way on every peer from the cells:
    /// an item follows a platform if its support (spikes' back, a keg's floor...) is on the platform,
    /// on an item already following it, or if it is stuck to honey on a carried block (except flasks and coins).
    /// </summary>
    public static class Attachments
    {
        static bool _dirty = true;
        static int _sig;

        public static void Dirty() => _dirty = true;

        static int Signature()
        {
            int s = Placeable.All.Count * 7919;
            foreach (var p in Placeable.All) if (p != null) s = s * 31 + p.CellX.Value * 17 + p.CellY.Value * 7 + p.Rot.Value;
            return s;
        }

        static bool Contains(Placeable p, Vector2Int c)
        {
            var item = p.Item;
            if (item == null || item.overlay) return p.Cell == c && item != null && item.overlay;
            var fp = item.Footprint(p.Rot.Value);
            return c.x >= p.CellX.Value && c.x < p.CellX.Value + fp.x && c.y >= p.CellY.Value && c.y < p.CellY.Value + fp.y;
        }

        /// <summary>Cell(s) holding the item in place.</summary>
        static IEnumerable<Vector2Int> Supports(Placeable p)
        {
            var item = p.Item;
            if (item == null) yield break;
            if (item.overlay) { yield return p.Cell; yield break; }   // the honey is inside the block carrying it
            var side = p.SupportSide(p.Rot.Value);
            if (side == null || !p.RidesPlatforms) yield break;
            // every cell outside the item that one of its cells holds on to (spikes' back, the floor under a keg...)
            var fp = item.Footprint(p.Rot.Value);
            for (int x = 0; x < fp.x; x++)
                for (int y = 0; y < fp.y; y++)
                {
                    var c = new Vector2Int(p.CellX.Value + x, p.CellY.Value + y) + side.Value;
                    bool inside = c.x >= p.CellX.Value && c.x < p.CellX.Value + fp.x && c.y >= p.CellY.Value && c.y < p.CellY.Value + fp.y;
                    if (!inside) yield return c;
                }
        }

        public static void Refresh()
        {
            int sig = Signature();
            if (!_dirty && sig == _sig) return;
            _dirty = false;
            _sig = sig;
            foreach (var p in Placeable.All) if (p != null) p.Carrier = null;
            if (MovingPlatform.AllPlatforms.Count == 0) return;

            var honey = new List<Placeable>();
            foreach (var p in Placeable.All) if (p != null && p.Item != null && p.Item.overlay) honey.Add(p);

            for (int pass = 0; pass < 6; pass++)
            {
                bool changed = false;
                foreach (var p in Placeable.All)
                {
                    if (p == null || p.Carrier != null || p is MovingPlatform || p.Item == null) continue;
                    MovingPlatform carrier = null;
                    foreach (var s in Supports(p)) { carrier = CarrierAt(s); if (carrier != null) break; }
                    // stuck to the honey of a carried block (bonuses do not stick)
                    if (carrier == null && p.Item.category != ItemCategory.Bonus && !p.Item.overlay)
                        foreach (var h in honey)
                        {
                            if (h.Carrier == null && CarrierAt(h.Cell) == null) continue;
                            Vector2 u = ItemData.Up(h.Rot.Value);
                            var front = h.Cell + new Vector2Int(Mathf.RoundToInt(u.x), Mathf.RoundToInt(u.y));
                            if (!Contains(p, front)) continue;
                            carrier = h.Carrier != null ? h.Carrier : CarrierAt(h.Cell);
                            break;
                        }
                    if (carrier == null) continue;
                    p.Carrier = carrier;
                    changed = true;
                }
                if (!changed) break;
            }
        }

        static MovingPlatform CarrierAt(Vector2Int c)
        {
            foreach (var m in MovingPlatform.AllPlatforms) if (m != null && m.Covers(c)) return m;
            foreach (var p in Placeable.All)
                if (p != null && p.Carrier != null && !(p.Item != null && p.Item.overlay) && Contains(p, c)) return p.Carrier;
            return null;
        }
    }
}