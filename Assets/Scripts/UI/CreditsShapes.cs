using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The cloth of the sail of the credits. It hangs lower in the middle and breathes: each column of the picture goes down by a whole number
    /// of its pixels.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class CreditsSail : MaskableGraphic
    {
        /// <summary>Size of the cloth in the picture; the burnt one is under the clean one, then a row with the ink and the shadow colours.</summary>
        public const int Columns = 234, Rows = 87;
        const int Hem = 8;
        static readonly Vector2 InkAt = new Vector2(20f, Rows * 2 + 2), ShadeAt = new Vector2(200f, Rows * 2 + 2);

        public Texture texture;
        /// <summary>One pixel of the picture, in units of the page.</summary>
        public float pixel = 4f;

        float _time = -1f, _sag;
        bool _burnt;

        public override Texture mainTexture => texture != null ? texture : base.mainTexture;

        public void Set(float time, float sag, bool burnt)
        {
            if (time == _time && sag == _sag && burnt == _burnt) return;
            _time = time;
            _sag = sag;
            _burnt = burnt;
            SetVerticesDirty();
        }

        /// <summary>How much this column hangs, in pixels of the picture.</summary>
        int Drop(int column) =>
            Mathf.RoundToInt(_sag * Mathf.Sin(column / (float)Columns * Mathf.PI) * (1f + 0.55f * Mathf.Sin(_time * 2.1f + column / 50f)));

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (texture == null) return;
            float top = _burnt ? Rows : 0f;
            for (int x = 0; x < Columns; x++)
            {
                int drop = Drop(x), half = drop / 2;
                int round = x == 0 || x == Columns - 1 ? 2 : x == 1 || x == Columns - 2 ? 1 : 0; // the lower corners
                Quad(vh, x, 0f, half + 1f, ShadeAt, ShadeAt);
                Quad(vh, x, half, Rows, new Vector2(x, top), new Vector2(x + 1f, top + Rows));
                Quad(vh, x, Rows - Hem + drop, Hem, new Vector2(x, top + Rows - Hem), new Vector2(x + 1f, top + Rows));
                Quad(vh, x, Rows + drop - round, 1f + round, InkAt, InkAt);
            }
            Quad(vh, -1, 0f, Rows - 1f, InkAt, InkAt);
            Quad(vh, Columns, 0f, Rows - 1f, InkAt, InkAt);
        }

        /// <summary>One column of pixels. The picture is given from its top left corner.</summary>
        void Quad(VertexHelper vh, int column, float y, float height, Vector2 from, Vector2 to)
        {
            float x0 = column * pixel, x1 = x0 + pixel, y0 = -y * pixel, y1 = -(y + height) * pixel;
            float w = texture.width, h = texture.height;
            float u0 = from.x / w, u1 = to.x / w, v0 = 1f - from.y / h, v1 = 1f - to.y / h;
            int i = vh.currentVertCount;
            Color32 c = color;
            vh.AddVert(new Vector3(x0, y1), c, new Vector2(u0, v1));
            vh.AddVert(new Vector3(x0, y0), c, new Vector2(u0, v0));
            vh.AddVert(new Vector3(x1, y0), c, new Vector2(u1, v0));
            vh.AddVert(new Vector3(x1, y1), c, new Vector2(u1, v1));
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }
    }

    /// <summary>
    /// The round of old cartoons: everything is black but a disc, with steps like the rest of the drawing. Placed on a page of 1920 x 1080, it goes
    /// far beyond it.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class CreditsIris : MaskableGraphic
    {
        const float Step = 8f, Far = 6000f;

        Vector2 _centre;
        float _radius = -1f;

        /// <param name="centre">From the top left corner of the page.</param>
        public void Set(Vector2 centre, float radius)
        {
            if (centre.x == _centre.x && centre.y == _centre.y && radius == _radius) return;
            _centre = centre;
            _radius = radius;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            int rows = _radius < Step ? 0 : Mathf.CeilToInt(_radius / Step);
            float cx = _centre.x, cy = -_centre.y, edge = rows * Step;
            Block(vh, -Far, cy + edge, Far, Far);
            Block(vh, -Far, -Far, Far, cy - edge);
            for (int i = -rows; i < rows; i++)
            {
                float y = (i + 0.5f) * Step;
                float half = Mathf.Round(Mathf.Sqrt(Mathf.Max(0f, _radius * _radius - y * y)) / Step) * Step;
                Block(vh, -Far, cy + i * Step, cx - half, cy + (i + 1) * Step);
                Block(vh, cx + half, cy + i * Step, Far, cy + (i + 1) * Step);
            }
        }

        void Block(VertexHelper vh, float x0, float y0, float x1, float y1)
        {
            if (x1 <= x0 || y1 <= y0) return;
            int i = vh.currentVertCount;
            Color32 c = color;
            vh.AddVert(new Vector3(x0, y0), c, Vector2.zero);
            vh.AddVert(new Vector3(x0, y1), c, Vector2.zero);
            vh.AddVert(new Vector3(x1, y1), c, Vector2.zero);
            vh.AddVert(new Vector3(x1, y0), c, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }
    }
}
