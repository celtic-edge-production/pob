using System.Collections.Generic;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Spotlight (held key, Tab / Select): the scene darkens, we glow white, and so does our bomb;
    /// a bomb held by someone else (and its holder) glows red. The camera recentres on us.
    /// Solid silhouettes with the "GUI/Text Shader" shader (flat colour that keeps the sprite's transparency).
    /// </summary>
    public class Spotlight : MonoBehaviour
    {
        static Spotlight _instance;
        static GameDatabase Db => GameDatabase.I;

        public static readonly Color Mine = new Color(1f, 1f, 1f, 1f);
        public static readonly Color Danger = new Color(1f, 0.22f, 0.18f, 1f);

        SpriteRenderer _overlay;
        Material _flat;
        float _amount;
        PlayerState _who;
        readonly Dictionary<SpriteRenderer, (SpriteRenderer sil, SpriteRenderer glow)> _sils = new Dictionary<SpriteRenderer, (SpriteRenderer, SpriteRenderer)>();
        readonly HashSet<SpriteRenderer> _used = new HashSet<SpriteRenderer>();

        public static bool Active => _instance != null && _instance._amount > 0.01f;

        /// <summary>Called every frame by the HUD: creates the manager if needed.</summary>
        /// <param name="who">The player to show (null: the one shown until now, while the effect goes away).</param>
        public static void Tick(bool held, PlayerState who)
        {
            if (_instance == null)
            {
                if (!held) return;
                _instance = new GameObject("Spotlight").AddComponent<Spotlight>();
            }
            if (who != null) _instance._who = who;
            _instance.UpdateSpot(held);
        }

        void Awake()
        {
            var shader = Shader.Find("GUI/Text Shader");
            _flat = shader != null ? new Material(shader) : null;
            var go = new GameObject("spotlight-overlay");
            go.transform.SetParent(transform, false);
            _overlay = go.AddComponent<SpriteRenderer>();
            _overlay.sprite = Db.white;
            _overlay.sortingOrder = 900;
            _overlay.color = new Color(0f, 0f, 0f, 0f);
        }

        void OnDestroy()
        {
            if (_instance == this) _instance = null;
            foreach (var kv in _sils) { if (kv.Value.sil) Destroy(kv.Value.sil.gameObject); if (kv.Value.glow) Destroy(kv.Value.glow.gameObject); }
            if (_flat != null) Destroy(_flat);
        }

        void UpdateSpot(bool held)
        {
            _amount = Mathf.MoveTowards(_amount, held ? 1f : 0f, Time.unscaledDeltaTime * 8f);
            var cam = CameraRig.Cam;
            _used.Clear();
            if (_amount > 0.01f && cam != null)
            {
                // dark veil covering the whole view
                float h = cam.orthographicSize * 2.2f, w = h * cam.aspect;
                Vector2 c = cam.transform.position;
                _overlay.transform.position = new Vector3(c.x, c.y, 0f);
                var size = _overlay.sprite != null ? (Vector2)_overlay.sprite.bounds.size : Vector2.one;
                _overlay.transform.localScale = new Vector3(w / Mathf.Max(0.01f, size.x), h / Mathf.Max(0.01f, size.y), 1f);
                _overlay.color = new Color(0.02f, 0.02f, 0.05f, 0.78f * _amount);
                _overlay.enabled = true;
                Highlight();
                var me = _who;
                // a shared screen does not leave the others out
                if (held && me != null && !Couch.Active) CameraRig.Focus(me.BodyCenter, 1f);
            }
            else _overlay.enabled = false;

            // unused silhouettes: hidden
            foreach (var kv in _sils)
                if (!_used.Contains(kv.Key))
                {
                    if (kv.Value.sil) kv.Value.sil.enabled = false;
                    if (kv.Value.glow) kv.Value.glow.enabled = false;
                }
        }

        void Highlight()
        {
            var me = _who;
            var gm = GameManager.Instance;
            bool infection = gm != null && gm.IsInfection;
            var bomb = Bomb.Instance;

            foreach (var p in PlayerState.ById.Values)
            {
                if (p == null || p.Visual == null || p.Dead.Value) continue;
                bool isMe = p == me;
                bool danger = !isMe && (p.IsHolder || p.IsBombOwner);
                if (!isMe && !danger) continue;
                Color col = isMe ? Mine : Danger;
                Show(p.Visual.body, col, p.BodyCenter, 1.6f);
                if (infection && p.Visual.HandBomb != null && p.Visual.HandBomb.enabled) Show(p.Visual.HandBomb, col, p.Visual.HandBomb.transform.position, 0.9f);
            }

            // the shared bomb (classic mode): white if it is mine, red otherwise
            if (bomb != null && bomb.sprite != null && bomb.sprite.enabled && bomb.visualRoot.gameObject.activeInHierarchy && !infection)
            {
                bool mine = me != null && (me.IsHolder || me.IsBombOwner);
                bool owned = bomb.State.Value == BombState.Held || PlayerState.ById.TryGetValue(bomb.LastHolder.Value, out _);
                if (owned) Show(bomb.sprite, mine ? Mine : Danger, bomb.VisualPosition, 1.2f);
            }
        }

        void Show(SpriteRenderer src, Color col, Vector2 glowAt, float glowSize)
        {
            if (src == null || src.sprite == null) return;
            if (!_sils.TryGetValue(src, out var pair) || pair.sil == null)
            {
                var go = new GameObject("spot-sil");
                go.transform.SetParent(src.transform, false);
                var sil = go.AddComponent<SpriteRenderer>();
                if (_flat != null) sil.sharedMaterial = _flat;
                var gg = new GameObject("spot-glow");
                gg.transform.SetParent(transform, false);
                var glow = gg.AddComponent<SpriteRenderer>();
                glow.sprite = Db.glow;
                pair = (sil, glow);
                _sils[src] = pair;
            }
            _used.Add(src);
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 7f);
            var s = pair.sil;
            s.enabled = true;
            s.sprite = src.sprite;
            s.flipX = src.flipX;
            s.flipY = src.flipY;
            s.sortingOrder = 912;
            var c = col;
            c.a = _amount;
            s.color = c;
            var g = pair.glow;
            g.enabled = true;
            g.sortingOrder = 905;
            g.transform.position = glowAt;
            g.transform.localScale = Vector3.one * glowSize * (1f + 0.1f * pulse);
            var gc = col;
            gc.a = 0.45f * _amount * pulse;
            g.color = gc;
        }
    }
}
