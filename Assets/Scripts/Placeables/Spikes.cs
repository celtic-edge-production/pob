using UnityEngine;

namespace PirateBomb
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
    }
}