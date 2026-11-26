using System.Collections.Generic;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Boulet local (simulé sur chaque machine, trajectoire identique car les pièges sont fixes) :
    /// dévié par le vent des ventilateurs, renvoyé par les bouliers, aspiré, avalé puis recraché par les baleines,
    /// s'arrête sur les murs, blesse le joueur local, renvoie la bombe (côté serveur).
    /// </summary>
    public class CannonBall : MonoBehaviour
    {
        const float WindFactor = 0.45f;
        const float MaxSpeed = 24f;
        const float SwallowRadius = 0.45f;
        const float IgnoreSpitter = 1.2f;

        static GameConfig C => GameDatabase.Config;

        Vector2 _vel;
        Placeable _cannon;
        float _life = 8f;
        Whale _inside, _spitter;
        int _swallows;
        float _doorCooldown;
        float _holdTimer, _spitterTimer;
        SpriteRenderer _sr;

        public void Init(Vector2 velocity, Placeable cannon)
        {
            _vel = velocity;
            _cannon = cannon;
            _sr = GetComponent<SpriteRenderer>();
        }

        /// <summary>Accélération subie par un boulet (vent + aspiration), partagée avec l'aperçu de construction.</summary>
        static Vector2 Accel(Vector2 p, Whale ignore, bool anyPhase) =>
            Fan.ForceAt(p, anyPhase) * WindFactor + Whale.SuctionAt(p, ignore, anyPhase);

        static Vector2 Spit(Whale w, Vector2 vel) =>
            w.SpitDirection * Mathf.Max(vel.magnitude, C.cannonBallSpeed) * C.whaleBallSpeedMult;

        void Update()
        {
            var gm = GameManager.Instance;
            bool alive = gm != null && gm.Phase.Value == GamePhase.Playing;
            if (!alive) { Pop(transform.position); return; }

            // dans le ventre de la baleine
            if (_inside != null)
            {
                transform.position = _inside.MouthPosition;
                if ((_holdTimer -= Time.deltaTime) > 0f) return;
                _inside.BallsInside = Mathf.Max(0, _inside.BallsInside - 1);
                _vel = Spit(_inside, _vel);
                transform.position = _inside.MouthPosition + _inside.SpitDirection * 0.5f;
                _inside.SpitFx(false);
                _spitter = _inside;
                _spitterTimer = IgnoreSpitter;
                _inside = null;
                _life = Mathf.Max(_life, 4f);
                if (_sr != null) _sr.enabled = true;
                return;
            }

            float dt = Time.deltaTime;
            if ((_spitterTimer -= dt) <= 0f) _spitter = null;
            Vector2 p = transform.position;
            bool canEat = _swallows < C.whaleMaxChain;
            _vel += (canEat ? Accel(p, _spitter, false) : Fan.ForceAt(p) * WindFactor) * dt;
            if (_vel.sqrMagnitude > MaxSpeed * MaxSpeed) _vel = _vel.normalized * MaxSpeed;
            Vector2 next = p + _vel * dt;
            var hit = Physics2D.Linecast(p, next, Layers.WallMask);
            _life -= dt;
            // carte des îles : plouf
            var arena = ArenaMap.Instance;
            if (arena != null && arena.IsUnderWater(next))
            {
                Vector2 s = new Vector2(next.x, arena.WaterSurface);
                if (GameDatabase.I.fx.splash.IsValid) Fx.Play(GameDatabase.I.fx.splash, s, 1.6f);
                Fx.Burst(s, new Color(0.75f, 0.88f, 1f), 8, 4f);
                Destroy(gameObject);
                return;
            }
            if (hit.collider != null || _life <= 0f)
            {
                Vector2 at = hit.collider != null ? hit.point : p;
                Prop.Blast(at, 1.3f, 6f);
                Pop(at);
                return;
            }
            transform.position = next;
            transform.Rotate(0, 0, -_vel.x * 90f * dt);

            // boulier : le boulet ricoche sur la boule
            if ((_doorCooldown -= dt) <= 0f && Pendulum.BallAt(next, 0.2f, out var penPos) is Pendulum pen)
            {
                _doorCooldown = 0.15f;
                Vector2 n = (next - penPos).normalized;
                if (n.sqrMagnitude < 0.01f) n = Vector2.up;
                if (Vector2.Dot(_vel, n) < 0f) _vel -= 2f * Vector2.Dot(_vel, n) * n;
                _vel += pen.BallVelocity(PlayerState.Now) * 0.6f;
                next = penPos + n * (Pendulum.BallRadius * pen.Scale + 0.22f);
                transform.position = next;
                Fx.Pop(GameDatabase.I.fx.impact, next, 0.8f, Random.Range(0f, 45f), 0.14f, new Color(1f, 0.9f, 0.7f));
                AudioFx.Play(GameDatabase.I.sfx.bounce, 0.5f, 0.15f);
            }

            // gloup
            var whale = canEat ? Whale.MouthAt(next, SwallowRadius, _spitter) : null;
            if (whale != null)
            {
                _inside = whale;
                _swallows++;
                whale.BallsInside++;
                _holdTimer = C.whaleBallHold;
                if (_sr != null) _sr.enabled = false;
                whale.SwallowFx(false);
                return;
            }

            // le boulet renvoie la bombe (logique serveur, sur l'hôte qui simule aussi les boulets)
            var bomb = Bomb.Instance;
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (bomb != null && nm != null && nm.IsServer && Vector2.Distance(bomb.body.position, next) < 0.55f)
                bomb.ServerDeflect(_vel.normalized * 15f + Vector2.up * 4f, next);

            foreach (var local in PlayerState.Simulated)
                if (local != null && !local.Dead.Value && Vector2.Distance(local.BodyCenter, next) < 0.55f)
                {
                    local.LocalHit(next - _vel.normalized * 0.5f, _cannon);
                    Fx.Burst(next, new Color(0.35f, 0.33f, 0.4f), 10, 5f);
                    Destroy(gameObject);
                    return;
                }
        }

        void OnDestroy()
        {
            if (_inside != null) _inside.BallsInside = Mathf.Max(0, _inside.BallsInside - 1);
            _inside = null;
        }

        void Pop(Vector2 at)
        {
            Fx.Burst(at, new Color(0.35f, 0.33f, 0.4f), 8, 4f);
            Destroy(gameObject);
        }

        /// <summary>
        /// Trajectoire prévue (aperçu de construction) : même intégration que le boulet réel.
        /// Les passages dans une baleine coupent le tracé (nouvelle liste à chaque recrachat).
        /// </summary>
        public static List<List<Vector2>> Simulate(Vector2 p, Vector2 v, float maxTime = 4f)
        {
            var paths = new List<List<Vector2>>();
            var cur = new List<Vector2> { p };
            paths.Add(cur);
            Whale spitter = null;
            float spitterTimer = 0f;
            const float dt = 1f / 60f;
            int swallows = 0;
            for (float t = 0; t < maxTime; t += dt)
            {
                if ((spitterTimer -= dt) <= 0f) spitter = null;
                bool canEat = swallows < C.whaleMaxChain;
                v += (canEat ? Accel(p, spitter, true) : Fan.ForceAt(p, true) * WindFactor) * dt;
                if (v.sqrMagnitude > MaxSpeed * MaxSpeed) v = v.normalized * MaxSpeed;
                Vector2 n = p + v * dt;
                var hit = Physics2D.Linecast(p, n, Layers.WallMask);
                if (hit.collider != null) { cur.Add(hit.point); break; }
                p = n;
                cur.Add(p);
                var w = canEat ? Whale.MouthAt(p, SwallowRadius, spitter) : null;
                if (w != null)
                {
                    swallows++;
                    v = Spit(w, v);
                    p = w.MouthPosition + w.SpitDirection * 0.5f;
                    spitter = w;
                    spitterTimer = IgnoreSpitter;
                    cur = new List<Vector2> { p };
                    paths.Add(cur);
                }
            }
            return paths;
        }
    }
}