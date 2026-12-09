using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PirateBomb
{
    /// <summary>
    /// Options window, opened from the main menu and the pause menu: volumes, screen shake, display mode,
    /// resolution, and the keys (<see cref="ControlsPanel"/>). Volumes and shake are saved in the profile; Unity itself remembers the display mode and
    /// resolution between sessions.
    /// </summary>
    public static class OptionsPanel
    {
        static GameDatabase Db => GameDatabase.I;

        /// <summary>Screen shake steps offered (fraction of the normal shake).</summary>
        static readonly float[] ShakeSteps = { 1f, 0.5f, 0.25f, 0f };

        /// <summary>Opens the window over <paramref name="parent"/>; <paramref name="onClose"/> runs when it closes.</summary>
        public static RectTransform Open(Transform parent, Action onClose = null)
        {
            var root = UI.Stretch(parent, "options");
            var dim = UI.Image(root, "dim", Db.white, new Color(0, 0, 0, 0.7f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4000, 3000));
            dim.raycastTarget = true; // the buttons behind cannot be clicked
            var top = new Vector2(0.5f, 1);
            var panel = UI.Panel(root, "panel", UI.Ink, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 720)).transform;
            UI.Text(panel, "OPTIONS", 56, UI.Accent, TextAnchor.MiddleCenter, top, top, new Vector2(0, -30), new Vector2(700, 70), true);

            var rows = new List<Action>();
            Button first = null;
            float y = -130f;
            void Row(Func<string> label, Action less, Action more, string lessText = "-", string moreText = "+")
            {
                var text = UI.Text(panel, "", 28, UI.Paper, TextAnchor.MiddleCenter, top, top, new Vector2(0, y), new Vector2(460, 50));
                Action refresh = () => text.text = label();
                var lessButton = UI.Button(panel, lessText, () => { less(); Changed(); }, top, top, new Vector2(-300, y), new Vector2(70, 52), null, 28);
                if (first == null) first = lessButton;
                UI.Button(panel, moreText, () => { more(); Changed(); }, top, top, new Vector2(300, y), new Vector2(70, 52), null, 28);
                rows.Add(refresh);
                y -= 80f;
            }
            void Changed()
            {
                Profile.Save();
                foreach (var r in rows) r();
            }

            var p = Profile.Data;
            Row(() => $"Musique : {Percent(p.musicVolume)}",
                () => p.musicVolume = Step(p.musicVolume, -0.1f), () => p.musicVolume = Step(p.musicVolume, 0.1f));
            Row(() => $"Effets : {Percent(p.sfxVolume)}",
                () => { p.sfxVolume = Step(p.sfxVolume, -0.1f); AudioFx.Play(Db.sfx.uiClick, 1f); },
                () => { p.sfxVolume = Step(p.sfxVolume, 0.1f); AudioFx.Play(Db.sfx.uiClick, 1f); });
            Row(() => "Tremblements d'écran : " + ShakeLabel(p.screenShake),
                () => { p.screenShake = NextShake(p.screenShake, 1); CameraRig.Shake(0.5f); },
                () => { p.screenShake = NextShake(p.screenShake, -1); CameraRig.Shake(0.5f); }, "<", ">");
            Row(() => "Affichage : " + (Screen.fullScreenMode == FullScreenMode.Windowed ? "fenêtré" : "plein écran"),
                ToggleFullScreen, ToggleFullScreen, "<", ">");
            Row(() => "Résolution : " + ResolutionLabel(), () => StepResolution(-1), () => StepResolution(1), "<", ">");
            foreach (var r in rows) r();
            PromptBar prompts = null;
            // the Touches window replaces this one on screen (two windows stacked are unreadable), then gives it back
            UI.Button(panel, "Touches...", () =>
            {
                panel.gameObject.SetActive(false);
                prompts.gameObject.SetActive(false);
                ControlsPanel.Open(root, () =>
                {
                    if (panel == null) return;
                    panel.gameObject.SetActive(true);
                    prompts.gameObject.SetActive(true);
                });
            }, top, top, new Vector2(0, y - 10), new Vector2(360, 60), UI.Muted);

            void Close()
            {
                if (root == null) return;
                MenuFocus.Pop(root);
                UnityEngine.Object.Destroy(root.gameObject);
                onClose?.Invoke();
            }
            UI.Button(panel, "Retour", Close, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(320, 64));
            prompts = PromptBar.Create(root, new Vector2(0.5f, 0), new Vector2(0, 40), 24);
            prompts.Show(
                new PromptBar.Prompt("", "pad_dpad", "Choisir"), new PromptBar.Prompt("mouse_left", "pad_a", "Valider"), new PromptBar.Prompt("key_esc", "pad_b", "Retour"));
            MenuFocus.Push(root, Close, first);
            return root;
        }

        static float Step(float v, float d) => Mathf.Clamp01(Mathf.Round((v + d) * 10f) / 10f);
        static string Percent(float v) => Mathf.RoundToInt(v * 100f) + " %";

        static string ShakeLabel(float s) => s >= 0.99f ? "normaux" : s <= 0.01f ? "aucun" : Percent(s);

        /// <summary>Next shake step; dir 1 = less shake.</summary>
        static float NextShake(float current, int dir)
        {
            int i = 0;
            for (int k = 0; k < ShakeSteps.Length; k++)
                if (Mathf.Abs(ShakeSteps[k] - current) < Mathf.Abs(ShakeSteps[i] - current)) i = k;
            return ShakeSteps[Mathf.Clamp(i + dir, 0, ShakeSteps.Length - 1)];
        }

        static void ToggleFullScreen()
        {
            bool windowed = Screen.fullScreenMode == FullScreenMode.Windowed;
            Screen.fullScreenMode = windowed ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        }

        /// <summary>The screen's resolutions, one per size (the refresh rates are left to the system).</summary>
        static List<Vector2Int> Resolutions() =>
            Screen.resolutions.Select(r => new Vector2Int(r.width, r.height)).Distinct().OrderBy(r => r.x).ThenBy(r => r.y).ToList();

        static string ResolutionLabel() => $"{Screen.width} × {Screen.height}";

        static void StepResolution(int dir)
        {
            var list = Resolutions();
            if (list.Count == 0) return;
            int i = list.FindIndex(r => r.x == Screen.width && r.y == Screen.height);
            if (i < 0) i = dir > 0 ? -1 : list.Count;
            var next = list[Mathf.Clamp(i + dir, 0, list.Count - 1)];
            Screen.SetResolution(next.x, next.y, Screen.fullScreenMode);
        }
    }
}
