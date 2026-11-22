using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Bateau posé sur l'eau de l'Archipel : plateforme fixe en x qui monte et descend avec la marée
    /// (et tangue un peu). Calculé localement sur chaque pair à partir du niveau d'eau, comme les autres décors mobiles.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class FloatingBoat : MonoBehaviour
    {
        [Tooltip("Hauteur du centre du bateau au-dessus de la surface (u).")]
        public float draft = 0.05f;
        public float bobAmplitude = 0.06f;
        public float bobSpeed = 1.6f;

        public static readonly System.Collections.Generic.List<FloatingBoat> All = new System.Collections.Generic.List<FloatingBoat>();
        public float X => _x;

        Rigidbody2D _body;
        float _x, _phase;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Awake()
        {
            _body = GetComponent<Rigidbody2D>();
            _body.bodyType = RigidbodyType2D.Kinematic;
            _body.interpolation = RigidbodyInterpolation2D.Interpolate;
            _x = transform.position.x;
            _phase = _x * 0.73f;
        }

        Vector2 Target()
        {
            var arena = ArenaMap.Instance;
            float surface = arena != null && arena.HasWater ? arena.WaterSurface : transform.position.y;
            return new Vector2(_x, surface + draft + Mathf.Sin(Time.time * bobSpeed + _phase) * bobAmplitude);
        }

        void Start() => _body.position = Target();

        void FixedUpdate() => _body.MovePosition(Target());
    }

    /// <summary>Eau du premier plan : suit le niveau de l'eau de l'arène (marée de l'Archipel).</summary>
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
