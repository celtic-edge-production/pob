using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Boulier : poutre fine (traversable par en dessous, on tient dessus) avec un boulet sur chaîne qui se balance en dessous
    /// (horloge serveur). Le boulet blesse, renvoie la bombe et fait ricocher les boulets de canon.
    /// </summary>
    public class Pendulum : Placeable
    {
        public static readonly System.Collections.Generic.List<Pendulum> AllPendulums = new System.Collections.Generic.List<Pendulum>();
        public Transform ball;
        /// <summary>Rayon du boulet en cases d'objet (multiplié par l'échelle).</summary>
        public const float BallRadius = 0.42f;
        float Radius => BallRadius * Scale;
        /// <summary>Longueur de la chaîne (monde), proportionnelle à la taille de l'objet.</summary>
        public static float LengthFor(float scale) => C.pendulumChain * scale;
        float Length => LengthFor(Scale);
        SpriteRenderer[] _links;
        float _bump;

        protected override void OnPlacedDespawn() => AllPendulums.Remove(this);

        /// <summary>Point d'accroche de la chaîne (anneau sous la poutre, en haut de la case) pour une case centrée en <paramref name="center"/>.</summary>
        public static Vector2 AnchorOf(Vector2 center, float scale) => center + Vector2.up * 0.15f * scale;

        Vector2 Anchor => AnchorOf(transform.position, Scale);

        float Angle(double t) => C.pendulumAngle * Mathf.Sin((float)t * C.pendulumSpeed + Seed);

        /// <summary>Position du boulet à un instant (horloge serveur) : identique sur tous les pairs.</summary>
        public Vector2 BallPosition(double t)
        {
            Vector2 dir = Quaternion.Euler(0, 0, Angle(t)) * Vector2.down;
            return Anchor + dir * Length;
        }

        /// <summary>Vitesse du boulet (dérivée de l'angle), pour renvoyer la bombe et les boulets.</summary>
        public Vector2 BallVelocity(double t)
        {
            float w = C.pendulumAngle * Mathf.Deg2Rad * C.pendulumSpeed * Mathf.Cos((float)t * C.pendulumSpeed + Seed);
            Vector2 dir = Quaternion.Euler(0, 0, Angle(t)) * Vector2.down;
            Vector2 tangent = new Vector2(-dir.y, dir.x);
            return tangent * w * Length;
        }

        /// <summary>Boulier dont le boulet touche ce point (rayon en plus de celui du boulet).</summary>
        public static Pendulum BallAt(Vector2 p, float radius, out Vector2 ballPos)
        {
            ballPos = default;
            foreach (var pen in AllPendulums)
            {
                if (pen == null) continue;
                Vector2 bp = pen.BallPosition(Now);
                if (Vector2.Distance(bp, p) < pen.Radius + radius) { ballPos = bp; return pen; }
            }
            return null;
        }

        protected override void OnPlacedSpawn()
        {
            AllPendulums.Add(this);
            _links = new SpriteRenderer[5];
            for (int i = 0; i < _links.Length; i++)
            {
                var go = new GameObject("link");
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = Db.fx.chainLink;
                sr.sortingOrder = 4;
                go.transform.localScale = Vector3.one * 0.55f;
                _links[i] = sr;
            }
        }

        protected override void Update()
        {
            base.Update();
            if (ball == null || _links == null) return;
            float angle = Angle(Now);
            Vector2 anchor = Anchor;
            Vector2 ballPos = BallPosition(Now);
            ball.position = ballPos;
            ball.rotation = Quaternion.Euler(0, 0, angle);
            for (int i = 0; i < _links.Length; i++)
            {
                float t = (i + 0.5f) / _links.Length;
                _links[i].transform.position = Vector2.Lerp(anchor, ballPos, t);
                _links[i].transform.rotation = Quaternion.Euler(0, 0, angle);
            }

            if ((_bump -= Time.deltaTime) <= 0f) { _bump = 0.1f; Prop.Blast(ballPos, 0.8f * Scale + 0.2f, 3.5f); }

            if (!Playing) return;
            foreach (var local in PlayerState.Simulated)
                if (local != null && !local.Dead.Value && Vector2.Distance(local.BodyCenter, ballPos) < Radius + 0.2f)
                    local.LocalHit(ballPos, Owner.Value, 14f);
        }
    }
}
