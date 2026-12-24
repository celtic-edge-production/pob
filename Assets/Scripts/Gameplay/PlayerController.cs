using Unity.Netcode;
using Unity.Netcode.Components;
using System.Collections.Generic;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Platformer run by the owner (client authority on movement). Split in three files:
    /// <list type="bullet">
    /// <item>PlayerController.cs: state, input (Update), outside pushes (knockback, spring, teleport), animation and dances.</item>
    /// <item>PlayerController.Movement.cs: physics (FixedUpdate): run, jump with coyote time and buffer, double jump,
    /// wall-slide / wall-jump, dash, dropping through platforms, environment (moving platforms, puddles, fans).</item>
    /// <item>PlayerController.Actions.cs: charged throw, punch, pass on contact.</item>
    /// </list>
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public partial class PlayerController : NetworkBehaviour
    {
        public Rigidbody2D Body { get; private set; }
        public BoxCollider2D Box { get; private set; }
        public bool Grounded { get; private set; }
        public bool FacingRight { get; private set; } = true;
        public bool IsDashing => Time.time < _dashUntil;
        public bool IsCharging => _charging;
        public float ChargeAmount => _charge;
        /// <summary>-1 wall on the left, +1 wall on the right, 0 none (while wall-sliding).</summary>
        public int WallSlideDir { get; private set; }
        public GameInput Input => _input;
        public bool IsBotDriven => _bot != null;
        public bool CanDash => Time.time >= _dashReady;
        public bool CanPunch => Time.time >= _punchReady;
        public int AirJumpsLeft => _airJumpsLeft;
        public bool OnWall => _wallDir != 0;
        /// <summary>Frozen by the UI (pause menu, results).</summary>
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
        /// Platforms dropped through, to collide with again. A list rather than a single reference: when chaining
        /// two drops, an older version forgot to restore the first one, which stayed passable for ever.
        /// </summary>
        readonly List<(Collider2D col, float until)> _ignored = new List<(Collider2D, float)>();
        bool _buildMode;
        // down held: drop through the platform
        bool _dropHeld;

        // wall-jump
        int _wallDir, _lastWallDir;
        float _wallCoyote, _wallJumpLockUntil;
        // charged throw
        bool _charging;
        float _charge, _nextChargeTick;
        // environment
        MovingPlatform _platform;
        Vector2 _lastCarry;
        float _launchLockUntil;
        // when the local player last became the holder (a punch right after may still save him)
        float _becameHolderAt = -10f;
        bool _wasHolderLocal;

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
                if (_bot == null) _input = new GameInput(Couch.Active);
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
                return (UiBlocksInput && _bot == null) || Couch.Frozen || _state.Dead.Value || p == GamePhase.Countdown || p == GamePhase.Explosion || p == GamePhase.Results;
            }
        }

        bool Stunned => Time.time < _localStunUntil || _state.IsStunned;

        // ================================================================ Input (Update)

        bool Driven => _input != null || _bot != null;

        ControlIntent ReadHumanIntent()
        {
            // a click on the lobby's panels is not a throw
            var events = UnityEngine.EventSystems.EventSystem.current;
            bool onPanel = _input.MouseActive && Phase == GamePhase.Lobby && events != null && events.IsPointerOverGameObject();
            return new ControlIntent
            {
                move = _input.Move.ReadValue<Vector2>(),
                jumpPressed = _input.Jump.WasPressedThisFrame(),
                jumpHeld = _input.Jump.IsPressed(),
                dashPressed = _input.Dash.WasPressedThisFrame(),
                punchPressed = !onPanel && _input.Punch.WasPressedThisFrame(),
                throwPressed = !onPanel && _input.Throw.WasPressedThisFrame(),
                throwHeld = _input.Throw.IsPressed(),
                tauntPressed = _input.Taunt.WasPressedThisFrame(),
                dancePressed = !UiBlocksInput && _input.Dance.WasPressedThisFrame(),
            };
        }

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
            // down held (S / arrow / stick): drop through the platform as soon as we stand on it, even running
            // or charging a throw (keyboard diagonal included; with a stick, aim clearly down)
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

            UpdateLobbyKeys(phase);
            UpdateAnimState();
        }

        /// <summary>Lobby and results keys: skins, bots, start, rematch.</summary>
        void UpdateLobbyKeys(GamePhase phase)
        {
            if (_input == null) return;
            if (phase == GamePhase.Lobby && !UiBlocksInput)
            {
                if (_input.NextSkin.WasPressedThisFrame()) _state.CycleSkin(1);
                if (_input.NextVariant.WasPressedThisFrame()) _state.CycleVariant(1);
                if (_input.StartGame.WasPressedThisFrame() && IsServer) GameManager.Instance?.ServerTryStartGame();
            }
            if (phase == GamePhase.Lobby && IsServer && !UiBlocksInput)
            {
                if (_input.AddBot.WasPressedThisFrame()) GameManager.Instance?.ServerAddBot();
                if (_input.RemoveBot.WasPressedThisFrame()) GameManager.Instance?.ServerRemoveBot();
            }
            if (phase == GamePhase.Results && IsServer && !ResultsShow.Playing && _input.StartGame.WasPressedThisFrame())
                GameManager.Instance?.ServerBackToLobby();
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

        // ================================================================ Aim and hand

        /// <summary>Aim direction: mouse if active, else right stick, else walk direction.</summary>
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

        // ================================================================ Outside pushes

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

        /// <summary>Spring launch: velocity forced, double jump refilled, no stun.</summary>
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

        /// <param name="keepMomentum">True for magic doors: you come out with your momentum, without losing your charge.</param>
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

        // Contacts with placed items: detected by the owner only (accurate despite the lag)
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

        // ================================================================ Dances (B)

        /// <summary>Current dance: 0 = none, 1..4 = Disco, Wave, Spring, Spin.</summary>
        public int Dance { get; private set; }
        public const int DanceCount = 4;
        public event System.Action<int> DanceStarted;

        /// <summary>B starts a dance, pressing again goes to the next one; moving, jumping or acting stops it.</summary>
        void UpdateDance()
        {
            if (_state.Dead.Value || Stunned) { Dance = 0; return; }
            var phase = Phase;
            bool allowed = phase == GamePhase.Lobby || phase == GamePhase.Playing || phase == GamePhase.Countdown || phase == GamePhase.Results;
            if (!allowed) { Dance = 0; return; }
            if (_intent.dancePressed && Grounded)
            {
                Dance = Dance % DanceCount + 1;
                DanceStarted?.Invoke(Dance);
                return;
            }
            if (Dance == 0) return;
            bool frozen = Frozen;
            bool action = !frozen && (Mathf.Abs(_intent.move.x) > 0.3f || _intent.jumpPressed || _intent.dashPressed || _intent.punchPressed || _intent.throwPressed || _intent.tauntPressed);
            if (action || !Grounded || _charging) Dance = 0;
        }

        // ================================================================ Animation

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
