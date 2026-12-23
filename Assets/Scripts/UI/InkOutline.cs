using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// Outline of the same thickness all around a text. Unity's own Outline only copies the text along the four
    /// diagonals, which leaves notches in the corners of a pixel font; this one copies it all the way round.
    /// </summary>
    public class InkOutline : BaseMeshEffect
    {
        const int Directions = 16;
        static readonly List<UIVertex> Source = new List<UIVertex>(), Result = new List<UIVertex>();

        public Color32 color = new Color32(0, 0, 0, 255);
        public float width = 4f;

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive()) return;
            Source.Clear();
            Result.Clear();
            vh.GetUIVertexStream(Source);
            for (int d = 0; d < Directions; d++)
            {
                float angle = d * Mathf.PI * 2f / Directions;
                var offset = new Vector3(Mathf.Cos(angle) * width, Mathf.Sin(angle) * width, 0f);
                for (int i = 0; i < Source.Count; i++)
                {
                    var v = Source[i];
                    v.position += offset;
                    v.color = color;
                    Result.Add(v);
                }
            }
            Result.AddRange(Source); // the text itself, above its copies
            vh.Clear();
            vh.AddUIVertexTriangleStream(Result);
        }
    }
}
