using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PanicOnBoard.EditorTools
{
    /// <summary>
    /// Makes the game for Windows and for Linux (also the Steam Deck), each in its own folder: Builds/Windows and Builds/Linux, next to Assets.
    /// The same scenes and settings as File > Build Profiles, without having to change platform by hand. The other platform's module
    /// is to be installed once in the Unity Hub ("Linux Build Support (Mono)").
    /// </summary>
    public static class Builds
    {
        const string Menu = "Panic on Board/Builds/";
        const string TestApp = "480"; // Spacewar, Steam's test game

        [MenuItem(Menu + "Windows", priority = 40)]
        static void Windows() => Make(BuildTarget.StandaloneWindows64);

        [MenuItem(Menu + "Linux et Steam Deck", priority = 41)]
        static void Linux() => Make(BuildTarget.StandaloneLinux64);

        [MenuItem(Menu + "Les deux", priority = 42)]
        static void Both() => Make(BuildTarget.StandaloneWindows64, BuildTarget.StandaloneLinux64);

        static void Make(params BuildTarget[] targets)
        {
            foreach (var t in targets)
                if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, t))
                {
                    EditorUtility.DisplayDialog("Panic on Board!", $"Unity ne sait pas encore fabriquer la version {Name(t)}.\n\n"
                        + "Unity Hub > Installs > la roue dentée de cette version d'Unity > Add modules > "
                        + (t == BuildTarget.StandaloneLinux64 ? "Linux Build Support (Mono)" : "Windows Build Support (Mono)") + ".\nPuis relance Unity.", "OK");
                    return;
                }
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var before = EditorUserBuildSettings.activeBuildTarget;
            string done = "";
            try
            {
                foreach (var t in targets)
                {
                    var report = Build(t);
                    var s = report.summary;
                    if (s.result != BuildResult.Succeeded)
                    {
                        EditorUtility.DisplayDialog("Panic on Board!", $"La version {Name(t)} n'a pas pu être fabriquée ({s.totalErrors} erreur(s)). Le détail est dans la console.", "OK");
                        return;
                    }
                    done += $"{Name(t)} : {Folder(t)}\n";
                }
            }
            finally
            {
                if (EditorUserBuildSettings.activeBuildTarget != before)
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(before), before);
            }
            Debug.Log("[PanicOnBoard] Builds terminés\n" + done);
            EditorUtility.RevealInFinder(Folder(targets[targets.Length - 1]));
        }

        static BuildReport Build(BuildTarget target)
        {
            // the texts (Addressables) are made for the active platform, not for the one that is asked: it has to be the same
            if (EditorUserBuildSettings.activeBuildTarget != target && !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, target))
                throw new InvalidOperationException("Impossible de passer sur " + Name(target));

            string folder = Folder(target);
            Directory.CreateDirectory(folder);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = Path.Combine(folder, target == BuildTarget.StandaloneWindows64 ? "PanicOnBoard.exe" : "PanicOnBoard.x86_64"),
                targetGroup = BuildTargetGroup.Standalone,
                target = target,
                options = BuildOptions.None,
            });

            // tells Steam which game this is when it is not started from Steam: only as long as we borrow the test game
            string id = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "steam_appid.txt"), copy = Path.Combine(folder, "steam_appid.txt");
            bool test = File.Exists(id) && File.ReadAllText(id).Trim() == TestApp;
            if (test && report.summary.result == BuildResult.Succeeded) File.Copy(id, copy, true);
            else if (!test && File.Exists(copy)) File.Delete(copy);
            return report;
        }

        static string Name(BuildTarget t) => t == BuildTarget.StandaloneLinux64 ? "Linux" : "Windows";
        static string Folder(BuildTarget t) => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds", Name(t));
    }
}
