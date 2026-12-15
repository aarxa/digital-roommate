// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using UnityEditor;
using UnityEngine;

namespace LookAtThat.EditorTools
{
    /// <summary>
    /// Course rule: the project must be created and submitted with Unity 6000.3.24f1
    /// (other versions receive a 0). When the project is opened in any other editor version this
    /// shows a warning once per session and logs an error, and the "Look At That" build menu
    /// refuses to regenerate the scene or the player, so nothing gets re-saved in the wrong version.
    /// </summary>
    [InitializeOnLoad]
    public static class UnityVersionGuard
    {
        public const string Required = "6000.3.24f1";
        const string WarnedKey = "LookAtThat.VersionWarned";

        public static bool IsCorrect => Application.unityVersion == Required;

        static string Message =>
            $"This project must be opened with Unity {Required} (course requirement: other versions receive a 0).\n\n" +
            $"You are running Unity {Application.unityVersion}.\n\n" +
            $"Close Unity WITHOUT saving, reopen the project from Unity Hub with {Required}, and check that " +
            "ProjectSettings/ProjectVersion.txt still says 6000.3.24f1 before submitting.";

        static UnityVersionGuard()
        {
            if (IsCorrect) return;
            Debug.LogError("[LookAtThat] Wrong Unity version. " + Message.Replace("\n\n", " "));
            if (Application.isBatchMode || SessionState.GetBool(WarnedKey, false)) return;
            SessionState.SetBool(WarnedKey, true);
            EditorApplication.delayCall += () => EditorUtility.DisplayDialog("Wrong Unity version", Message, "OK");
        }

        /// <summary>Used by the build menu items: false (and a warning) in the wrong editor version.</summary>
        public static bool Check()
        {
            if (IsCorrect) return true;
            Debug.LogError("[LookAtThat] Refusing to build: " + Message.Replace("\n\n", " "));
            if (!Application.isBatchMode) EditorUtility.DisplayDialog("Wrong Unity version", Message, "OK");
            return false;
        }
    }
}
