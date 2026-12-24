using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// "Succès débloqué !": a strip of paper that comes down at the top of the screen, stays a moment and goes back up; several take their turn.
    /// Lives as long as the game (added by <see cref="NetBootstrap"/>), over the menu as well as a game.
    /// </summary>
    public class AchievementToast : MonoBehaviour
    {
        // seconds
        const float Down = 0.28f, Stay = 3f, Up = 0.22f;
        const float Width = 640f, Height = 132f, Top = 40f;

        readonly Queue<Achievements.Achievement> _waiting = new Queue<Achievements.Achievement>();
        RectTransform _strip;
        Image _icon;
        Text _name, _title;
        float _t = -1f;

        void Awake()
        {
            Achievements.Unlocked += Add;
            SceneManager.sceneLoaded += OnScene;
        }

        void OnDestroy()
        {
            Achievements.Unlocked -= Add;
            SceneManager.sceneLoaded -= OnScene;
            Achievements.Save();
        }

        // a game left before its end: what was done in it still counts
        void OnScene(Scene scene, LoadSceneMode mode) => Achievements.Save();

        void OnApplicationQuit() => Achievements.Save();

        void Add(Achievements.Achievement a) => _waiting.Enqueue(a);

        void Build()
        {
            var canvas = UI.Canvas("Achievement", 150); // over the menu and the HUD, under the loading curtain
            canvas.transform.SetParent(transform, false);
            // it must never catch a click
            Destroy(canvas.GetComponent<GraphicRaycaster>());
            var top = new Vector2(0.5f, 1f);
            _strip = UI.Rect(canvas.transform, "strip", top, top, Vector2.zero, new Vector2(Width, Height));
            MenuKit.Block(_strip, "shadow", new Color(0.08f, 0.07f, 0.1f, 0.5f), 0, 10, Width, Height);
            MenuKit.Block(_strip, "line", MenuKit.Ink, 0, 0, Width, Height);
            MenuKit.Block(_strip, "paper", MenuKit.Parchment, 6, 6, Width - 12, Height - 12);
            MenuKit.Block(_strip, "edge", MenuKit.Edge, 6, Height - 14, Width - 12, 8);
            MenuKit.Block(_strip, "square", MenuKit.Ink, 18, 18, 96, 96);
            MenuKit.Block(_strip, "orange", MenuKit.Orange, 23, 23, 86, 86);
            _icon = MenuKit.Picture(_strip, "icon", null, 0, 0, 0, 0);
            _title = MenuKit.Label(_strip, "", 28, new Color(0.541f, 0.29f, 0.278f), TextAnchor.MiddleLeft, 136, 18, 480, 38, false);
            _name = AchievementsPage.Fitted(MenuKit.Label(_strip, "", 48, MenuKit.Ink, TextAnchor.MiddleLeft, 136, 54, 484, 60), 28);
        }

        void Update()
        {
            if (_t < 0f)
            {
                if (_waiting.Count == 0 || LoadingCurtain.Busy) return;
                if (_strip == null) Build();
                var a = _waiting.Dequeue();
                _title.text = Loc.T("achv.unlocked");
                _name.text = a.Name;
                AchievementsPage.Fit(_icon, AchievementsPage.Icon(a), 66, 66, 80, 80, 3);
                _strip.gameObject.SetActive(true);
                AudioFx.Play(GameDatabase.I.sfx.achievement, 0.8f, 0f);
                _t = 0f;
            }
            else _t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            float hidden = _t < Down ? 1f - MenuVoyage.Land(_t / Down) : MenuVoyage.Accelerate((_t - Down - Stay) / Up);
            _strip.anchoredPosition = new Vector2(0, -Top + hidden * (Top + Height + 20f));
            if (_t < Down + Stay + Up) return;
            _strip.gameObject.SetActive(false);
            _t = -1f;
        }
    }
}
