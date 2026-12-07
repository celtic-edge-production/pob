using System.Collections.Generic;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Where an item may go, and what a demolition bomb takes away. Same answer on every peer: the local player's
    /// ghost, the bots and the server's final check all ask here.
    /// </summary>
    public static class PlacementRules
    {
        static GameConfig C => GameDatabase.Config;

        public static bool CanPlace(ItemData item, Vector2Int cell, int rot)
        {
            var arena = ArenaMap.Instance;
            if (arena == null || item == null) return false;
            if (item.isTool) return true;
            Vector2 up = ItemData.Up(rot);
            var upI = new Vector2Int(Mathf.RoundToInt(up.x), Mathf.RoundToInt(up.y));

            // honey: goes INSIDE a block, on one of its faces, which must open on a free cell
            if (item.overlay)
            {
                if (!IsSurface(cell, upI) || !BuildGrid.InBounds(cell + upI) || IsSurface(cell + upI)) return false;
                foreach (var pl in Placeable.All)
                    if (pl != null && pl.Item == item && pl.Cell == cell && pl.Rot.Value == rot) return false;
                return true;
            }

            var fp = item.Footprint(rot);
            for (int x = 0; x < fp.x; x++)
                for (int y = 0; y < fp.y; y++)
                {
                    var c = new Vector2Int(cell.x + x, cell.y + y);
                    if (!BuildGrid.IsBuildable(c) || Placeable.Occupies(c)) return false;
                }

            switch (item.id)
            {
                case "spikes":
                    // only against a surface (ground, wall, ceiling, placed block, moving platform)
                    return IsSurface(cell - upI, upI);
                case "pendulum":
                    return PendulumArcFree(arena, BuildGrid.FootprintCenter(cell, fp), item.scale);
            }
            return true;
        }

        /// <summary>
        /// A full build cell something can stick to: scenery, placed block or platform (moving ones included).
        /// <paramref name="face"/>: the side the item sticks on (up = standing on it). A pass-through platform of
        /// the scenery is a surface only from above its plank (top row of the tile); zero = any side.
        /// </summary>
        public static bool IsSurface(Vector2Int c, Vector2Int face = default)
        {
            var arena = ArenaMap.Instance;
            if (arena == null || !BuildGrid.InBounds(c)) return false;
            var tile = BuildGrid.Tile(c);
            if (arena.IsSolid(tile)) return true;
            if (arena.IsOneWay(tile))
                return face == Vector2Int.zero || (face == Vector2Int.up && BuildGrid.RowInTile(c) == BuildGrid.Sub - 1);
            foreach (var pl in Placeable.All)
            {
                if (pl == null || pl.Item == null || pl.Item.overlay || !pl.Item.isSurface) continue;
                var fp = pl.Item.Footprint(pl.Rot.Value);
                var o = pl.Cell;
                if (c.x >= o.x && c.x < o.x + fp.x && c.y >= o.y && c.y < o.y + fp.y) return true;
            }
            return false;
        }

        /// <summary>The pendulum's ball must swing without touching the scenery or a spawn point.</summary>
        public static bool PendulumArcFree(ArenaMap arena, Vector2 center, float scale)
        {
            Vector2 anchor = Pendulum.AnchorOf(center, scale);
            float len = Pendulum.LengthFor(scale);
            for (float a = -C.pendulumAngle; a <= C.pendulumAngle + 0.01f; a += 5f)
            {
                Vector2 p = anchor + (Vector2)(Quaternion.Euler(0, 0, a) * Vector2.down) * len;
                var cell = arena.WorldToCell(p);
                if (!arena.InBounds(cell) || arena.IsSolid(cell) || arena.IsOneWay(cell)) return false;
                if (Physics2D.OverlapCircle(p, Pendulum.BallRadius * scale * 0.8f, Layers.SolidMask) != null) return false;
                foreach (var sc in arena.SpawnCells)
                    if (Vector2.Distance(arena.CellCenter(sc), p) < 1.3f) return false;
            }
            return true;
        }

        /// <summary>Anchor cell (bottom left) so that the item is centred on the cursor.</summary>
        public static Vector2Int AnchorFor(ItemData item, Vector2 cursor, int rot)
        {
            var fp = item != null ? item.Footprint(rot) : Vector2Int.one;
            Vector2 local = (cursor - ArenaMap.Instance.origin) / BuildGrid.Size - new Vector2(fp.x, fp.y) * 0.5f;
            return new Vector2Int(Mathf.RoundToInt(local.x), Mathf.RoundToInt(local.y));
        }

        // ================================================================ Demolition

        /// <summary>Square area (<paramref name="size"/> tiles a side) of a demolition bomb, centred on the aimed tile.</summary>
        public static RectInt DemolitionArea(Vector2 pos, int size)
        {
            var arena = ArenaMap.Instance;
            var c0 = arena != null ? arena.WorldToCell(pos) : Vector2Int.zero;
            int h = Mathf.Max(0, size - 1) / 2;
            return new RectInt(c0.x - h, c0.y - h, Mathf.Max(1, size), Mathf.Max(1, size));
        }

        /// <summary>Scenery tiles a demolition bomb would destroy (preview and server).</summary>
        public static List<Vector2Int> DemolitionCells(Vector2 pos, int size)
        {
            var res = new List<Vector2Int>();
            var arena = ArenaMap.Instance;
            if (arena == null) return res;
            var area = DemolitionArea(pos, size);
            for (int x = area.xMin; x < area.xMax; x++)
                for (int y = area.yMin; y < area.yMax; y++)
                {
                    var c = new Vector2Int(x, y);
                    if (arena.IsDestructible(c)) res.Add(c);
                }
            return res;
        }

        /// <summary>Does the item touch the demolition <paramref name="area"/> (in tiles)?</summary>
        public static bool InDemolition(Placeable pl, RectInt area)
        {
            if (pl == null || pl.Item == null) return false;
            var fp = pl.Item.Footprint(pl.Rot.Value);
            if (pl.Item.overlay) fp = Vector2Int.one;
            var r = new RectInt(pl.CellX.Value, pl.CellY.Value, fp.x, fp.y);
            return r.Overlaps(BuildGrid.TilesToCells(area));
        }

        /// <summary>
        /// Side an item is stuck to (spikes, spring: against their back; puddle, keg, potions, door: standing on the
        /// ground; pendulum: hanging from the ceiling). Null: the item holds by itself (crate, plank, cannon...).
        /// </summary>
        public static Vector2Int? SupportDirection(Placeable pl)
        {
            var item = pl.Item;
            if (item == null) return null;
            switch (item.id)
            {
                case "spikes":
                {
                    Vector2 up = ItemData.Up(pl.Rot.Value);
                    return new Vector2Int(-Mathf.RoundToInt(up.x), -Mathf.RoundToInt(up.y));
                }
                case "puddle":
                    return Vector2Int.zero; // honey is INSIDE the block carrying it
                case "keg":
                case "potion_heal":
                case "coin":
                case "door":
                    return Vector2Int.down;
                default:
                    return null;
            }
        }
    }
}
