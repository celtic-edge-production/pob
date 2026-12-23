using System.Collections.Generic;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// What the bomb looks like on this screen: where it is drawn (in the holder's hand, or ahead of the network
    /// body when it flies), its pulse and ticking as the fuse burns, the aim dots of the local holder and the
    /// dotted tether to its owner. Runs on every peer and never changes the game. Added by <see cref="Bomb"/>.
    /// </summary>
    [RequireComponent(typeof(Bomb))]
    public class BombView : MonoBehaviour
    {
        static GameConfig C => GameDatabase.Config;
        static GameDatabase Db => GameDatabase.I;

        Bomb _bomb;
        float _nextTick;
        readonly List<SpriteRenderer> _dots = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> _tether = new List<SpriteRenderer>();
        Vector3 _visualOffset, _lead;
        Vector2 _netLastPos, _netVel;

        void Awake() => _bomb = GetComponent<Bomb>();

        /// <summary>Thrown from <paramref name="start"/>: the drawn bomb leaves from where it was and catches up smoothly.</summary>
        public void OnThrownFrom(Vector2 start) => _visualOffset = _bomb.visualRoot.position - (Vector3)start;

        /// <summary>Drawn right on the network body again (after a punch, so it leaves from the fist).</summary>
        public void SnapToBody() => _visualOffset = Vector3.zero;

        /// <summary>Removes the dots and the tether and resets the music tempo (bomb despawned).</summary>
        public void Clear()
        {
            foreach (var d in _dots) if (d) Destroy(d.gameObject);
            _dots.Clear();
            foreach (var d in _tether) if (d) Destroy(d.gameObject);
            _tether.Clear();
            AudioFx.MusicPitch(1f);
        }

        void LateUpdate()
        {
            if (!_bomb.IsSpawned) return;
            var state = _bomb.State.Value;
            var visualRoot = _bomb.visualRoot;
            bool visible = state != BombState.Hidden && state != BombState.Swallowed;
            if (visualRoot.gameObject.activeSelf != visible) visualRoot.gameObject.SetActive(visible);
            UpdateDots(false);
            UpdateTether();
            if (!visible)
            {
                // in Infection mode the HUD sets the music tempo
                if (GameManager.Instance == null || !GameManager.Instance.IsInfection) AudioFx.MusicPitch(1f);
                return;
            }

            UpdatePosition(state);
            UpdateFuse();
        }

        /// <summary>In the holder's hand (local view), otherwise follows the network body smoothly.</summary>
        void UpdatePosition(BombState state)
        {
            var visualRoot = _bomb.visualRoot;
            if (state == BombState.Held && PlayerState.ById.TryGetValue(_bomb.Holder.Value, out var holder) && holder != null)
            {
                var gm = GameManager.Instance;
                bool hidden = gm != null && (gm.Phase.Value == GamePhase.Pick || gm.Phase.Value == GamePhase.Place);
                _bomb.sprite.enabled = !hidden;
                visualRoot.position = Vector3.Lerp(visualRoot.position, holder.Visual.HandPosition, 1f - Mathf.Exp(-40f * Time.deltaTime));
                visualRoot.rotation = Quaternion.identity;
                _visualOffset = Vector3.zero;
                if (holder.IsHere && !hidden) UpdateDots(true, holder);
                return;
            }

            _bomb.sprite.enabled = true;
            _visualOffset = Vector3.Lerp(_visualOffset, Vector3.zero, 1f - Mathf.Exp(-14f * Time.deltaTime));
            // client: a flying bomb is drawn where it is "now" on the server (its network delay extrapolated),
            // so that it can be punched at the right time
            Vector3 lead = Vector3.zero;
            if (!_bomb.IsServer && state == BombState.Thrown && Time.deltaTime > 0f)
            {
                Vector2 p = transform.position;
                Vector2 v = (p - _netLastPos) / Time.deltaTime;
                if (v.sqrMagnitude < 40f * 40f) _netVel = Vector2.Lerp(_netVel, v, 1f - Mathf.Exp(-20f * Time.deltaTime));
                _netLastPos = p;
                float t = NetTuning.ClientViewLag();
                Vector2 g = Physics2D.gravity * C.bombGravityScale;
                lead = (Vector3)(_netVel * t + 0.5f * g * t * t);
                // no extrapolation through a wall
                if (Physics2D.Linecast(p, p + (Vector2)lead, Layers.WallMask).collider != null) lead = Vector3.zero;
            }
            else { _netLastPos = transform.position; _netVel = Vector2.zero; }
            _lead = Vector3.Lerp(_lead, lead, 1f - Mathf.Exp(-25f * Time.deltaTime));
            visualRoot.localPosition = Quaternion.Inverse(transform.rotation) * (_visualOffset + _lead);
            visualRoot.localRotation = Quaternion.identity;
        }

        /// <summary>Animation, pulse, glow and ticking from the time left.</summary>
        void UpdateFuse()
        {
            bool armed = _bomb.Armed.Value;
            _bomb.animator.Play(armed ? Db.fx.bombOn : Db.fx.bombOff);
            float scale = 1f;
            Color tint = Color.white;
            float glowA = 0f;
            if (armed)
            {
                float rem = (float)_bomb.Remaining;
                float danger = 1f - Mathf.Clamp01(rem / 15f);
                float freq = Mathf.Lerp(1.5f, 12f, danger * danger);
                float pulse = Mathf.Abs(Mathf.Sin(Time.time * freq * Mathf.PI * 0.5f));
                scale = 1f + 0.1f * pulse + 0.15f * danger;
                if (rem < 6f) tint = Color.Lerp(Color.white, new Color(1f, 0.35f, 0.3f), pulse);
                glowA = danger * (0.35f + 0.35f * pulse);

                bool hot = _bomb.InOvertime;
                if (Time.time >= _nextTick)
                {
                    _nextTick = Time.time + Mathf.Clamp(rem / 12f, 0.09f, 0.9f);
                    var local = PlayerState.Local;
                    float vol = Couch.Active || (local != null && local.IsHolder) ? 1f : 0.55f;
                    AudioFx.Play(hot ? Db.sfx.tickHot : Db.sfx.tick, vol, 0.02f);
                }
                AudioFx.MusicPitch(hot ? 1.12f : 1f);
            }
            else AudioFx.MusicPitch(1f);

            _bomb.sprite.transform.localScale = Vector3.one * scale;
            _bomb.sprite.color = tint;
            var glow = _bomb.glow;
            if (glow != null)
            {
                glow.color = new Color(1f, 0.3f, 0.15f, glowA);
                glow.transform.localScale = Vector3.one * (1.6f + glowA * 1.5f);
            }
        }

        /// <summary>Dotted line between a thrown or loose bomb and its owner (the one who will explode).</summary>
        void UpdateTether()
        {
            const int n = 10;
            PlayerState owner = null;
            var st = _bomb.State.Value;
            bool show = _bomb.Armed.Value && !_bomb.Practice.Value && (st == BombState.Thrown || st == BombState.Loose)
                        && PlayerState.ById.TryGetValue(_bomb.LastHolder.Value, out owner) && owner != null && !owner.Dead.Value;
            while (show && _tether.Count < n)
            {
                var go = new GameObject("owner-tether");
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = Db.dot;
                sr.sortingOrder = 65;
                _tether.Add(sr);
            }
            for (int i = 0; i < _tether.Count; i++)
            {
                var d = _tether[i];
                if (!d) continue;
                d.enabled = show;
                if (!show) continue;
                float t = (i + 1f) / (n + 1f);
                Vector2 a = owner.BodyCenter, b = _bomb.VisualPosition;
                float sag = Mathf.Sin(t * Mathf.PI) * Mathf.Min(0.6f, Vector2.Distance(a, b) * 0.06f);
                d.transform.position = Vector2.Lerp(a, b, t) + Vector2.down * sag;
                d.transform.localScale = Vector3.one * 0.55f;
                var c = owner.Color;
                c.a = 0.25f + 0.25f * Mathf.Abs(Mathf.Sin(Time.time * 5f - t * 6f));
                d.color = c;
            }
        }

        /// <summary>Dotted throw path for the local holder.</summary>
        void UpdateDots(bool show, PlayerState holder = null)
        {
            const int count = 22;
            if (!show)
            {
                foreach (var d in _dots) if (d && d.enabled) d.enabled = false;
                return;
            }
            while (_dots.Count < count)
            {
                var go = new GameObject("aim-dot");
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = Db.dot;
                sr.sortingOrder = 70;
                go.transform.localScale = Vector3.one * 0.9f;
                _dots.Add(sr);
            }
            var ctrl = holder.Controller;
            if (ctrl.Input == null || holder.IsStunned) { UpdateDots(false); return; }
            Vector2 p = ctrl.HandPosition;
            float power = ctrl.IsCharging ? ctrl.ChargeAmount : 0f;
            Vector2 v = ctrl.AimDirection(p) * PlayerController.ThrowSpeed(power);
            Vector2 g = Physics2D.gravity * C.bombGravityScale;
            const float step = 0.045f;
            bool stopped = false;
            for (int i = 0; i < count; i++)
            {
                Vector2 next = p + v * step;
                if (!stopped)
                {
                    var hit = Physics2D.Linecast(p, next, Layers.WallMask);
                    if (hit.collider != null) { next = hit.point; stopped = true; }
                }
                v += g * step;
                p = next;
                var d = _dots[i];
                d.enabled = !stopped || i == 0;
                d.transform.position = p;
                float a = (1f - i / (float)count) * (ctrl.IsCharging ? 0.95f : 0.35f);
                var col = Color.Lerp(holder.Color, new Color(1f, 0.25f, 0.15f), power);
                d.color = new Color(col.r, col.g, col.b, a);
                d.transform.localScale = Vector3.one * (0.7f + power * 0.6f);
                if (stopped) for (int j = i + 1; j < count; j++) _dots[j].enabled = false;
                if (stopped) break;
            }
        }
    }
}
