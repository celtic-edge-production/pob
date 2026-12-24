using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// The black screen between the menu and a room. It stays while the scene changes, and opens by itself once the local player is in the
    /// lobby. The menu opens it when the room could not be reached. Also used when the room moves to another map.
    /// </summary>
    public class LoadingCurtain : MonoBehaviour
    {
        const float Fade = 0.3f;
        /// <summary>The player has been there for this long: the camera and the HUD had time to settle.</summary>
        const float Settle = 0.25f;
        /// <summary>In the arena without a player for this long: something is wrong, better to see it than to stay in the dark.</summary>
        const float GiveUp = 15f;
        const float CancelAfter = 3f;

        static LoadingCurtain _i;

        CanvasGroup _group;
        Text _title, _detail;
        bool _closed;
        float _wait, _there, _arena;
        string _doing;
        ArenaMap _left;
        TaskCompletionSource<bool> _covered;

        /// <summary>Darkens the screen. The task ends when nothing can be seen behind.</summary>
        public static Task Close(string title, string detail)
        {
            if (_i == null) _i = Build();
            _i.gameObject.SetActive(true);
            _i._title.text = title;
            _i._detail.text = _i._doing = detail;
            _i._closed = true;
            _i._left = ArenaMap.Instance; // moving to another map: the player of the old one does not count
            _i._wait = _i._there = _i._arena = 0f;
            _i._covered?.TrySetResult(false);
            _i._covered = new TaskCompletionSource<bool>();
            return _i._covered.Task;
        }

        /// <summary>The screen is dark, or on its way.</summary>
        public static bool Busy => _i != null && _i.gameObject.activeSelf;

        /// <summary>Shows the game again (nothing if the screen is not dark).</summary>
        public static void Open()
        {
            if (_i == null) return;
            _i._closed = false;
            _i._covered?.TrySetResult(false);
        }

        static LoadingCurtain Build()
        {
            var canvas = UI.Canvas("Curtain", 200); // over the menu and the HUD
            DontDestroyOnLoad(canvas.gameObject);
            var c = canvas.gameObject.AddComponent<LoadingCurtain>();
            c._group = canvas.gameObject.AddComponent<CanvasGroup>();
            c._group.alpha = 0f;
            var black = UI.Stretch(canvas.transform, "black").gameObject.AddComponent<Image>();
            black.color = new Color(0.05f, 0.045f, 0.07f);
            black.raycastTarget = true;
            var page = MenuStage.Create(canvas.transform, "page", true);
            MenuKit.Animated(page, MenuKit.Sheet("bomb", 10, 16f), 912, 356, 3f);
            c._title = MenuKit.Label(page, "", 88, MenuKit.Cream, TextAnchor.MiddleCenter, 160, 528, 1600, 110);
            c._detail = MenuKit.Label(page, "", 32, UI.Muted, TextAnchor.MiddleCenter, 160, 650, 1600, 50, false);
            return c;
        }

        void Update()
        {
            // the long image of a loading does not count as time spent
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _group.alpha = Mathf.Clamp01(_group.alpha + (_closed ? dt : -dt) / Fade);
            if (!_closed)
            {
                if (_group.alpha <= 0f) gameObject.SetActive(false);
                return;
            }
            if (_group.alpha < 1f) return;
            _covered?.TrySetResult(true);

            _wait += dt;
            var arena = ArenaMap.Instance;
            if (NetBootstrap.IsGameScene(SceneManager.GetActiveScene().name) && arena != null && arena != _left)
            {
                _arena += dt;
                _there = PlayerState.Local != null ? _there + dt : 0f;
                if (_there > Settle || _arena > GiveUp) Open();
                return;
            }
            // the room never moved
            if (arena != null && _wait > GiveUp * 2f) { Open(); return; }
            // a host that does not answer: the player is not stuck here until the network gives up
            var b = NetBootstrap.I;
            bool stoppable = _wait > CancelAfter && b != null && b.Net.IsListening && !b.Net.IsServer;
            _detail.text = stoppable ? Loc.T("keys.cancel", MenuFocus.UsingGamepad ? PadStyle.BackName : Loc.T("key.escape")) : _doing;
            if (stoppable && CancelPressed()) b.Leave();
        }

        static bool CancelPressed()
        {
            var k = Keyboard.current;
            var g = Gamepad.current;
            return (k != null && k.escapeKey.wasPressedThisFrame) || (g != null && PadStyle.Back(g).wasPressedThisFrame);
        }
    }
}
