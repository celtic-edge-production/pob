using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Grille de pose, plus fine que les tuiles du décor : <see cref="Sub"/> × <see cref="Sub"/> cases de pose par tuile,
    /// alignées sur elles. Les objets posés (Placeable.Cell, empreintes) sont en cases de pose ;
    /// le décor (ArenaMap), la démolition et la navigation des bots restent en tuiles.
    /// </summary>
    public static class BuildGrid
    {
        /// <summary>Cases de pose par côté de tuile (1 = une case de pose par tuile ; 2 = demi-tuile, essayé puis abandonné au profit de cartes plus grandes).</summary>
        public const int Sub = 1;
        /// <summary>Côté d'une case de pose, en unités monde (une tuile = 1).</summary>
        public const float Size = 1f / Sub;

        static ArenaMap A => ArenaMap.Instance;
        static Vector2 Origin => A != null ? A.origin : Vector2.zero;

        static int FloorDiv(int v) => v >= 0 ? v / Sub : -((-v + Sub - 1) / Sub);

        /// <summary>Tuile du décor qui contient la case de pose.</summary>
        public static Vector2Int Tile(Vector2Int c) => new Vector2Int(FloorDiv(c.x), FloorDiv(c.y));
        /// <summary>Case de pose en bas à gauche d'une tuile.</summary>
        public static Vector2Int FromTile(Vector2Int t) => t * Sub;
        /// <summary>Rangée de la case dans sa tuile (0 = bas, Sub-1 = haut).</summary>
        public static int RowInTile(Vector2Int c) => c.y - FloorDiv(c.y) * Sub;

        public static Vector2 Corner(Vector2Int c) => Origin + new Vector2(c.x, c.y) * Size;
        public static Vector2 Center(Vector2Int c) => Corner(c) + Vector2.one * (Size * 0.5f);
        /// <summary>Centre monde d'une empreinte posée à <paramref name="cell"/> (coin bas-gauche).</summary>
        public static Vector2 FootprintCenter(Vector2Int cell, Vector2Int fp) => Corner(cell) + new Vector2(fp.x, fp.y) * (Size * 0.5f);

        public static Vector2Int WorldToCell(Vector2 w)
        {
            Vector2 l = (w - Origin) / Size;
            return new Vector2Int(Mathf.FloorToInt(l.x), Mathf.FloorToInt(l.y));
        }

        public static bool InBounds(Vector2Int c) => A != null && A.InBounds(Tile(c));
        /// <summary>Case libre pour poser (même règles que la tuile qui la contient : ni décor, ni bord, ni spawn).</summary>
        public static bool IsBuildable(Vector2Int c) => A != null && A.IsBuildable(Tile(c));

        /// <summary>Cases de pose couvertes par un rectangle de tuiles.</summary>
        public static RectInt TilesToCells(RectInt tiles) => new RectInt(tiles.x * Sub, tiles.y * Sub, tiles.width * Sub, tiles.height * Sub);
    }
}
