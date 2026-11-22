using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Scie sur rail : une barre basse de 3 cases (demi-hauteur) sur laquelle on peut marcher, avec une lame
    /// à moitié cachée dans la fente qui fait des allers-retours d'un bout à l'autre. Synchronisée sur l'horloge serveur.
    /// 4 orientations : la lame est toujours du côté « haut » de la barre.
    /// </summary>
    public class Saw : Placeable
    {
        public Transform blade;
        /// <summary>Hauteur du centre de la lame au-dessus du centre de l'objet (repère local).</summary>
        public const float BladeLocalY = -0.06f; // centre de la lame juste sous le dessus de la barre (moitié cachée)
        /// <summary>Rayon de la lame en cases d'objet (multiplié par l'échelle de l'objet).</summary>
        public const float BladeRadius = 0.5f;
        float _sparks;

        static float Travel => C.sawTrackTravel;

        /// <summary>Position locale (le long de la barre) de la lame à un instant donné.</summary>
        public float Offset(double t) => Mathf.Sin((float)t * C.sawSpeed + Seed) * Travel;

        public Vector2 BladePosition => blade != null ? (Vector2)blade.position : (Vector2)transform.position;

        protected override void Update()
        {
            base.Update();
            if (blade == null) return;
            blade.localPosition = new Vector3(Offset(Now), BladeLocalY, 0);
            blade.Rotate(0, 0, -900f * Time.deltaTime);

            if (!Playing) return;
            Vector2 bp = BladePosition;
            foreach (var local in PlayerState.Simulated)
                if (local != null && !local.Dead.Value && Vector2.Distance(local.BodyCenter, bp) < BladeRadius * Scale + 0.2f)
                {
                    local.LocalHit(bp, Owner.Value, 12f);
                    Fx.Burst(bp, new Color(1f, 0.9f, 0.5f), 10, 6f, 0.05f, 0.3f);
                }
            if ((_sparks -= Time.deltaTime) <= 0f)
            {
                _sparks = 0.1f;
                Prop.Blast(bp, 0.75f * Scale, 3f);
                // étincelles là où la lame frotte la fente
                Vector2 slot = bp - Up * 0.1f * Scale;
                Fx.Burst(slot + (Vector2)(transform.right * Random.Range(-0.2f, 0.2f) * Scale), new Color(1f, 0.8f, 0.35f), 2, 3.5f, 0.04f, 0.25f);
            }
        }
    }
}
