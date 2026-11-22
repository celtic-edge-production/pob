using System.Collections.Generic;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Décor physique local (non réseau) : tonneaux, bouteilles, crânes, chaises, tables.
    /// Il réagit uniquement aux pièges (boulets, vent, scie, pendule, ressorts, tonneaux) et aux explosions :
    /// les joueurs le traversent sans le bousculer (couche Props ignorée par les joueurs et la bombe).
    /// Chaque pair simule le sien : purement cosmétique. Remis en place à chaque manche.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class Prop : MonoBehaviour
    {
        public static readonly List<Prop> All = new List<Prop>();

        public bool breakable;
        public Color shardColor = Color.white;
        [Tooltip("Sensibilité aux impacts (les bouteilles volent moins loin).")]
        public float nudge = 1f;

        Rigidbody2D _rb;
        SpriteRenderer _sr;
        Collider2D _col;
        Vector3 _startPos;
        Quaternion _startRot;
        bool _broken;
        float _soundCooldown;

        static GameDatabase Db => GameDatabase.I;

        void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
            _sr = GetComponentInChildren<SpriteRenderer>();
            _col = GetComponent<Collider2D>();
            _startPos = transform.position;
            _startRot = transform.rotation;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>Souffle radial : explosions et impacts de pièges.</summary>
        public static void Blast(Vector2 pos, float radius, float force)
        {
            for (int i = All.Count - 1; i >= 0; i--)
            {
                var p = All[i];
                if (p == null || p._broken) continue;
                Vector2 d = p._rb.position - pos;
                float dist = d.magnitude;
                if (dist > radius) continue;
                float k = 1f - dist / radius;
                Vector2 dir = dist < 0.01f ? Vector2.up : (d / dist + Vector2.up * 0.5f).normalized;
                p._rb.AddForce(dir * force * k * p.nudge * Mathf.Sqrt(p._rb.mass), ForceMode2D.Impulse);
                p._rb.AddTorque(Random.Range(-1f, 1f) * force * k * 0.08f * p._rb.mass, ForceMode2D.Impulse);
                if (p.breakable && k > 0.5f && force > 6f) p.Break();
            }
        }

        public static void ResetAll()
        {
            foreach (var p in All) p.ResetProp();
        }

        void ResetProp()
        {
            _broken = false;
            if (_sr) _sr.enabled = true;
            if (_col) _col.enabled = true;
            _rb.simulated = true;
            _rb.position = _startPos;
            _rb.rotation = _startRot.eulerAngles.z;
            transform.SetPositionAndRotation(_startPos, _startRot);
            _rb.linearVelocity = Vector2.zero;
            _rb.angularVelocity = 0f;
        }

        void Break()
        {
            if (_broken) return;
            _broken = true;
            Fx.Burst(_rb.position, shardColor, 12, 5f, 0.06f, 0.7f);
            Fx.Burst(_rb.position, new Color(1f, 1f, 1f, 0.8f), 4, 3f, 0.04f, 0.4f);
            AudioFx.Play(Db.sfx.glass, 0.5f, 0.15f);
            if (_sr) _sr.enabled = false;
            if (_col) _col.enabled = false;
            _rb.simulated = false;
        }

        void FixedUpdate()
        {
            if (_broken) return;
            _soundCooldown -= Time.fixedDeltaTime;
            Vector2 pos = _rb.position;

            // vent des ventilateurs
            Vector2 wind = Fan.ForceAt(pos);
            if (wind.sqrMagnitude > 0.01f) _rb.AddForce(wind * 0.35f * _rb.mass);
        }

        void OnCollisionEnter2D(Collision2D c)
        {
            float m = c.relativeVelocity.magnitude;
            if (breakable && m > 7f) { Break(); return; }
            if (m > 3f && _soundCooldown <= 0f)
            {
                _soundCooldown = 0.12f;
                AudioFx.Play(Db.sfx.bounce, Mathf.Clamp01(m / 14f) * 0.5f, 0.2f, breakable ? 1.6f : 0.8f);
            }
        }
    }
}
