using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Saw on a rail: a low 3-cell bar (half height) you can walk on, with a blade
    /// half hidden in the slot running back and forth from end to end. Synced on the server clock.
    /// 4 orientations: the blade is always on the bar's "up" side.
    /// </summary>
    public class Saw : Placeable
    {
        public Transform blade;
        /// <summary>Height of the blade's centre above the item's centre (local space).</summary>
        public const float BladeLocalY = -0.06f; // blade centre just under the top of the bar (half hidden)
        /// <summary>Blade radius in item cells (times the item's scale).</summary>
        public const float BladeRadius = 0.5f;
        float _sparks;

        static float Travel => C.sawTrackTravel;

        /// <summary>Local position (along the bar) of the blade at a given time.</summary>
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
                    local.LocalHit(bp, this, 12f);
                    Fx.Burst(bp, new Color(1f, 0.9f, 0.5f), 10, 6f, 0.05f, 0.3f);
                }
            if ((_sparks -= Time.deltaTime) <= 0f)
            {
                _sparks = 0.1f;
                Prop.Blast(bp, 0.75f * Scale, 3f);
                // sparks where the blade rubs the slot
                Vector2 slot = bp - Up * 0.1f * Scale;
                Fx.Burst(slot + (Vector2)(transform.right * Random.Range(-0.2f, 0.2f) * Scale), new Color(1f, 0.8f, 0.35f), 2, 3.5f, 0.04f, 0.25f);
            }
        }

        // ================================================================ Item behaviour (called on the prefab too)

        // the blade runs along the top row of the bar
        public override void MarkDanger()
        {
            Vector2 axis = transform.rotation * Vector3.right;
            Vector2 rail = Center + Up * BladeLocalY * Scale;
            float travel = C.sawTrackTravel * Scale;
            for (float t = -travel; t <= travel + 0.01f; t += 0.5f) BotNav.Stamp(rail + axis * t, 0.9f, 8f);
        }

        public override float BotPlacementScore(BotPlacementQuery q, ItemData item, Vector2 center, int rot)
        {
            Vector2 axis = Quaternion.Euler(0, 0, item.Angle(rot)) * Vector3.right;
            Vector2 rail = center + ItemData.Up(rot) * BladeLocalY * item.scale;
            float travel = C.sawTrackTravel * item.scale;
            float s = 0f;
            for (float k = -travel; k <= travel; k += 0.75f) s += q.Traffic(rail + axis * k, 1f);
            return s;
        }
    }
}
