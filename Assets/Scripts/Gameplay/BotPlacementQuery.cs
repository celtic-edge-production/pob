using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// What a bot can ask about a spot while choosing where to place its item. Each item scores the spot for
    /// itself (<see cref="Placeable.BotPlacementScore"/>), from these questions.
    /// </summary>
    public sealed class BotPlacementQuery
    {
        /// <summary>Score of a spot the item must never take.</summary>
        public const float Never = -100f;

        public readonly ArenaMap Arena;

        public BotPlacementQuery(ArenaMap arena) { Arena = arena; }

        /// <summary>How many standing cells of the bots' graph lie within <paramref name="radius"/>: where players go.</summary>
        public int Traffic(Vector2 center, float radius)
        {
            int n = 0;
            float r2 = radius * radius;
            foreach (int i in BotNav.Nodes)
                if ((BotNav.FeetOf(i) + new Vector2(0, 0.4f) - center).sqrMagnitude <= r2) n++;
            return n;
        }

        public bool SolidAt(Vector2 p) => Physics2D.OverlapPoint(p, Layers.SolidMask) != null || Arena.IsSolid(Arena.WorldToCell(p));

        /// <summary>Something solid right behind the item (its back, opposite to its "up").</summary>
        public bool Backed(ItemData item, Vector2 center, int rot) => SolidAt(center - ItemData.Up(rot) * Reach(item));

        /// <summary>Something solid right under the item.</summary>
        public bool OnFloor(ItemData item, Vector2 center) => SolidAt(center + Vector2.down * Reach(item));

        // from the centre to just behind the item
        static float Reach(ItemData item) => item.scale * 0.5f + 0.25f;
    }
}
