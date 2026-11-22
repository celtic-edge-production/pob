using System.Collections.Generic;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Plateforme mobile (traversable par en dessous) : aller-retour horizontal (rotation 0/2) ou vertical (1/3),
    /// calée sur l'horloge serveur donc identique chez tout le monde. Les joueurs posés dessus sont entraînés,
    /// et les objets collés dessus (pics, tonneau, porte...) ou collés au miel qui la couvre suivent son mouvement.
    /// </summary>
    public class MovingPlatform : Placeable
    {
        public static readonly List<MovingPlatform> AllPlatforms = new List<MovingPlatform>();

        public Rigidbody2D mover;
        public Vector2 Velocity { get; private set; }
        /// <summary>Décalage actuel de la plateforme par rapport à sa position de pose.</summary>
        public Vector2 Offset => mover != null ? (Vector2)mover.transform.position - (Vector2)transform.position : Vector2.zero;

        Vector2 _last;
        bool _init;

        Vector2 Axis => (Rot.Value & 1) == 0 ? Vector2.right : Vector2.up;
        float Sign => Rot.Value >= 2 ? -1f : 1f;

        protected override void OnPlacedSpawn() { AllPlatforms.Add(this); Attachments.Dirty(); }
        protected override void OnPlacedDespawn() { AllPlatforms.Remove(this); Attachments.Dirty(); }

        Vector2 TargetPosition()
        {
            float off = Mathf.Sin((float)Now * C.platformSpeed + Seed) * C.platformTravel * Sign;
            return (Vector2)transform.position + Axis * off;
        }

        void FixedUpdate()
        {
            if (mover == null || !IsSpawned) return;
            Vector2 target = TargetPosition();
            if (!_init) { _init = true; _last = target; mover.position = target; }
            mover.MovePosition(target);
            Velocity = (target - _last) / Mathf.Max(Time.fixedDeltaTime, 0.0001f);
            _last = target;
        }

        /// <summary>Cette plateforme occupe-t-elle (à sa position de pose) la case donnée ?</summary>
        public bool Covers(Vector2Int c)
        {
            var item = Item;
            if (item == null) return false;
            var fp = item.Footprint(Rot.Value);
            return c.x >= CellX.Value && c.x < CellX.Value + fp.x && c.y >= CellY.Value && c.y < CellY.Value + fp.y;
        }
    }

    /// <summary>
    /// Qui est porté par quelle plateforme mobile. Calculé à l'identique chez tous les pairs à partir des cases :
    /// un objet suit une plateforme si son support (dos des pics, sol d'un tonneau...) est sur la plateforme,
    /// sur un objet qui la suit déjà, ou s'il est collé au miel posé sur un bloc porté (sauf fioles et pièces).
    /// </summary>
    public static class Attachments
    {
        static bool _dirty = true;
        static int _sig;

        public static void Dirty() => _dirty = true;

        static int Signature()
        {
            int s = Placeable.All.Count * 7919;
            foreach (var p in Placeable.All) if (p != null) s = s * 31 + p.CellX.Value * 17 + p.CellY.Value * 7 + p.Rot.Value;
            return s;
        }

        static bool Contains(Placeable p, Vector2Int c)
        {
            var item = p.Item;
            if (item == null || item.overlay) return p.Cell == c && item != null && item.overlay;
            var fp = item.Footprint(p.Rot.Value);
            return c.x >= p.CellX.Value && c.x < p.CellX.Value + fp.x && c.y >= p.CellY.Value && c.y < p.CellY.Value + fp.y;
        }

        /// <summary>Case(s) qui tiennent l'objet en place.</summary>
        static IEnumerable<Vector2Int> Supports(Placeable p)
        {
            var item = p.Item;
            if (item == null) yield break;
            if (item.overlay) { yield return p.Cell; yield break; }   // le miel est dans le bloc qui le porte
            Vector2 up = ItemData.Up(p.Rot.Value);
            var fp = item.Footprint(p.Rot.Value);
            switch (item.id)
            {
                case "spikes":
                    yield return p.Cell - new Vector2Int(Mathf.RoundToInt(up.x), Mathf.RoundToInt(up.y));
                    break;
                case "keg":
                case "door":
                    // posés dessus : ils suivent (les fioles et pièces, elles, restent sur place)
                    for (int x = 0; x < fp.x; x++) yield return new Vector2Int(p.CellX.Value + x, p.CellY.Value - 1);
                    break;
            }
        }

        public static void Refresh()
        {
            int sig = Signature();
            if (!_dirty && sig == _sig) return;
            _dirty = false;
            _sig = sig;
            foreach (var p in Placeable.All) if (p != null) p.Carrier = null;
            if (MovingPlatform.AllPlatforms.Count == 0) return;

            var honey = new List<Placeable>();
            foreach (var p in Placeable.All) if (p != null && p.Item != null && p.Item.overlay) honey.Add(p);

            for (int pass = 0; pass < 6; pass++)
            {
                bool changed = false;
                foreach (var p in Placeable.All)
                {
                    if (p == null || p.Carrier != null || p is MovingPlatform || p.Item == null) continue;
                    MovingPlatform carrier = null;
                    foreach (var s in Supports(p)) { carrier = CarrierAt(s); if (carrier != null) break; }
                    // collé au miel d'un bloc porté (les bonus ne collent pas)
                    if (carrier == null && p.Item.category != ItemCategory.Bonus && !p.Item.overlay)
                        foreach (var h in honey)
                        {
                            if (h.Carrier == null && CarrierAt(h.Cell) == null) continue;
                            Vector2 u = ItemData.Up(h.Rot.Value);
                            var front = h.Cell + new Vector2Int(Mathf.RoundToInt(u.x), Mathf.RoundToInt(u.y));
                            if (!Contains(p, front)) continue;
                            carrier = h.Carrier != null ? h.Carrier : CarrierAt(h.Cell);
                            break;
                        }
                    if (carrier == null) continue;
                    p.Carrier = carrier;
                    changed = true;
                }
                if (!changed) break;
            }
        }

        static MovingPlatform CarrierAt(Vector2Int c)
        {
            foreach (var m in MovingPlatform.AllPlatforms) if (m != null && m.Covers(c)) return m;
            foreach (var p in Placeable.All)
                if (p != null && p.Carrier != null && !(p.Item != null && p.Item.overlay) && Contains(p, c)) return p.Carrier;
            return null;
        }
    }
}
