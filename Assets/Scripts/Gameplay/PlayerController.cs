using Unity.Netcode;
using Unity.Netcode.Components;
using System.Collections.Generic;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>Commandes d'une image : lues au clavier/manette pour un humain, produites par <see cref="BotBrain"/> pour un bot.</summary>
    public struct ControlIntent
    {
        public Vector2 move;
        public bool jumpPressed, jumpHeld, dashPressed, punchPressed, throwPressed, throwHeld, tauntPressed, dancePressed;
        /// <summary>Direction de visée imposée (bots) ; sinon souris / stick / marche.</summary>
        public bool hasAim;
        public Vector2 aim;
    }

    /// <summary>
    /// Plateformer côté propriétaire (autorité client sur le mouvement) : course, saut avec coyote time
    /// et buffer, double saut, wall-slide / wall-jump, dash, descente des plateformes, coup de poing,
    /// passe par contact, lancer de bombe à charger. Gère aussi les effets d'environnement
    /// (plateformes mobiles, flaques, ventilateurs, ressorts).
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public class PlayerController : NetworkBehaviour
    {
        public Rigidbody2D Body { get; private set; }
        public BoxCollider2D Box { get; private set; }
        public bool Grounded { get; private set; }
        public bool FacingRight { get; private set; } = true;
        public bool IsDashing => Time.time < _dashUntil;
        public bool IsCharging => _charging;
        public float ChargeAmount => _charge;
        /// <summary>-1 mur à gauche, +1 mur à droite, 0 aucun (wall-slide en cours).</summary>
        public int WallSlideDir { get; private set; }
        public GameInput Input => _input;
        public bool IsBotDriven => _bot != null;
        public bool CanDash => Time.time >= _dashReady;
        public bool CanPunch => Time.time >= _punchReady;
        public int AirJumpsLeft => _airJumpsLeft;
        public bool OnWall => _wallDir != 0;
        /// <summary>Gelé par l'UI (menu pause, résultats).</summary>
        public static bool UiBlocksInput;

        PlayerState _state;
        GameInput _input;
        BotBrain _bot;
        ControlIntent _intent;
        static GameConfig C => GameDatabase.Config;

        Vector2 _move;
        float _coyote, _jumpBuffer;
        bool _jumpHeld;
        int _airJumpsLeft;
        float _dashUntil, _dashReady;
        Vector2 _dashDir;
        float _localStunUntil, _knockLockUntil;
        float _landUntil, _tauntUntil, _throwAnimUntil, _punchAnimUntil, _punchReady;
        float _nextTagCheck;
        bool _wasGrounded;
        /// <summary>
        /// Plateformes traversées vers le bas, à réactiver. Une liste (et non une seule référence) : en enchaînant
        /// deux descentes, l'ancienne version oubliait de réactiver la première, qui restait traversable pour toujours.
        /// </summary>
        readonly List<(Collider2D col, float until)> _ignored = new List<(Collider2D, float)>();
        bool _buildMode;
        // traverser une plateforme en appuyant sur bas
        bool _dropHeld;

        // wall-jump
        int _wallDir, _lastWallDir;
        float _wallCoyote, _wallJumpLockUntil;
        // lancer chargé
        bool _charging;
        float _charge, _nextChargeTick;
        // environnement
        MovingPlatform _platform;
        Vector2 _lastCarry;
        float _launchLockUntil;

        public event System.Action Jumped, AirJumped, WallJumped, Landed, Dashed, Taunted, Thrown, Punched;

        void Awake()
        {
            NetTuning.Apply(GetComponent<NetworkTransform>());
            Body = GetComponent<Rigidbody2D>();
            Box = GetComponent<BoxCollider2D>();
            _state = GetComponent<PlayerState>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsOwner)
            {
                _bot = GetComponent<BotBrain>();
                if (_bot == null) _input = new GameInput();
                Body.gravityScale = 0f;
                Body.interpolation = RigidbodyInterpolation2D.Interpolate;
                Body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            }
        }

        public override void OnNetworkDespawn()
        {
            RestoreIgnored(true);
            _input?.Dispose();
            _input = null;
        }

        static GamePhase Phase => GameManager.Instance != null ? GameManager.Instance.Phase.Value : GamePhase.Lobby;

        bool Frozen
        {
            get
            {
                var p = Phase;
                return (UiBlocksInput && _bot == null) || _state.Dead.Value || p == GamePhase.Countdown || p == GamePhase.Explosion || p == GamePhase.Results;
            }
        }

        bool Stunned => Time.time < _localStunUntil || _state.IsStunned;

        // ================================================================ Entrées (Update)

        bool Driven => _input != null || _bot != null;

        ControlIntent ReadHumanIntent()
        {
            return new ControlIntent
            {
                move = _input.Move.ReadValue<Vector2>(),
                jumpPressed = _input.Jump.WasPressedThisFrame(),
                jumpHeld = _input.Jump.IsPressed(),
                dashPressed = _input.Dash.WasPressedThisFrame(),
                punchPressed = _input.Punch.WasPressedThisFrame(),
                throwPressed = _input.Throw.WasPressedThisFrame(),
                throwHeld = _input.Throw.IsPressed(),
                tauntPressed = _input.Taunt.WasPressedThisFrame(),
                dancePressed = !UiBlocksInput && _input.Dance.WasPressedThisFrame(),
            };
        }

        float _becameHolderAt = -10f;
        bool _wasHolderLocal;

        void Update()
        {
            if (!IsOwner || !Driven) return;
            bool holdingNow = Bomb.Instance != null && Bomb.Instance.IsHeldBy(_state.PlayerId);
            if (holdingNow && !_wasHolderLocal) _becameHolderAt = Time.time;
            _wasHolderLocal = holdingNow;
            var phase = Phase;
            bool build = phase == GamePhase.Pick || phase == GamePhase.Place;
            if (_input != null) _input.Tick();
            SetBuildMode(build);
            if (build) { CancelCharge(); return; }

            bool frozen = Frozen;
            _intent = _bot != null ? _bot.Think() : ReadHumanIntent();
            UpdateDance();
            _move = frozen ? Vector2.zero : _intent.move;
            if (_move.magnitude < 0.2f) _move = Vector2.zero;
            _jumpHeld = !frozen && _intent.jumpHeld;
            // bas (S / flèche / stick) maintenu : on traverse la plateforme dès qu'on est dessus, même en courant
            // ou en chargeant un lancer (diagonale clavier comprise ; au stick, il faut viser franchement vers le bas)
            _dropHeld = !frozen && _move.y < -0.5f && -_move.y >= Mathf.Abs(_move.x) * 0.6f;
            if (!frozen && _intent.jumpPressed) _jumpBuffer = C.jumpBuffer;

            if (!frozen && !Stunned)
            {
                if (Mathf.Abs(_move.x) > 0.1f && Time.time > _wallJumpLockUntil) FacingRight = _move.x > 0;
                if (_intent.dashPressed && Time.time >= _dashReady) StartDash();
                if (_intent.punchPressed && Time.time >= _punchReady) DoPunch();
                UpdateCharge();
                if (_intent.tauntPressed && Time.time > _tauntUntil + 0.2f)
                {
                    var t = _state.SkinData.Get(AnimKey.Taunt);
                    _tauntUntil = Time.time + Mathf.Clamp(t != null ? t.Duration : 0.6f, 0.4f, 1.2f);
                    Taunted?.Invoke();
                }
            }
            else CancelCharge();

            if (phase == GamePhase.Lobby && !UiBlocksInput && _input != null)
            {
                if (_input.NextSkin.WasPressedThisFrame()) _state.CycleSkin(1);
                if (_input.NextVariant.WasPressedThisFrame()) _state.CycleVariant(1);
                if (_input.StartGame.WasPressedThisFrame() && IsServer) GameManager.Instance?.ServerTryStartGame();
            }
            if (phase == GamePhase.Lobby && IsServer && _input != null && !UiBlocksInput)
            {
                if (_input.AddBot.WasPressedThisFrame()) GameManager.Instance?.ServerAddBot();
                if (_input.RemoveBot.WasPressedThisFrame()) GameManager.Instance?.ServerRemoveBot();
            }
            if (phase == GamePhase.Results && IsServer && _input != null && _input.StartGame.WasPressedThisFrame())
                GameManager.Instance?.ServerBackToLobby();

            UpdateAnimState();
        }

        void SetBuildMode(bool build)
        {
            if (build) RestoreIgnored(true);
            if (_buildMode == build) return;
            _buildMode = build;
            Body.linearVelocity = Vector2.zero;
            Body.bodyType = build ? RigidbodyType2D.Kinematic : RigidbodyType2D.Dynamic;
            Box.enabled = !build;
        }

        // ================================================================ Lancer chargé

        void UpdateCharge()
        {
            var bomb = Bomb.Instance;
            bool canThrow = _state.IsHolder && bomb != null && bomb.State.Value == BombState.Held;
            if (!canThrow) { CancelCharge(); return; }

            if (!_charging && _intent.throwPressed)
            {
                _charging = true;
                _charge = 0f;
                _nextChargeTick = 0f;
            }
            if (!_charging) return;

            _charge = Mathf.Min(1f, _charge + Time.deltaTime / Mathf.Max(0.05f, C.throwChargeTime));
            // petit bip qui monte avec la charge
            if (_charge < 1f && Time.time >= _nextChargeTick && _state.IsMe)
            {
                _nextChargeTick = Time.time + 0.09f;
                AudioFx.Play(GameDatabase.I.sfx.charge, 0.35f, 0f, 0.8f + _charge * 1.2f);
            }
            byte q = (byte)Mathf.RoundToInt(_charge * 20f);
            if (_state.Charge.Value != q) _state.Charge.Value = q;

            if (!_intent.throwHeld)
            {
                float power = _charge;
                CancelCharge();
                TryThrow(power);
            }
        }

        void CancelCharge()
        {
            if (!_charging && _state.Charge.Value == 0) return;
            _charging = false;
            _charge = 0f;
            if (IsOwner && _state.IsSpawned && _state.Charge.Value != 0) _state.Charge.Value = 0;
        }

        void TryThrow(float power)
        {
            var bomb = Bomb.Instance;
            if (bomb == null || bomb.State.Value != BombState.Held) return;
            Vector2 hand = HandPosition;
            Vector2 dir = AimDirection(hand);
            bomb.RequestThrowRpc(_state.PlayerId, dir, hand, power);
            _throwAnimUntil = Time.time + 0.3f;
            Thrown?.Invoke();
            if (power > 0.85f && _state.IsMe) CameraRig.Punch(0.35f);
        }

        public static float ThrowSpeed(float power) => Mathf.Lerp(C.throwMinSpeed, C.throwMaxSpeed, Mathf.Pow(Mathf.Clamp01(power), 0.8f));

        // ================================================================ Coup de poing

        void DoPunch()
        {
            _punchReady = Time.time + C.punchCooldown;
            _punchAnimUntil = Time.time + 0.28f;
            Punched?.Invoke();

            Vector2 dir = _move.y > 0.6f && Mathf.Abs(_move.x) < 0.4f ? Vector2.up : new Vector2(FacingRight ? 1 : -1, 0);
            Bounds b = Box.bounds;
            Vector2 center = (Vector2)b.center + dir * 0.6f;
            Vector2 size = dir.y > 0 ? new Vector2(0.9f, 0.9f) : new Vector2(0.95f, 0.8f);

            // petit élan vers l'avant
            if (dir.y == 0 && !Stunned) Body.linearVelocity = new Vector2(Body.linearVelocity.x + dir.x * 3f, Body.linearVelocity.y);

            // joueurs
            PlayerState best = null;
            float bestDist = float.MaxValue;
            foreach (var h in Physics2D.OverlapBoxAll(center, size, 0f, Layers.PlayerMask))
            {
                var other = h != null ? h.GetComponentInParent<PlayerState>() : null;
                if (other == null || other == _state || other.Dead.Value) continue;
                float d = Vector2.Distance(other.BodyCenter, center);
                if (d < bestDist) { bestDist = d; best = other; }
            }
            if (best != null)
            {
                _state.PunchRpc(best.PlayerId, dir);
                if (_state.IsMe) TimeFx.Hitstop(0.07f);
            }

            // bombe libre ou en vol : on la renvoie (sans se l'attribuer : on l'a frappée avant d'être touché).
            // Juste reçue par lancer : la frappe peut encore la sauver (le serveur vérifie la fenêtre de latence).
            var bomb = Bomb.Instance;
            bool free = bomb != null && (bomb.State.Value == BombState.Loose || bomb.State.Value == BombState.Thrown)
                        && Vector2.Distance(bomb.VisualPosition, center) < 1f;
            bool justHit = bomb != null && bomb.IsHeldBy(_state.PlayerId) && Time.time - _becameHolderAt < 0.3f;
            if (free || justHit)
            {
                Vector2 aim = _intent.hasAim ? _intent.aim
                    : _input != null && _input.MouseActive ? (_input.MouseWorld(CameraRig.Cam) - (Vector2)b.center) : dir + Vector2.up * 0.35f;
                _state.PunchBombRpc(aim.normalized, center);
                if (_state.IsMe) TimeFx.Hitstop(0.05f);
            }

        }

        // ================================================================ Physique (FixedUpdate)

        void FixedUpdate()
        {
            if (!IsOwner || !Driven || _buildMode) return;
            float dt = Time.fixedDeltaTime;

            // filet de sécurité : sorti de l'arène → retour au spawn
            var arena = ArenaMap.Instance;
            if (arena != null)
            {
                Vector2 p = Body.position;
                if (p.y < arena.origin.y - 2f || p.y > arena.origin.y + arena.Size.y + 4f || p.x < arena.origin.x - 2f || p.x > arena.origin.x + arena.Size.x + 2f)
                {
                    Teleport(arena.SpawnPosition(_state.Slot.Value));
                    return;
                }
                // carte des îles : l'eau tue (le serveur renvoie au spawn)
                if (arena.IsUnderWater(p, 0.3f)) _state.LocalDrown();
            }

            Vector2 v = Body.linearVelocity;
            // vitesse propre au joueur (sans l'entraînement d'une plateforme mobile)
            v.x -= _lastCarry.x;

            RestoreIgnored(false);

            GroundCheck(v);
            WallCheck();
            if (Grounded)
            {
                _coyote = C.coyoteTime;
                _airJumpsLeft = C.airJumps;
                if (!_wasGrounded && v.y <= 0.1f)
                {
                    _landUntil = Time.time + 0.12f;
                    Landed?.Invoke();
                }
            }
            else _coyote -= dt;
            _wasGrounded = Grounded;
            _jumpBuffer -= dt;

            if (_wallDir != 0) { _wallCoyote = C.wallCoyote; _lastWallDir = _wallDir; }
            else _wallCoyote -= dt;

            bool stunned = Stunned;
            bool frozen = Frozen;
            float slow = RumPuddle.SlowAt(Box != null ? Box.bounds : new Bounds(Body.position, Vector3.one * 0.6f));
            WallSlideDir = 0;

            if (IsDashing && !stunned)
            {
                v = _dashDir * C.dashSpeed;
            }
            else
            {
                float mult = slow;
                if (_state.IsHolder) mult *= C.holderSpeedMultiplier;
                if (_state.IsImmune) mult *= C.immuneSpeedMultiplier;
                if (_state.HasBoost) mult *= C.speedBoostMultiplier;
                if (_charging) mult *= C.chargeMoveMultiplier;
                float target = (stunned || frozen) ? 0f : _move.x * C.moveSpeed * mult;
                bool accelerating = Mathf.Abs(target) > 0.01f;
                float accel = Grounded ? (accelerating ? C.groundAccel : C.groundDecel) : (accelerating ? C.airAccel : C.airDecel);
                if (Time.time < _knockLockUntil || Time.time < _launchLockUntil) accel *= 0.2f;
                if (Time.time < _wallJumpLockUntil) accel *= 0.3f;
                v.x = Mathf.MoveTowards(v.x, target, accel * dt);

                if (_dropHeld && Grounded && !stunned && !frozen && TryDropThrough())
                {
                    v.y = Mathf.Min(v.y, -3f);
                    Grounded = false;
                }

                if (_jumpBuffer > 0f && !stunned && !frozen)
                {
                    if (_move.y < -0.5f && Grounded && TryDropThrough())
                    {
                        _jumpBuffer = 0f;
                        v.y = -3f;
                    }
                    else if (_coyote > 0f)
                    {
                        v.y = C.jumpVelocity * Mathf.Lerp(0.65f, 1f, slow);
                        _coyote = 0f;
                        _jumpBuffer = 0f;
                        Grounded = false;
                        Jumped?.Invoke();
                    }
                    else if (_wallCoyote > 0f && _lastWallDir != 0)
                    {
                        // wall-jump : on repart à l'opposé du mur, double saut rechargé
                        v = new Vector2(-_lastWallDir * C.wallJumpX, C.wallJumpY);
                        FacingRight = _lastWallDir < 0;
                        _wallJumpLockUntil = Time.time + C.wallJumpLock;
                        _wallCoyote = 0f;
                        _jumpBuffer = 0f;
                        _airJumpsLeft = C.airJumps;
                        WallJumped?.Invoke();
                    }
                    else if (_airJumpsLeft > 0)
                    {
                        v.y = C.airJumpVelocity;
                        _airJumpsLeft--;
                        _jumpBuffer = 0f;
                        AirJumped?.Invoke();
                    }
                }

                float g = C.gravity;
                if (v.y < 0f) g *= C.fallGravityMult;
                else if (v.y > 0f && !_jumpHeld && Time.time > _launchLockUntil) g *= C.lowJumpGravityMult;
                if (Mathf.Abs(v.y) < C.apexThreshold && _jumpHeld) g *= C.apexGravityMult;
                if (v.y < 0 && _move.y < -0.5f && !frozen) g *= 1.4f; // chute rapide
                v.y -= g * dt;
                v.y = Mathf.Max(v.y, -C.maxFallSpeed);

                // wall-slide : on glisse lentement en poussant contre un mur
                if (!Grounded && _wallDir != 0 && _move.x * _wallDir > 0.3f && v.y < 0f && !stunned && !frozen)
                {
                    v.y = Mathf.Max(v.y, -C.wallSlideSpeed);
                    WallSlideDir = _wallDir;
                    FacingRight = _wallDir < 0;
                }
            }

            // souffle des ventilateurs
            v += Fan.ForceAt(Body.position + new Vector2(0, 0.4f)) * dt;

            // entraînement par une plateforme mobile
            Vector2 carry = Grounded && _platform != null ? _platform.Velocity : Vector2.zero;
            v.x += carry.x;
            if (carry.y < 0f && Grounded && v.y <= 0.01f) v.y = carry.y;
            _lastCarry = carry;

            Body.linearVelocity = v;

            if (_state.IsHolder && !stunned && !frozen && Time.time >= _nextTagCheck) CheckTag();
        }

        void GroundCheck(Vector2 v)
        {
            Bounds b = Box.bounds;
            var center = new Vector2(b.center.x, b.min.y - 0.04f);
            var size = new Vector2(b.size.x * 0.9f, 0.08f);
            Grounded = false;
            _platform = null;
            if (v.y > 0.1f + Mathf.Max(0f, _lastCarry.y)) return;
            foreach (var h in Physics2D.OverlapBoxAll(center, size, 0f, Layers.SolidMask))
            {
                if (h == null || h.isTrigger || IsIgnored(h)) continue;
                Grounded = true;
                var mp = h.GetComponentInParent<MovingPlatform>();
                if (mp == null) { var carried = h.GetComponentInParent<Placeable>(); if (carried != null) mp = carried.Carrier; }
                if (mp != null) _platform = mp;
            }
        }

        void WallCheck()
        {
            _wallDir = 0;
            if (Grounded) return;
            Bounds b = Box.bounds;
            var size = new Vector2(0.08f, b.size.y * 0.6f);
            float y = b.center.y;
            if (Physics2D.OverlapBox(new Vector2(b.max.x + 0.05f, y), size, 0f, Layers.WallMask) != null) _wallDir = 1;
            else if (Physics2D.OverlapBox(new Vector2(b.min.x - 0.05f, y), size, 0f, Layers.WallMask) != null) _wallDir = -1;
        }

        bool TryDropThrough()
        {
            Bounds b = Box.bounds;
            var hits = Physics2D.OverlapBoxAll(new Vector2(b.center.x, b.min.y - 0.05f), new Vector2(b.size.x * 0.9f, 0.1f), 0f, 1 << Layers.OneWay);
            bool any = false;
            // toutes les plateformes sous les pieds (deux plateformes qui se touchent : on passe les deux)
            foreach (var h in hits)
            {
                if (h == null || h.isTrigger) continue;
                Physics2D.IgnoreCollision(Box, h, true);
                int i = _ignored.FindIndex(e => e.col == h);
                if (i >= 0) _ignored[i] = (h, Time.time + 0.3f);
                else _ignored.Add((h, Time.time + 0.3f));
                any = true;
            }
            return any;
        }

        bool IsIgnored(Collider2D c)
        {
            for (int i = 0; i < _ignored.Count; i++) if (_ignored[i].col == c) return true;
            return false;
        }

        /// <summary>Réactive les plateformes traversées (expirées, ou toutes : téléportation, nouvelle manche...).</summary>
        void RestoreIgnored(bool all)
        {
            for (int i = _ignored.Count - 1; i >= 0; i--)
            {
                var e = _ignored[i];
                if (!all && Time.time <= e.until) continue;
                if (e.col != null && Box != null) Physics2D.IgnoreCollision(Box, e.col, false);
                _ignored.RemoveAt(i);
            }
        }

        void StartDash()
        {
            Vector2 dir = _move.sqrMagnitude > 0.1f ? _move.normalized : new Vector2(FacingRight ? 1 : -1, 0);
            if (Grounded && dir.y < 0) dir.y = 0;
            _dashDir = dir.normalized;
            _dashUntil = Time.time + C.dashDuration;
            _dashReady = Time.time + C.dashCooldown;
            Dashed?.Invoke();
        }

        /// <summary>Passe au contact : on demande au serveur, qui valide distance et immunité.</summary>
        void CheckTag()
        {
            var gm = GameManager.Instance;
            if (gm != null && gm.IsInfection && _state.Infected.Value)
            {
                // mode Infection : chaque survivant touché devient une bombe
                Bounds ib = Box.bounds;
                foreach (var h in Physics2D.OverlapBoxAll(ib.center, (Vector2)ib.size + new Vector2(0.2f, 0.1f), 0f, Layers.PlayerMask))
                {
                    var other = h != null ? h.GetComponentInParent<PlayerState>() : null;
                    if (other == null || other == _state || other.Dead.Value || other.IsImmune || other.Infected.Value) continue;
                    gm.InfectRpc(_state.PlayerId, other.PlayerId);
                    _nextTagCheck = Time.time + 0.15f;
                    return;
                }
                return;
            }
            var bomb = Bomb.Instance;
            if (bomb == null || bomb.State.Value != BombState.Held) return;
            Bounds b = Box.bounds;
            var hits = Physics2D.OverlapBoxAll(b.center, (Vector2)b.size + new Vector2(0.2f, 0.1f), 0f, Layers.PlayerMask);
            foreach (var h in hits)
            {
                var other = h != null ? h.GetComponentInParent<PlayerState>() : null;
                if (other == null || other == _state || other.Dead.Value || other.IsImmune) continue;
                bomb.RequestTagRpc(_state.PlayerId, other.PlayerId);
                _nextTagCheck = Time.time + 0.15f;
                return;
            }
        }

        /// <summary>Direction de visée : souris si active, sinon stick droit, sinon direction de marche.</summary>
        public Vector2 AimDirection(Vector2 from)
        {
            Vector2 dir;
            if (_intent.hasAim || _input == null)
            {
                dir = _intent.hasAim ? _intent.aim : new Vector2(FacingRight ? 1 : -1, C.throwUpBias);
            }
            else if (_input.MouseActive)
            {
                dir = _input.MouseWorld(CameraRig.Cam) - from;
            }
            else
            {
                Vector2 aim = _input.Aim.ReadValue<Vector2>();
                if (aim.sqrMagnitude > 0.2f) dir = aim;
                else
                {
                    dir = _move.sqrMagnitude > 0.1f ? _move : new Vector2(FacingRight ? 1 : -1, 0);
                    dir.y += C.throwUpBias;
                }
            }
            if (dir.sqrMagnitude < 0.001f) dir = new Vector2(FacingRight ? 1 : -1, C.throwUpBias);
            return dir.normalized;
        }

        public Vector2 HandPosition
        {
            get
            {
                Vector2 o = _state.SkinData.handOffset;
                bool right = IsOwner ? FacingRight : _state.Visual.FacingRight;
                return (Vector2)transform.position + new Vector2(right ? o.x : -o.x, o.y);
            }
        }

        public void ApplyKnockback(Vector2 velocity, float stun)
        {
            if (!IsOwner) return;
            _dashUntil = 0f;
            CancelCharge();
            Body.linearVelocity = velocity;
            _knockLockUntil = Time.time + 0.25f;
            _localStunUntil = Mathf.Max(_localStunUntil, Time.time + stun);
            Grounded = false;
        }

        /// <summary>Propulsion (ressort) : vitesse imposée, double saut rechargé, sans étourdir.</summary>
        public void Launch(Vector2 velocity)
        {
            if (!IsOwner) return;
            _dashUntil = 0f;
            Vector2 v = Body.linearVelocity;
            if (Mathf.Abs(velocity.x) > 0.1f) v.x = velocity.x;
            if (Mathf.Abs(velocity.y) > 0.1f) v.y = velocity.y;
            Body.linearVelocity = v;
            _launchLockUntil = Time.time + 0.25f;
            _airJumpsLeft = C.airJumps;
            _coyote = 0f;
            Grounded = false;
        }

        /// <param name="keepMomentum">Vrai pour les portes magiques : on ressort avec son élan, sans perdre sa charge.</param>
        public void Teleport(Vector2 pos, bool keepMomentum = false)
        {
            if (!IsOwner) return;
            Vector2 v = Body.linearVelocity;
            SetBuildMode(false);
            _lastCarry = Vector2.zero;
            if (!keepMomentum)
            {
                _dashUntil = 0f;
                _localStunUntil = 0f;
                CancelCharge();
            }
            Body.position = pos;
            transform.position = pos;
            Body.linearVelocity = keepMomentum ? v : Vector2.zero;
            var nt = GetComponent<NetworkTransform>();
            if (nt != null) nt.Teleport(pos, Quaternion.identity, transform.localScale);
            if (!keepMomentum) RestoreIgnored(true);
        }

        // Contacts avec les objets posés : détectés uniquement par le propriétaire (précis malgré la latence)
        void OnTriggerEnter2D(Collider2D c) => Touch(c);
        void OnTriggerStay2D(Collider2D c) => Touch(c);
        void OnCollisionEnter2D(Collision2D c) => Touch(c.collider);
        void OnCollisionStay2D(Collision2D c) => Touch(c.collider);

        void Touch(Collider2D c)
        {
            if (!IsOwner || _buildMode || c == null) return;
            var placeable = c.GetComponentInParent<Placeable>();
            if (placeable != null && placeable.IsSpawned) placeable.OnLocalPlayerTouch(_state, c);
        }

        // ================================================================ Danses (B)

        /// <summary>Danse en cours : 0 = aucune, 1..4 = Disco, Vague, Ressort, Toupie.</summary>
        public int Dance { get; private set; }
        public const int DanceCount = 4;
        public event System.Action<int> DanceStarted;

        /// <summary>B lance une danse, rappuyer passe à la suivante ; bouger, sauter ou agir l'arrête.</summary>
        void UpdateDance()
        {
            if (_state.Dead.Value || Stunned) { Dance = 0; return; }
            var phase = Phase;
            bool allowed = phase == GamePhase.Lobby || phase == GamePhase.Playing || phase == GamePhase.Countdown || phase == GamePhase.Results;
            if (!allowed) { Dance = 0; return; }
            if (_intent.dancePressed && Grounded)
            {
                Dance = Dance % DanceCount + 1;
                _danceTick = 0f;
                DanceStarted?.Invoke(Dance);
                return;
            }
            if (Dance == 0) return;
            bool frozen = Frozen;
            bool action = !frozen && (Mathf.Abs(_intent.move.x) > 0.3f || _intent.jumpPressed || _intent.dashPressed || _intent.punchPressed || _intent.throwPressed || _intent.tauntPressed);
            if (action || !Grounded || _charging) Dance = 0;
        }

        float _danceTick;

        void UpdateAnimState()
        {
            var v = Body.linearVelocity - _lastCarry;
            bool holder = _state.IsHolder;
            AnimKey k;
            if (_state.Dead.Value) k = AnimKey.DeadHit;
            else if (Stunned) k = AnimKey.Hit;
            else if (Time.time < _punchAnimUntil) k = AnimKey.Punch;
            else if (Time.time < _throwAnimUntil && _state.SkinData.Get(AnimKey.Throw) != null) k = AnimKey.Throw;
            else if (Time.time < _tauntUntil) k = AnimKey.Taunt;
            else if (Dance > 0 && Grounded) k = (AnimKey)((int)AnimKey.Dance1 + Dance - 1);
            else if (IsDashing) k = AnimKey.Dash;
            else if (WallSlideDir != 0) k = AnimKey.WallSlide;
            else if (!Grounded) k = v.y > 0.1f ? AnimKey.Jump : AnimKey.Fall;
            else if (Time.time < _landUntil) k = AnimKey.Ground;
            else if (Mathf.Abs(v.x) > 0.6f) k = holder ? AnimKey.HoldRun : AnimKey.Run;
            else k = holder ? AnimKey.HoldIdle : AnimKey.Idle;
            byte packed = (byte)((byte)k | (FacingRight ? 0x80 : 0));
            if (_state.Anim.Value != packed) _state.Anim.Value = packed;
        }
    }
}
