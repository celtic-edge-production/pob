using System;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>Objet de la caisse (obstacle, piège, bonus ou outil).</summary>
    [CreateAssetMenu(menuName = "Pirate Bomb/Item", fileName = "Item")]
    public class ItemData : ScriptableObject
    {
        public string id;
        public string displayName;
        [TextArea] public string description;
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

        /// <summary>Nombre d'orientations proposées par R.</summary>
        public int RotationCount => rotation == RotationMode.Eight ? 8 : rotation == RotationMode.Four ? 4 : rotation == RotationMode.Flip ? 2 : 1;

        /// <summary>Angle (degrés) de l'orientation <paramref name="rot"/>.</summary>
        public float Angle(int rot) => rotation == RotationMode.Eight ? 45f * (rot & 7) : rotation == RotationMode.Four ? 90f * (rot & 3) : 0f;

        /// <summary>L'orientation tourne-t-elle le sprite et les colliders ?</summary>
        public bool RotatesTransform => (rotation == RotationMode.Four || rotation == RotationMode.Eight) && rotateVisual;

        /// <summary>Direction « avant » (haut de l'objet) selon la rotation : 0 haut, 1 gauche, 2 bas, 3 droite.</summary>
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

        /// <summary>Cases de pose par case d'objet (1 pour un petit objet, 2 pour un objet à l'échelle d'une tuile).</summary>
        public int CellsPerUnit => Mathf.Max(1, Mathf.RoundToInt(scale * BuildGrid.Sub));

        /// <summary>Empreinte en cases de pose (voir <see cref="BuildGrid"/>).</summary>
        public Vector2Int Footprint(int rot)
        {
            if (isTool) return Vector2Int.one; // la taille d'un outil = sa zone d'effet, pas une empreinte
            var s = size * CellsPerUnit;
            return (rotation == RotationMode.Four && (rot & 1) == 1) ? new Vector2Int(s.y, s.x) : s;
        }
    }
}
