using System;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>Crate item (obstacle, trap, bonus or tool).</summary>
    [CreateAssetMenu(menuName = "Panic on Board/Item", fileName = "Item")]
    public class ItemData : ScriptableObject
    {
        public string id;
        public string displayName;
        [TextArea] public string description;
        /// <summary>Shown to the player: the texts "item." + id, else the ones of this asset.</summary>
        public string Name => Loc.Or("item." + id, displayName);
        public string Description => Loc.Or("item." + id + ".desc", description);
        public ItemCategory category;
        public Sprite icon;
        public GameObject prefab;
        [Tooltip("Taille du dessin en « cases d'objet » (rotation 0). Outils : côté de la zone, en tuiles.")]
        public Vector2Int size = Vector2Int.one;
        [Tooltip("Taille monde d'une case d'objet : 1 = une tuile (par défaut) ; 0,5 = demi-tuile si la grille de pose est subdivisée (BuildGrid.Sub = 2).")]
        public float scale = 1f;
        public RotationMode rotation = RotationMode.None;
        [Tooltip("Faux : la rotation change le comportement (axe de déplacement) mais pas l'orientation du sprite.")]
        public bool rotateVisual = true;
        [Tooltip("Probabilité relative d'apparaître dans la caisse.")]
        public float weight = 1f;
        [Tooltip("Outil : ne s'ancre pas sur la grille (ex. pétard).")]
        public bool isTool;
        [Tooltip("Sprite orienté vers le côté (canon, baleine) : tourné à 180°, il est retourné au lieu d'être à l'envers.")]
        public bool facesSideways;
        [Tooltip("Couche posée sur la face d'un bloc (miel) : n'occupe aucune case, d'autres objets peuvent se poser devant.")]
        public bool overlay;
        [Tooltip("Bloc sur lequel on peut coller pics, miel... (caisse, mur, planche, plateforme, socle de scie, de pendule, de ressort...).")]
        public bool isSurface;

        [NonSerialized] Placeable _behaviour;

        /// <summary>
        /// The <see cref="Placeable"/> on the item's prefab: what the item does (placing rules, preview, bots).
        /// Null for tools, which have no prefab.
        /// </summary>
        public Placeable Behaviour
        {
            get
            {
                if (_behaviour == null && prefab != null) _behaviour = prefab.GetComponent<Placeable>();
                return _behaviour;
            }
        }

        /// <summary>Number of orientations offered by R.</summary>
        public int RotationCount => rotation == RotationMode.Eight ? 8 : rotation == RotationMode.Four ? 4 : rotation == RotationMode.Flip ? 2 : 1;

        /// <summary>Angle (degrees) of orientation <paramref name="rot"/>.</summary>
        public float Angle(int rot) => rotation == RotationMode.Eight ? 45f * (rot & 7) : rotation == RotationMode.Four ? 90f * (rot & 3) : 0f;

        /// <summary>Does the orientation turn the sprite and the colliders?</summary>
        public bool RotatesTransform => (rotation == RotationMode.Four || rotation == RotationMode.Eight) && rotateVisual;

        /// <summary>"Forward" direction (top of the item) for the rotation: 0 up, 1 left, 2 down, 3 right.</summary>
        public static Vector2 Up(int rot)
        {
            switch (rot & 3)
            {
                case 1: return Vector2.left;
                case 2: return Vector2.down;
                case 3: return Vector2.right;
                default: return Vector2.up;
            }
        }

        /// <summary>Build cells per item cell (1 for a small item, 2 for a tile-sized item).</summary>
        public int CellsPerUnit => Mathf.Max(1, Mathf.RoundToInt(scale * BuildGrid.Sub));

        /// <summary>Footprint in build cells (see <see cref="BuildGrid"/>).</summary>
        public Vector2Int Footprint(int rot)
        {
            if (isTool) return Vector2Int.one; // a tool's size is its area of effect, not a footprint
            var s = size * CellsPerUnit;
            return (rotation == RotationMode.Four && (rot & 1) == 1) ? new Vector2Int(s.y, s.x) : s;
        }
    }
}
