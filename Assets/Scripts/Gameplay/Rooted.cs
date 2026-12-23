using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Scenery planted in a block (palm, flag, grass): it goes away with the block when it is dug out, and comes back with it in the next game.
    /// </summary>
    public class Rooted : MonoBehaviour
    {
        [Tooltip("Bloc sur lequel c'est planté (case de la carte).")]
        public Vector2Int ground;
        [Tooltip("Couleur des débris quand ça tombe.")]
        public Color debris = new Color(0.37f, 0.62f, 0.43f);

        // listens even while hidden: Awake and OnDestroy, not OnEnable
        void Awake() => ArenaMap.SceneryChanged += Refresh;
        void OnDestroy() => ArenaMap.SceneryChanged -= Refresh;

        void Refresh()
        {
            var arena = ArenaMap.Instance;
            if (arena == null) return;
            bool standing = arena.IsSolid(ground);
            if (standing == gameObject.activeSelf) return;
            if (!standing) Fx.Burst((Vector2)transform.position + Vector2.up * 0.5f, debris, 8, 3f);
            gameObject.SetActive(standing);
        }
    }
}
