using UnityEngine;
#if PB_URP
using UnityEngine.Rendering.Universal;
#endif

namespace PirateBomb
{
    /// <summary>Scintillement d'une lumière 2D (bougies) et d'un halo optionnel.</summary>
    public class LightFlicker : MonoBehaviour
    {
        public float amount = 0.18f;
        public float speed = 5f;
        public SpriteRenderer halo;

        float _seed, _base = 1f, _haloAlpha = 0.35f;
#if PB_URP
        Light2D _light;
#endif

        void Awake()
        {
            _seed = Random.value * 100f;
#if PB_URP
            _light = GetComponent<Light2D>();
            if (_light != null) _base = _light.intensity;
#endif
            if (halo != null) _haloAlpha = halo.color.a;
        }

        void Update()
        {
            float n = (Mathf.PerlinNoise(Time.time * speed, _seed) - 0.5f) * 2f;
            float k = 1f + amount * n;
#if PB_URP
            if (_light != null) _light.intensity = _base * k;
#endif
            if (halo != null)
            {
                var c = halo.color;
                c.a = _haloAlpha * k;
                halo.color = c;
                halo.transform.localScale = Vector3.one * (1f + 0.05f * n);
            }
        }
    }
}
