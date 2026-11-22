using UnityEngine;

namespace PirateBomb
{
    /// <summary>Pics : -1 cœur et recul au contact. Le poseur gagne les points si c'est le coup fatal.</summary>
    public class Spikes : Placeable
    {
        public override void OnLocalPlayerTouch(PlayerState player, Collider2D collider)
        {
            if (!Playing) return;
            // recul dans la direction des pointes
            Vector2 from = (Vector2)transform.position - (Vector2)(transform.up * 0.6f * Scale);
            player.LocalHit(from, Owner.Value);
        }
    }
}
