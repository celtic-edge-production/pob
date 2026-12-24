using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// Options window of the pause menu (the main menu has its own page, <see cref="OptionsPage"/>, with the same settings): volumes, screen shake, display mode,
    /// resolution, and the keys (<see cref="ControlsPanel"/>). Volumes and shake are saved in the profile; Unity itself remembers the display mode and
    /// resolution between sessions.
    /// </summary>
    public static class OptionsPanel
    {
        static GameDatabase Db => GameDatabase.I;

        /// <summary>Screen shake steps offered (fraction of the normal shake).</summary>
        internal static readonly float[] ShakeSteps = { 1f, 0.5f, 0.25f, 0f };

        /// <summary>Opens the window over <paramref name="parent"/>; <paramref name="onClose"/> runs when it closes.</summary>
        public static RectTransform Open(Transform parent, Action onClose = null)
        {
            var root = UI.Stretch(parent, "options");
            Veil(root, 0.5f);
            const float width = 760f, height = 736f;
            var page = MenuStage.Create(root, "page", true);
            var panel = MenuKit.Frame(page, "panel", (MenuStage.Width - width) * 0.5f, (MenuStage.Height - height) * 0.5f, width, height);
            MenuKit.Label(panel, Loc.T("options.title"), 56, MenuKit.Ink, TextAnchor.MiddleCenter, 0, 26, width, 70);

            var rows = new List<Action>();
            Button first = null;
            float y = 120f;
            void Row(Func<string> label, Action less, Action more, string lessText = "-", string moreText = "+")
            {
                var text = MenuKit.Label(panel, "", 28, MenuKit.Ink, TextAnchor.MiddleCenter, 120, y, width - 240, 80);
                Action refresh = () => text.text = label();
                var lessButton = MenuKit.Knob(panel, lessText, () => { less(); Changed(); }, 42, y + 13, 70, 54);
                if (first == null) first = lessButton;
                MenuKit.Knob(panel, moreText, () => { more(); Changed(); }, width - 112, y + 13, 70, 54);
                rows.Add(refresh);
                y += 80f;
            }
            void Changed()
            {
                Profile.Save();
                foreach (var r in rows) r();
            }

            var p = Profile.Data;
            Row(() => Loc.T("options.music.value", Percent(p.musicVolume)),
                () => p.musicVolume = Step(p.musicVolume, -0.1f), () => p.musicVolume = Step(p.musicVolume, 0.1f));
            Row(() => Loc.T("options.effects.value", Percent(p.sfxVolume)),
                () => { p.sfxVolume = Step(p.sfxVolume, -0.1f); AudioFx.Play(Db.sfx.uiClick, 1f); },
                () => { p.sfxVolume = Step(p.sfxVolume, 0.1f); AudioFx.Play(Db.sfx.uiClick, 1f); });
            Row(() => Loc.T("options.shake.value", ShakeLabel(p.screenShake)),
                () => { p.screenShake = NextShake(p.screenShake, 1); CameraRig.Shake(0.5f); },
                () => { p.screenShake = NextShake(p.screenShake, -1); CameraRig.Shake(0.5f); }, "<", ">");
            Row(() => Loc.T(Screen.fullScreenMode == FullScreenMode.Windowed ? "options.window.windowed" : "options.window.full"),
                ToggleFullScreen, ToggleFullScreen, "<", ">");
            Row(() => Loc.T("options.resolution.value", ResolutionLabel()), () => StepResolution(-1), () => StepResolution(1), "<", ">");
            foreach (var r in rows) r();
            PromptBar prompts = null;
            // the Touches window replaces this one on screen (two windows stacked are unreadable), then gives it back
            MenuKit.Plank(panel, Loc.T("keys.open"), () =>
            {
                page.gameObject.SetActive(false);
                prompts.gameObject.SetActive(false);
                ControlsPanel.Open(root, () =>
                {
                    if (page == null) return;
                    page.gameObject.SetActive(true);
                    prompts.gameObject.SetActive(true);
                });
            }, (width - 360) * 0.5f, y + 14, 360, 60, 30);

            void Close()
            {
                if (root == null) return;
                MenuFocus.Pop(root);
                UnityEngine.Object.Destroy(root.gameObject);
                onClose?.Invoke();
            }
            MenuKit.Plank(panel, Loc.T("ui.back"), Close, (width - 320) * 0.5f, y + 94, 320, 66, 30, true);
            prompts = Prompts(root);
            MenuFocus.Push(root, Close, first);
            return root;
        }

        /// <summary>The input prompts under a window: the same ones at the same place in Options and Touches, so that nothing moves from one to the other.</summary>
        public static PromptBar Prompts(Transform root)
        {
            var bar = PromptBar.Create(root, new Vector2(0.5f, 0), new Vector2(0, 40), 24);
            bar.Show(new PromptBar.Prompt("", "pad_dpad", Loc.T("ui.choose")), new PromptBar.Prompt("mouse_left", "pad_ok", Loc.T("ui.confirm")), new PromptBar.Prompt("key_esc", "pad_back", Loc.T("ui.back")));
            return bar;
        }

        /// <summary>Darkens what is behind a window and takes its clicks.</summary>
        public static void Veil(Transform root, float alpha)
        {
            var dim = UI.Image(root, "dim", Db.white, new Color(0.08f, 0.07f, 0.1f, alpha), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4000, 3000));
            dim.raycastTarget = true;
        }

        internal static float Step(float v, float d) => Mathf.Clamp01(Mathf.Round((v + d) * 10f) / 10f);
        internal static string Percent(float v) => Loc.T("ui.percent", Mathf.RoundToInt(v * 100f));

        static string ShakeLabel(float s) => s >= 0.99f ? Loc.T("options.shake.normal").ToLowerInvariant() : s <= 0.01f ? Loc.T("options.shake.none").ToLowerInvariant() : Percent(s);

        /// <summary>Next shake step; dir 1 = less shake.</summary>
        static float NextShake(float current, int dir) => ShakeSteps[Mathf.Clamp(ShakeIndex(current) + dir, 0, ShakeSteps.Length - 1)];

        internal static int ShakeIndex(float current)
        {
            int i = 0;
            for (int k = 0; k < ShakeSteps.Length; k++)
                if (Mathf.Abs(ShakeSteps[k] - current) < Mathf.Abs(ShakeSteps[i] - current)) i = k;
            return i;
        }

        internal static void ToggleFullScreen()
        {
            bool windowed = Screen.fullScreenMode == FullScreenMode.Windowed;
            Screen.fullScreenMode = windowed ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        }

        /// <summary>The screen's resolutions, one per size (the refresh rates are left to the system).</summary>
        static List<Vector2Int> Resolutions() =>
            Screen.resolutions.Select(r => new Vector2Int(r.width, r.height)).Distinct().OrderBy(r => r.x).ThenBy(r => r.y).ToList();

        internal static string ResolutionLabel() => $"{Screen.width} × {Screen.height}";

        internal static void StepResolution(int dir)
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
