using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Boat on the Archipelago's water: a platform fixed in x that rises and falls with the tide
    /// (and rocks a little). Computed locally on every peer from the water level, like the other moving scenery.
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
}