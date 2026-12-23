using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Build grid, finer than the scenery tiles: <see cref="Sub"/> × <see cref="Sub"/> build cells per tile,
    /// aligned on them. Placed items (Placeable.Cell, footprints) are in build cells;
    /// the scenery (ArenaMap), demolition and bot navigation stay in tiles.
    /// </summary>
    public static class BuildGrid
    {
        /// <summary>Build cells per tile side (1 = one build cell per tile; 2 = half tile, tried then dropped for bigger maps).</summary>
        public const int Sub = 1;
        /// <summary>Side of a build cell, in world units (a tile = 1).</summary>
        public const float Size = 1f / Sub;

        static ArenaMap A => ArenaMap.Instance;
        static Vector2 Origin => A != null ? A.origin : Vector2.zero;

        static int FloorDiv(int v) => v >= 0 ? v / Sub : -((-v + Sub - 1) / Sub);

        /// <summary>Scenery tile containing the build cell.</summary>
        public static Vector2Int Tile(Vector2Int c) => new Vector2Int(FloorDiv(c.x), FloorDiv(c.y));
        /// <summary>Bottom-left build cell of a tile.</summary>
        public static Vector2Int FromTile(Vector2Int t) => t * Sub;
        /// <summary>Row of the cell within its tile (0 = bottom, Sub-1 = top).</summary>
        public static int RowInTile(Vector2Int c) => c.y - FloorDiv(c.y) * Sub;

        public static Vector2 Corner(Vector2Int c) => Origin + new Vector2(c.x, c.y) * Size;
        public static Vector2 Center(Vector2Int c) => Corner(c) + Vector2.one * (Size * 0.5f);
        /// <summary>World centre of a footprint placed at <paramref name="cell"/> (bottom-left corner).</summary>
        public static Vector2 FootprintCenter(Vector2Int cell, Vector2Int fp) => Corner(cell) + new Vector2(fp.x, fp.y) * (Size * 0.5f);

        public static Vector2Int WorldToCell(Vector2 w)
        {
            Vector2 l = (w - Origin) / Size;
            return new Vector2Int(Mathf.FloorToInt(l.x), Mathf.FloorToInt(l.y));
        }

        public static bool InBounds(Vector2Int c) => A != null && A.InBounds(Tile(c));
        /// <summary>Free cell to build on (same rules as its tile: no scenery, no edge, no spawn).</summary>
        public static bool IsBuildable(Vector2Int c) => A != null && A.IsBuildable(Tile(c));

        /// <summary>Build cells covered by a rectangle of tiles.</summary>
        public static RectInt TilesToCells(RectInt tiles) => new RectInt(tiles.x * Sub, tiles.y * Sub, tiles.width * Sub, tiles.height * Sub);
    }
}
