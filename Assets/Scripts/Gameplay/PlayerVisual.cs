using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Rendu d'un joueur sur tous les pairs : animations depuis l'état réseau, squash &amp; stretch,
    /// poussières, clignotement d'invulnérabilité, bouclier d'immunité, bulles, indicateur de couleur.
    /// </summary>
    public class PlayerVisual : MonoBehaviour
    {
        [Header("Références (créées par le setup)")]
        public Transform squashRoot;
        public SpriteRenderer body;
        public SpriteAnimator animator;
        public SpriteRenderer indicator;
        public SpriteRenderer shield;
        public SpriteAnimator bubble;

        public bool FacingRight { get; private set; } = true;
        public AnimKey Key { get; private set; }
        /// <summary>Vitesse estimée (tous pairs) : sert au décor physique.</summary>
        public Vector2 Velocity { get; private set; }

        PlayerState _state;
        PlayerController _ctrl;
        Vector2 _scale = Vector2.one, _scaleVel;
        float _flashUntil;
        Color _flashColor;
        float _dustTimer, _ghostTimer;
        int _lastSkin = -1;
        AnimKey _lastKey;
        bool _hidden;
        Vector3 _lastPos;
        float _deadSince = -1f;
        SpriteRenderer[] _stars;
        SpriteRenderer _chargeBar;
        float _slideDust;

        static GameDatabase Db => GameDatabase.I;

        void Awake()
        {
            _state = GetComponent<PlayerState>();
            _ctrl = GetComponent<PlayerController>();
        }

        void Start()
        {
            _ctrl.Jumped += () => { Squash(0.7f, 1.35f); Dust(Db.fx.jumpDust); Sfx(Db.sfx.jump); };
            _ctrl.AirJumped += () => { Squash(0.75f, 1.3f); Dust(Db.fx.jumpDust, 0.8f); Sfx(Db.sfx.doubleJump); Fx.Burst(transform.position, Color.white, 6, 3f, 0.06f, 0.3f); };
            _ctrl.Landed += () => { Squash(1.35f, 0.7f); Dust(Db.fx.landDust); Sfx(Db.sfx.land, 0.6f); };
            _ctrl.Dashed += () => { Squash(1.35f, 0.75f); Sfx(Db.sfx.dash); };
            _ctrl.Thrown += () => { Squash(1.25f, 0.85f); };
            _ctrl.WallJumped += () => { Squash(0.7f, 1.35f); Sfx(Db.sfx.wallJump); WallDust(-1f); };
            _ctrl.Punched += () => { };
            CreateExtras();
            _lastPos = transform.position;
        }

        void Sfx(AudioClip c, float vol = 1f) => AudioFx.Play(c, _state.IsMe ? vol : vol * 0.35f);

        public void Squash(float x, float y)
        {
            _scale = new Vector2(x, y);
        }

        void Dust(SpriteAnim a, float scale = 1f)
        {
            Fx.Play(a, transform.position, scale, !FacingRight, 5);
        }

        public void Flash(Color c, float duration)
        {
            _flashColor = c;
            _flashUntil = Time.time + duration;
        }

        public void ShowBubble(bool exclamation)
        {
            if (bubble == null) return;
            bubble.gameObject.SetActive(true);
            var a = exclamation ? Db.fx.exclamation : Db.fx.interrogation;
            bubble.Play(a, true);
            _bubbleUntil = Time.time + 1.1f;
        }
        float _bubbleUntil;

        SpriteRenderer _handBomb, _ownerBomb;
        /// <summary>Bombe en main du mode Infection (pour le repérage).</summary>
        public SpriteRenderer HandBomb => _handBomb;
        SpriteAnimator _handBombAnim;

        void UpdateHandBomb()
        {
            if (_handBomb == null) return;
            var gm = GameManager.Instance;
            bool show = gm != null && gm.IsInfection && _state.Infected.Value && !_state.Dead.Value
                        && (gm.Phase.Value == GamePhase.Playing || gm.Phase.Value == GamePhase.Countdown);
            _handBomb.enabled = show;
            if (!show) return;
            _handBombAnim.Play(gm.Phase.Value == GamePhase.Playing ? Db.fx.bombOn : Db.fx.bombOff);
            float rem = (float)gm.InfectionRemaining;
            float danger = float.IsInfinity(rem) ? 0f : 1f - Mathf.Clamp01(rem / 12f);
            float pulse = Mathf.Abs(Mathf.Sin(Time.time * Mathf.Lerp(1.5f, 12f, danger * danger) * Mathf.PI * 0.5f));
            _handBomb.transform.position = HandPosition;
            _handBomb.transform.localScale = Vector3.one * (1f + 0.1f * pulse + 0.15f * danger);
            _handBomb.color = rem < 5f ? Color.Lerp(Color.white, new Color(1f, 0.35f, 0.3f), pulse) : Color.white;
            _handBomb.sortingOrder = body.sortingOrder + 1;
        }

        // ================================================================ Danses : petites notes colorées en rythme

        bool _wasDancing;
        float _nextNote;
        static readonly Color[] NoteColors =
        {
            new Color(1f, 0.45f, 0.55f), new Color(1f, 0.85f, 0.3f), new Color(0.45f, 0.9f, 1f), new Color(0.6f, 1f, 0.5f), new Color(0.85f, 0.6f, 1f)
        };

        void UpdateDanceFx(AnimKey key)
        {
            bool dancing = key >= AnimKey.Dance1 && key <= AnimKey.Dance4;
            if (dancing && !_wasDancing)
            {
                Sfx(Db.sfx.taunt, 0.6f);
                Squash(0.8f, 1.2f);
                _nextNote = Time.time + 0.1f;
            }
            _wasDancing = dancing;
            if (!dancing || Time.time < _nextNote) return;
            _nextNote = Time.time + 0.42f;
            float headY = body.sprite != null ? body.sprite.bounds.max.y * _scale.y : 1f;
            var c = NoteColors[Random.Range(0, NoteColors.Length)];
            Vector2 at = (Vector2)transform.position + new Vector2(Random.Range(-0.35f, 0.35f), headY + 0.1f);
            Fx.Burst(at, c, 3, 1.6f, 0.09f, 0.7f);
            if (Db.fx.star != null && Random.value < 0.5f) Fx.Pop(Db.fx.star, at + Vector2.up * 0.2f, 0.5f, Random.Range(-25f, 25f), 0.6f, c);
        }

        void CreateExtras()
        {
            _stars = new SpriteRenderer[3];
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject("stun-star");
                go.transform.SetParent(transform, false);
                _stars[i] = go.AddComponent<SpriteRenderer>();
                _stars[i].sprite = Db.fx.star;
                _stars[i].enabled = false;
            }
            // mode classique : petite bombe au-dessus de la tête du propriétaire d'une bombe lancée
            var ob = new GameObject("owner-bomb");
            ob.transform.SetParent(transform, false);
            _ownerBomb = ob.AddComponent<SpriteRenderer>();
            _ownerBomb.sprite = Db.fx.bombOn != null && Db.fx.bombOn.IsValid ? Db.fx.bombOn.frames[0] : null;
            _ownerBomb.enabled = false;
            // mode Infection : chaque bombe vivante a sa propre bombe allumée en main
            var hb = new GameObject("infection-bomb");
            hb.transform.SetParent(transform, false);
            _handBomb = hb.AddComponent<SpriteRenderer>();
            _handBomb.enabled = false;
            _handBombAnim = hb.AddComponent<SpriteAnimator>();
            _handBombAnim.spriteRenderer = _handBomb;
            _handBombAnim.randomStart = false;
            var bar = new GameObject("charge-bar");
            bar.transform.SetParent(transform, false);
            _chargeBar = bar.AddComponent<SpriteRenderer>();
            _chargeBar.enabled = false;
        }

        void WallDust(float side)
        {
            var b = body.bounds;
            float x = (FacingRight ? -1 : 1) * side * 0.3f;
            Fx.Burst(new Vector2(transform.position.x + x, b.center.y), new Color(0.85f, 0.8f, 0.75f), 5, 2.5f, 0.06f, 0.3f);
        }

        /// <summary>Arc blanc de frappe devant le personnage.</summary>
        void SwingFx()
        {
            float dir = FacingRight ? 1f : -1f;
            Vector2 pos = (Vector2)transform.position + new Vector2(dir * 0.55f, 0.42f);
            Fx.Pop(Db.fx.swing, pos, 1.1f, 0f, 0.16f, new Color(1f, 1f, 1f, 0.9f), !FacingRight);
            AudioFx.Play(Db.sfx.swing, _state.IsMe ? 0.8f : 0.4f, 0.1f);
            Squash(1.3f, 0.8f);
        }

        public Vector2 HandPosition
        {
            get
            {
                Vector2 o = _state.SkinData.handOffset;
                return (Vector2)transform.position + new Vector2(FacingRight ? o.x : -o.x, o.y * _scale.y);
            }
        }

        void LateUpdate()
        {
            if (!_state.IsSpawned) return;
            var gm = GameManager.Instance;
            var phase = gm != null ? gm.Phase.Value : GamePhase.Lobby;
            bool hide = phase == GamePhase.Pick || phase == GamePhase.Place;
            if (hide != _hidden)
            {
                _hidden = hide;
                body.enabled = !hide;
                indicator.enabled = !hide;
                shield.enabled = false;
                if (bubble) bubble.gameObject.SetActive(false);
                if (_stars != null) foreach (var st in _stars) st.enabled = false;
                if (_chargeBar != null) _chargeBar.enabled = false;
            }
            if (hide) return;

            var skin = _state.SkinData;
            byte packed = _state.Anim.Value;
            var key = (AnimKey)(packed & 0x7F);
            FacingRight = (packed & 0x80) != 0;
            Key = key;
            UpdateDanceFx(key);

            int look = _state.Skin.Value * 1000 + _state.Variant.Value;
            if (look != _lastSkin)
            {
                if (_lastSkin >= 0)
                {
                    Fx.Play(Db.fx.landDust, transform.position, 1.4f);
                    Fx.Burst((Vector2)transform.position + Vector2.up * 0.5f, _state.Color, 10, 4f);
                    Squash(1.3f, 0.75f);
                }
                _lastSkin = look;
                _lastKey = (AnimKey)255;
            }

            // Animation (victime de la bombe : chute puis au sol)
            SpriteAnim anim;
            if (key == AnimKey.DeadHit)
            {
                if (_deadSince < 0) _deadSince = Time.time;
                var hitA = skin.Get(AnimKey.DeadHit);
                anim = Time.time - _deadSince > (hitA != null ? hitA.Duration : 0.5f) ? skin.Get(AnimKey.DeadGround) : hitA;
            }
            else
            {
                _deadSince = -1f;
                anim = skin.Get(key);
            }
            anim = SkinPalette.Recolor(anim, _state.Skin.Value, _state.Variant.Value);
            if (anim != null) animator.Play(anim);
            body.flipX = FacingRight != skin.facesRight;

            // Réactions aux transitions pour les joueurs distants (le local passe par les événements)
            if (key != _lastKey)
            {
                if (!_ctrl.IsOwner)
                {
                    if (key == AnimKey.Jump && (_lastKey == AnimKey.Idle || _lastKey == AnimKey.Run || _lastKey == AnimKey.HoldIdle || _lastKey == AnimKey.HoldRun || _lastKey == AnimKey.Ground))
                    { Squash(0.7f, 1.35f); Dust(Db.fx.jumpDust); AudioFx.Play(Db.sfx.jump, 0.3f); }
                    else if (key == AnimKey.Ground) { Squash(1.35f, 0.7f); Dust(Db.fx.landDust); }
                    else if (key == AnimKey.Dash) { Squash(1.35f, 0.75f); AudioFx.Play(Db.sfx.dash, 0.4f); }
                }
                if (key == AnimKey.Taunt)
                {
                    ShowBubble(Random.value > 0.5f);
                    AudioFx.Play(Db.sfx.taunt, _state.IsMe ? 1f : 0.6f, 0.15f);
                    Squash(0.8f, 1.25f);
                }
                if (key == AnimKey.Hit) ShowBubble(false);
                if (key == AnimKey.Punch) SwingFx();
                _lastKey = key;
            }

            // Poussière de course et images rémanentes
            Vector2 vel = (transform.position - _lastPos) / Mathf.Max(Time.deltaTime, 0.0001f);
            Velocity = Vector2.Lerp(Velocity, vel, 0.5f);
            float speed = vel.magnitude;
            _lastPos = transform.position;
            if ((key == AnimKey.Run || key == AnimKey.HoldRun) && (_dustTimer -= Time.deltaTime) <= 0f)
            {
                _dustTimer = 0.22f;
                Dust(Db.fx.runDust, 0.8f);
            }
            if ((key == AnimKey.Dash || (_state.HasBoost && speed > 2f)) && (_ghostTimer -= Time.deltaTime) <= 0f)
            {
                _ghostTimer = 0.035f;
                Color g = _state.HasBoost ? new Color(0.4f, 0.7f, 1f, 0.6f) : new Color(_state.Color.r, _state.Color.g, _state.Color.b, 0.55f);
                Fx.Afterimage(body, g, 0.22f);
            }

            if (key == AnimKey.WallSlide && (_slideDust -= Time.deltaTime) <= 0f) { _slideDust = 0.07f; WallDust(1f); }

            float head = body.sprite != null ? body.sprite.bounds.max.y : 1f;
            // étoiles qui tournent autour de la tête pendant l'étourdissement
            bool stunned = _state.IsStunned && !_state.Dead.Value;
            for (int i = 0; i < _stars.Length; i++)
            {
                _stars[i].enabled = stunned;
                if (!stunned) continue;
                float a = Time.time * 7f + i * Mathf.PI * 2f / 3f;
                _stars[i].transform.localPosition = new Vector3(Mathf.Cos(a) * 0.35f, head + 0.12f + Mathf.Sin(a) * 0.1f, 0);
                _stars[i].sortingOrder = Mathf.Sin(a) > 0 ? body.sortingOrder - 1 : body.sortingOrder + 3;
                _stars[i].transform.localScale = Vector3.one * (1f + 0.2f * Mathf.Sin(a * 2f));
            }
            if (stunned) squashRoot.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(Time.time * 18f) * 6f);
            else squashRoot.localRotation = Quaternion.identity;

            // jauge de charge du lancer (barre du pack)
            int charge = _state.Charge.Value;
            _chargeBar.enabled = charge > 0;
            if (charge > 0)
            {
                var fx = Db.fx;
                bool full = charge >= 20;
                var barAnim = full ? fx.chargeFull : fx.chargeBar;
                if (barAnim != null && barAnim.IsValid)
                {
                    int f = full ? Mathf.FloorToInt(Time.time * 14f) % barAnim.frames.Length : Mathf.Clamp(Mathf.RoundToInt(charge / 20f * (barAnim.frames.Length - 1)), 0, barAnim.frames.Length - 1);
                    _chargeBar.sprite = barAnim.frames[f];
                }
                _chargeBar.transform.localPosition = new Vector3(0, head + 0.55f, 0);
                _chargeBar.transform.localScale = Vector3.one * (full ? 1.25f + 0.08f * Mathf.Sin(Time.time * 30f) : 1.15f);
                _chargeBar.sortingOrder = body.sortingOrder + 4;
                // tremblement qui monte avec la charge
                squashRoot.localPosition = new Vector3(Random.Range(-1f, 1f) * charge * 0.0015f, 0, 0);
            }
            else squashRoot.localPosition = Vector3.zero;

            // Squash & stretch (ressort)
            _scaleVel += (Vector2.one - _scale) * 260f * Time.deltaTime;
            _scaleVel *= Mathf.Exp(-16f * Time.deltaTime);
            _scale += _scaleVel * Time.deltaTime;
            squashRoot.localScale = new Vector3(_scale.x, _scale.y, 1f);

            // Couleur : teinte de variante, flash, clignotement d'invulnérabilité, boost
            Color c = Db.Variant(_state.Variant.Value).tint;
            if (_state.HasBoost) c = Color.Lerp(c, new Color(0.55f, 0.8f, 1f), 0.35f + 0.25f * Mathf.Sin(Time.time * 18f));
            if (Time.time < _flashUntil) c = _flashColor;
            if (_state.IsInvulnerable && Mathf.Repeat(Time.time, 0.16f) < 0.08f) c.a = 0.35f;
            body.color = c;

            UpdateHandBomb();

            // Indicateur au-dessus de la tête
            // porteur, ou propriétaire d'une bombe lancée / tombée (elle reste la sienne)
            bool owner = _state.IsBombOwner;
            bool holder = _state.IsHolder || owner;
            float bob = Mathf.Sin(Time.time * (holder ? 10f : 3f)) * (holder ? 0.08f : 0.04f);
            float headY = body.sprite != null ? body.sprite.bounds.max.y * _scale.y : 1f;
            indicator.transform.localPosition = new Vector3(0, headY + 0.28f + bob, 0);
            indicator.color = holder ? Color.Lerp(Color.red, Color.white, Mathf.PingPong(Time.time * (owner ? 8f : 4f), 1f) * (owner ? 0.7f : 0.4f)) : _state.Color;
            indicator.transform.localScale = Vector3.one * (holder ? 1.4f : 1f);
            if (_ownerBomb != null)
            {
                _ownerBomb.enabled = owner;
                if (owner)
                {
                    _ownerBomb.transform.localPosition = new Vector3(0, headY + 0.85f + bob, 0);
                    _ownerBomb.transform.localScale = Vector3.one * (0.6f + 0.06f * Mathf.Sin(Time.time * 12f));
                    _ownerBomb.color = new Color(1f, 1f, 1f, 0.6f + 0.4f * Mathf.PingPong(Time.time * 3f, 1f));
                    _ownerBomb.sortingOrder = indicator.sortingOrder + 1;
                }
            }
            if (bubble != null)
            {
                bubble.transform.localPosition = new Vector3(FacingRight ? 0.35f : -0.35f, headY + 0.25f, 0);
                if (bubble.gameObject.activeSelf && Time.time > _bubbleUntil && !_state.IsStunned) bubble.gameObject.SetActive(false);
            }

            // Bouclier d'immunité (vient de passer la bombe)
            bool immune = _state.IsImmune;
            shield.enabled = immune;
            if (immune)
            {
                float pulse = 1f + 0.08f * Mathf.Sin(Time.time * 14f);
                shield.transform.localScale = Vector3.one * 1.25f * pulse;
                var sc = _state.Color; sc.a = 0.55f + 0.25f * Mathf.Sin(Time.time * 9f);
                shield.color = sc;
            }

            // Ordre de rendu : le joueur local au-dessus
            int order = 10 + _state.Slot.Value * 3 + (_state.IsMe ? 40 : 0);
            body.sortingOrder = order;
            indicator.sortingOrder = order + 1;
            shield.sortingOrder = order + 2;
            if (bubble) bubble.spriteRenderer.sortingOrder = order + 2;
        }
    }
}
