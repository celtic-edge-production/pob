using UnityEngine;

namespace PirateBomb
{
    /// <summary>Décor qui dérive lentement (nuages) et revient de l'autre côté une fois sorti de la carte.</summary>
    public class Drift : MonoBehaviour
    {
        public float speed = 0.3f;
        public float minX, maxX;
        [Tooltip("Léger flottement vertical (u).")]
        public float bob = 0.05f;
        float _y0, _phase;

        void Start()
        {
            _y0 = transform.position.y;
            _phase = transform.position.x * 0.37f;
        }

        void Update()
        {
            var p = transform.position;
            p.x += speed * Time.deltaTime;
            if (speed > 0f && p.x > maxX) p.x = minX;
            else if (speed < 0f && p.x < minX) p.x = maxX;
            p.y = _y0 + Mathf.Sin(Time.time * 0.4f + _phase) * bob;
            transform.position = p;
        }
    }
}
