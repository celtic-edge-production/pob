using System.Collections.Generic;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Miel de rhum (façon miel d'Ultimate Chicken Horse) : enduit une face d'un bloc (4 orientations),
    /// n'occupe aucune case. Un joueur qui touche la face enduite est ralenti (au sol comme contre un mur).
    /// Ce qui est posé contre la face enduite d'un bloc porté par une plateforme mobile suit la plateforme.
    /// </summary>
    public class RumPuddle : Placeable
    {
        static readonly List<RumPuddle> AllPuddles = new List<RumPuddle>();
        const float Depth = 0.28f; // épaisseur de la zone collante (monde)
        float _bubble;

        protected override void OnPlacedSpawn() => AllPuddles.Add(this);
        protected override void OnPlacedDespawn() => AllPuddles.Remove(this);

        /// <summary>Zone « collante » devant la face enduite (monde).</summary>
        public Rect Zone
        {
            get
            {
                Vector2 up = Up;
                float w = Scale; // largeur de la face enduite
                Vector2 c = (Vector2)transform.position + up * (0.5f * w + Depth * 0.5f);
                Vector2 size = new Vector2(Mathf.Abs(up.x) * Depth + Mathf.Abs(up.y) * w, Mathf.Abs(up.y) * Depth + Mathf.Abs(up.x) * w);
                return new Rect(c - size * 0.5f, size);
            }
        }

        /// <summary>Multiplicateur de vitesse pour un joueur dont la boîte de collision est <paramref name="body"/> (1 = normal).</summary>
        public static float SlowAt(Bounds body)
        {
            var r = new Rect((Vector2)body.min - Vector2.one * 0.04f, (Vector2)body.size + Vector2.one * 0.08f);
            foreach (var p in AllPuddles)
                if (p != null && p.Zone.Overlaps(r)) return C.puddleSlow;
            return 1f;
        }

        protected override void Update()
        {
            base.Update();
            if ((_bubble -= Time.deltaTime) > 0f) return;
            _bubble = Random.Range(0.5f, 1.4f);
            Vector2 up = Up;
            Vector2 side = new Vector2(up.y, -up.x) * Random.Range(-0.4f, 0.4f) * Scale;
            Fx.Burst((Vector2)transform.position + up * 0.52f * Scale + side, new Color(1f, 0.78f, 0.25f), 1, 0.8f, 0.05f, 0.45f);
        }
    }
}
