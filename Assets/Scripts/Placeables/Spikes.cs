using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>Spikes: -1 heart and knockback on contact. The placer gets the points if it is the killing blow.</summary>
    public class Spikes : Placeable
    {
        public override void OnLocalPlayerTouch(PlayerState player, Collider2D collider)
        {
            if (!Playing) return;
            // knockback in the spikes' direction
            Vector2 from = (Vector2)transform.position - (Vector2)(transform.up * 0.6f * Scale);
            player.LocalHit(from, this);
        }

        // ================================================================ Item behaviour (called on the prefab too)

        public override Vector2Int? SupportSide(int rot) => Vector2Int.zero - ToCell(ItemData.Up(rot));
        public override bool RidesPlatforms => true;

        // only against a surface (ground, wall, ceiling, placed block, moving platform)
        public override bool PlacementAllowed(ItemData item, Vector2Int cell, int rot, Vector2 center)
        {
            var up = ToCell(ItemData.Up(rot));
            return PlacementRules.IsSurface(cell - up, up);
        }

        // arrow under the spikes: the surface they stick to
        public override void DrawPreview(BuildPreview preview, ItemData item, Vector2 center, int rot, float alpha)
            => preview.Dot(center - ItemData.Up(rot) * 0.62f * item.scale, new Color(1f, 0.9f, 0.4f, alpha), Mathf.Max(0.7f, item.scale), Db.fx.arrow, item.Angle(rot));

        public override void MarkDanger() => BotNav.Stamp(Center, 0.6f + 0.5f * Scale, 10f);

        public override float BotPlacementScore(BotPlacementQuery q, ItemData item, Vector2 center, int rot)
            => q.Backed(item, center, rot) ? q.Traffic(center, 1.6f) * 2f : BotPlacementQuery.Never;
    }
}
