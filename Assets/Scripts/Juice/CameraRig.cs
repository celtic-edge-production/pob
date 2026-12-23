using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Camera framing the arena, with shake (trauma) and "punch" zoom.
    /// On a big map it follows the local player (or his cursor while building), kept inside the walls.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CameraRig : MonoBehaviour
    {
        static CameraRig _instance;
        public Vector2 arenaSize = new Vector2(30, 17);
        public Vector2 arenaCenter;
        public float margin = 0.2f;
        public float maxShakeOffset = 0.45f;
        public float maxShakeAngle = 2.5f;
        [Header("Cadrage automatique")]
        [Tooltip("Hauteur visible minimale (cases) : zoom maximal quand les joueurs sont groupés.")]
        public float minViewHeight = 12f;
        [Tooltip("Marge autour du groupe de joueurs (cases, horizontal / vertical).")]
        public Vector2 framePadding = new Vector2(4f, 3f);
        [Tooltip("Vitesse de lissage du zoom et du déplacement.")]
        public float zoomSmoothing = 2.5f, moveSmoothing = 4f;
        // kept for existing scenes (old follow mode settings)
        [HideInInspector] public float followAboveHeight = 22f;
        [HideInInspector] public float followViewHeight = 19f;

        Vector2 _follow;
        bool _followInit;
        float _size;
        /// <summary>True when the camera does not show the whole map (off-screen bomb marker useful).</summary>
        public static bool IsFollowing => _instance != null && _instance._partial;
        bool _partial;

        Camera _cam;
        float _trauma;
        float _baseSize;
        float _punch, _punchVel;
        Vector2 _focus, _focusTarget;
        float _focusWeight, _focusWeightTarget;

        public static Camera Cam => _instance != null ? _instance._cam : Camera.main;

        void Awake()
        {
            _instance = this;
            _cam = GetComponent<Camera>();
        }

        void OnDestroy() { if (_instance == this) _instance = null; }

        /// <summary>
        /// Rectangle to frame: every living player (and the bomb flying or on the ground); while placing,
        /// the cursors of this screen's players; while picking and on the results, the whole map.
        /// </summary>
        bool FrameTargets(out Vector2 min, out Vector2 max)
        {
            var lo = new Vector2(float.MaxValue, float.MaxValue);
            var hi = new Vector2(float.MinValue, float.MinValue);
            min = lo; max = hi;
            var gm = GameManager.Instance;
            var phase = gm != null ? gm.Phase.Value : GamePhase.Lobby;
            if (phase == GamePhase.Pick || phase == GamePhase.Results) return false;
            int n = 0;
            void Add(Vector2 p) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); n++; }
            if (phase == GamePhase.Place)
            {
                var bm = BuildManager.Instance;
                if (bm != null) foreach (var c in bm.LocalCursors) Add(c);
                foreach (var p in PlayerState.ById.Values)
                    if (p != null && p.Visual != null) Add(p.BodyCenter);
                min = lo; max = hi;
                return n > 0;
            }
            foreach (var p in PlayerState.ById.Values)
            {
                if (p == null || p.Visual == null) continue;
                if (p.Dead.Value && phase == GamePhase.Playing) continue;
                Add(p.BodyCenter + Vector2.up * 0.4f);
            }
            var bomb = Bomb.Instance;
            if (bomb != null && (bomb.State.Value == BombState.Thrown || bomb.State.Value == BombState.Loose)) Add(bomb.body.position);
            min = lo; max = hi;
            return n > 0;
        }

        public static void Shake(float trauma)
        {
            if (_instance != null) _instance._trauma = Mathf.Clamp01(_instance._trauma + trauma * Profile.Data.screenShake);
        }

        /// <summary>Short zoom (positive = zoom in), scaled by the screen shake option.</summary>
        public static void Punch(float amount)
        {
            if (_instance != null) _instance._punchVel += amount * 6f * Profile.Data.screenShake;
        }

        /// <summary>Slightly recentres the camera on a point (explosion, victory).</summary>
        public static void Focus(Vector2 point, float weight)
        {
            if (_instance == null) return;
            _instance._focusTarget = point;
            _instance._focusWeightTarget = weight;
        }

        void LateUpdate()
        {
            float aspect = Mathf.Max(0.5f, _cam.aspect);
            // the widest framing possible without leaving the map
            float maxSize = Mathf.Min(arenaSize.y * 0.5f, arenaSize.x * 0.5f / aspect);
            float minSize = Mathf.Min(minViewHeight * 0.5f, maxSize);
            Vector2 amin = arenaCenter - arenaSize * 0.5f, amax = arenaCenter + arenaSize * 0.5f;

            float wantSize;
            Vector2 wantCenter;
            if (FrameTargets(out var tmin, out var tmax))
            {
                tmin -= framePadding;
                tmax += framePadding;
                Vector2 span = tmax - tmin;
                wantSize = Mathf.Clamp(Mathf.Max(span.y * 0.5f, span.x * 0.5f / aspect), minSize, maxSize);
                wantCenter = (tmin + tmax) * 0.5f;
            }
            else
            {
                wantSize = maxSize;
                wantCenter = arenaCenter;
            }

            float dtl = Time.unscaledDeltaTime;
            if (!_followInit) { _followInit = true; _size = wantSize; _follow = wantCenter; }
            _size = Mathf.Lerp(_size, wantSize, 1f - Mathf.Exp(-zoomSmoothing * dtl));
            _follow = Vector2.Lerp(_follow, wantCenter, 1f - Mathf.Exp(-moveSmoothing * dtl));
            _baseSize = _size;
            // bounds: never show outside the map
            float hh = _baseSize, hw = _baseSize * aspect;
            _follow.x = hw * 2f >= arenaSize.x ? arenaCenter.x : Mathf.Clamp(_follow.x, amin.x + hw, amax.x - hw);
            _follow.y = hh * 2f >= arenaSize.y ? arenaCenter.y : Mathf.Clamp(_follow.y, amin.y + hh, amax.y - hh);
            _partial = _baseSize < Mathf.Max(arenaSize.y * 0.5f, arenaSize.x * 0.5f / aspect) - 0.3f;
            Vector2 baseCenter = _follow;
            bool follow = true;

            float dt = Time.unscaledDeltaTime;
            // zoom spring
            _punchVel += (-_punch * 220f - _punchVel * 18f) * dt;
            _punch += _punchVel * dt;

            _focusWeight = Mathf.MoveTowards(_focusWeight, _focusWeightTarget, dt * 2.5f);
            _focus = Vector2.Lerp(_focus, _focusTarget, dt * 8f);
            if (_focusWeightTarget > 0) _focusWeightTarget = Mathf.MoveTowards(_focusWeightTarget, 0, dt * 0.4f);

            float shake = _trauma * _trauma;
            float t = Time.unscaledTime * 22f;
            Vector2 off = new Vector2(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f) * 2f * maxShakeOffset * shake;
            float ang = (Mathf.PerlinNoise(t, t * 0.5f) - 0.5f) * 2f * maxShakeAngle * shake;
            _trauma = Mathf.Max(0, _trauma - dt * 1.4f);

            Vector2 center = Vector2.Lerp(baseCenter, _focus, _focusWeight * (follow ? 0.6f : 0.35f)) + off;
            float size = Mathf.Min(_baseSize * (1f - _punch * 0.08f - _focusWeight * 0.12f), maxSize);
            _cam.orthographicSize = size;
            // last reframing (focus, shake): always inside the map
            float fh = size, fw = size * aspect;
            center.x = fw * 2f >= arenaSize.x ? arenaCenter.x : Mathf.Clamp(center.x, amin.x + fw, amax.x - fw);
            center.y = fh * 2f >= arenaSize.y ? arenaCenter.y : Mathf.Clamp(center.y, amin.y + fh, amax.y - fh);
            transform.SetPositionAndRotation(new Vector3(center.x, center.y, -10f), Quaternion.Euler(0, 0, ang));
        }
    }
}
