using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace PanicOnBoard.EditorTools
{
    /// <summary>
    /// Installs the required packages automatically when the project opens (assembly without dependencies,
    /// so it compiles even while the game code still waits for Netcode).
    /// </summary>
    [InitializeOnLoad]
    public static class PanicOnBoardInstaller
    {
        static readonly string[] Required =
        {
            "com.unity.netcode.gameobjects",
            "com.unity.services.multiplayer",
            "com.unity.inputsystem",
            "com.unity.localization",
            "com.unity.multiplayer.playmode",
            "com.unity.2d.tilemap",
        };

        static ListRequest _list;
        static AddAndRemoveRequest _add;

        static PanicOnBoardInstaller()
        {
            if (SessionState.GetBool("PanicOnBoard.PackagesChecked", false)) return;
            SessionState.SetBool("PanicOnBoard.PackagesChecked", true);
            Check();
        }

        [MenuItem("Panic on Board/Installer les packages requis", priority = 100)]
        public static void Check()
        {
            if (_list != null || _add != null) return;
            _list = Client.List(true, false);
            EditorApplication.update += Poll;
        }

        static void Poll()
        {
            if (_list != null && _list.IsCompleted)
            {
                var installed = new HashSet<string>();
                if (_list.Status == StatusCode.Success)
                    foreach (var p in _list.Result) installed.Add(p.name);
                _list = null;
                var missing = Required.Where(r => !installed.Contains(r)).ToArray();
                if (missing.Length == 0)
                {
                    EditorApplication.update -= Poll;
                    return;
                }
                Debug.Log("[PanicOnBoard] Installation des packages : " + string.Join(", ", missing));
                _add = Client.AddAndRemove(missing, null);
            }
            if (_add != null && _add.IsCompleted)
            {
                if (_add.Status == StatusCode.Success)
                {
                    // New packages often bump the Burst version: its native compiler,
                    // already loaded by the editor, cannot be replaced while running.
                    Debug.LogWarning("[PanicOnBoard] Packages installés. REDÉMARRE UNITY, puis lance « Panic on Board > Setup complet du projet ».");
                    EditorUtility.DisplayDialog("Panic on Board!",
                        "Packages installés.\n\nRedémarre Unity maintenant : Burst a pu être mis à jour et son compilateur ne se recharge qu'au redémarrage (sinon le réseau ne démarre pas).\n\nEnsuite : Panic on Board > Setup complet du projet.", "OK");
                }
                else
                    Debug.LogError("[PanicOnBoard] Échec d'installation : " + _add.Error?.message + "\nInstalle-les via Window > Package Manager > + > Install package by name.");
                _add = null;
                EditorApplication.update -= Poll;
            }
        }
    }
}
