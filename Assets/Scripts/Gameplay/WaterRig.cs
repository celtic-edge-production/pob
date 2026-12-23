using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Foreground water: follows the arena's water level (the Archipel's tide).
    /// Lives in its own file: Unity only links a component saved in a scene to a script file of the same name.
    /// </summary>
    public class WaterRig : MonoBehaviour
    {
        [Tooltip("Décalage entre la surface logique et le haut du sprite des vagues (u).")]
        public float surfaceOffset = 0.2f;

        void LateUpdate()
        {
            var arena = ArenaMap.Instance;
            if (arena == null || !arena.HasWater) return;
            var p = transform.position;
            p.y = arena.WaterSurface + surfaceOffset;
            transform.position = p;
        }
    }
}
