using System.Collections.Generic;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>Effets visuels locaux (non réseau) poolés : animations one-shot, fantômes, débris.</summary>
    public class Fx : MonoBehaviour
    {
        static Fx _instance;
        readonly Stack<SpriteAnimator> _pool = new Stack<SpriteAnimator>();
        readonly List<Ghost> _ghosts = new List<Ghost>();
        readonly List<Debris> _debris = new List<Debris>();

        struct Ghost { public SpriteRenderer sr; public float life, max; public Color color; }
        struct Debris { public SpriteRenderer sr; public Vector2 vel; public float life, max, spin; public bool noGravity; }
        struct Popper { public SpriteRenderer sr; public float life, max, scale; public Color color; }
        readonly List<Popper> _pops = new List<Popper>();

        static Fx Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("[Fx]");
                    _instance = go.AddComponent<Fx>();
                }
                return _instance;
            }
        }

        void OnDestroy() { if (_instance == this) _instance = null; }

        /// <summary>Joue une animation one-shot à une position du monde.</summary>
        public static SpriteAnimator Play(SpriteAnim anim, Vector3 pos, float scale = 1f, bool flipX = false, int order = 40, Color? tint = null, float speed = 1f)
        {
            if (anim == null || !anim.IsValid) return null;
            var fx = Instance;
            SpriteAnimator a = fx._pool.Count > 0 ? fx._pool.Pop() : fx.Create();
            a.gameObject.SetActive(true);
            a.transform.position = pos;
            a.transform.localScale = Vector3.one * scale;
            a.transform.rotation = Quaternion.identity;
            a.spriteRenderer.flipX = flipX;
            a.spriteRenderer.sortingOrder = order;
            a.spriteRenderer.color = tint ?? Color.white;
            a.speed = speed;
            var oneShot = new SpriteAnim { name = anim.name, frames = anim.frames, fps = anim.fps, loop = false };
            a.Play(oneShot, true);
            return a;
        }

        SpriteAnimator Create()
        {
            var go = new GameObject("fx");
            go.transform.SetParent(transform);
            var sr = go.AddComponent<SpriteRenderer>();
            var a = go.AddComponent<SpriteAnimator>();
            a.spriteRenderer = sr;
            a.Completed += _ => { go.SetActive(false); _pool.Push(a); };
            return a;
        }

        /// <summary>Image rémanente (dash, boost de vitesse).</summary>
        public static void Afterimage(SpriteRenderer source, Color color, float life = 0.25f)
        {
            if (source == null || source.sprite == null) return;
            var go = new GameObject("ghost");
            go.transform.SetParent(Instance.transform);
            go.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            go.transform.localScale = source.transform.lossyScale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = source.sprite;
            sr.flipX = source.flipX;
            sr.sortingOrder = source.sortingOrder - 1;
            sr.color = color;
            Instance._ghosts.Add(new Ghost { sr = sr, life = life, max = life, color = color });
        }

        /// <summary>Sprite qui jaillit (grossit vite) puis s'efface : impacts, arcs de frappe.</summary>
        public static void Pop(Sprite sprite, Vector2 pos, float scale, float angle, float life, Color color, bool flipX = false, int order = 75)
        {
            if (sprite == null) return;
            var go = new GameObject("pop");
            go.transform.SetParent(Instance.transform);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, 0, angle));
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.flipX = flipX;
            sr.sortingOrder = order;
            go.transform.localScale = Vector3.one * scale * 0.4f;
            Instance._pops.Add(new Popper { sr = sr, life = life, max = life, scale = scale, color = color });
        }

        /// <summary>Traînée qui glisse puis s'efface (vent, vitesse).</summary>
        public static void Streak(Vector2 pos, Vector2 vel, float life, Color color)
        {
            var db = GameDatabase.I;
            var go = new GameObject("streak");
            go.transform.SetParent(Instance.transform);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, 0, Mathf.Atan2(vel.y, vel.x) * Mathf.Rad2Deg));
            go.transform.localScale = new Vector3(3.2f, 0.35f, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = db.white;
            sr.color = color;
            sr.sortingOrder = 44;
            Instance._debris.Add(new Debris { sr = sr, vel = vel, life = life, max = life, spin = 0f, noGravity = true });
        }

        /// <summary>Petites particules carrées (éclats, étincelles).</summary>
        public static void Burst(Vector2 pos, Color color, int count = 10, float speed = 6f, float size = 0.08f, float life = 0.5f)
        {
            var db = GameDatabase.I;
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("debris");
                go.transform.SetParent(Instance.transform);
                go.transform.position = pos;
                go.transform.localScale = Vector3.one * size * Random.Range(0.7f, 1.4f) / 0.125f;
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = db.white;
                sr.color = color;
                sr.sortingOrder = 45;
                Vector2 v = Random.insideUnitCircle.normalized * speed * Random.Range(0.4f, 1.1f) + Vector2.up * speed * 0.3f;
                float l = life * Random.Range(0.7f, 1.3f);
                Instance._debris.Add(new Debris { sr = sr, vel = v, life = l, max = l, spin = Random.Range(-720f, 720f) });
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = _ghosts.Count - 1; i >= 0; i--)
            {
                var g = _ghosts[i];
                g.life -= dt;
                if (g.life <= 0 || g.sr == null) { if (g.sr) Destroy(g.sr.gameObject); _ghosts.RemoveAt(i); continue; }
                var c = g.color; c.a *= g.life / g.max; g.sr.color = c;
                _ghosts[i] = g;
            }
            for (int i = _pops.Count - 1; i >= 0; i--)
            {
                var p = _pops[i];
                p.life -= Time.unscaledDeltaTime;
                if (p.life <= 0 || p.sr == null) { if (p.sr) Destroy(p.sr.gameObject); _pops.RemoveAt(i); continue; }
                float k = 1f - p.life / p.max;
                p.sr.transform.localScale = Vector3.one * p.scale * Mathf.Lerp(0.4f, 1.15f, Mathf.Sqrt(k));
                var c = p.color; c.a *= 1f - k * k; p.sr.color = c;
                _pops[i] = p;
            }
            for (int i = _debris.Count - 1; i >= 0; i--)
            {
                var d = _debris[i];
                d.life -= dt;
                if (d.life <= 0 || d.sr == null) { if (d.sr) Destroy(d.sr.gameObject); _debris.RemoveAt(i); continue; }
                if (!d.noGravity)
                {
                    d.vel += Vector2.down * 25f * dt;
                    d.vel *= 1f - 1.5f * dt;
                }
                var t = d.sr.transform;
                t.position += (Vector3)(d.vel * dt);
                t.Rotate(0, 0, d.spin * dt);
                var c = d.sr.color; c.a = d.noGravity ? Mathf.Clamp01(d.life / d.max) * 0.35f : Mathf.Clamp01(d.life / d.max * 2f); d.sr.color = c;
                _debris[i] = d;
            }
        }
    }
}
