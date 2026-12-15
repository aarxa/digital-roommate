using UnityEditor;
using UnityEngine;

public static class BuildPlayerMenu
{
    /// Batch entry point: rebuild the scene from code, then build the macOS app.
    public static void RebuildAll()
    {
        SceneBuilder.Build();
        BuildMac();
    }

    [MenuItem("Digital Roommate/Build macOS App", priority = 10)]
    public static void BuildMac()
    {
        if (!System.IO.File.Exists(SceneBuilder.ScenePath)) SceneBuilder.Build();
        var r = BuildPipeline.BuildPlayer(new[] { SceneBuilder.ScenePath }, "Builds/DigitalRoommate.app", BuildTarget.StandaloneOSX, BuildOptions.None);
        Debug.Log("[Digital Roommate] build result: " + r.summary.result + " errors=" + r.summary.totalErrors);
    }

    /// Windows build for running the evals headless on a PC:
    /// Builds/Windows/DigitalRoommate.exe -batchmode -autoeval-commands 16 [-parser llm]
    /// Batch entry point: Unity -batchmode -quit -projectPath . -executeMethod BuildPlayerMenu.BuildWindows
    [MenuItem("Digital Roommate/Build Windows App", priority = 11)]
    public static void BuildWindows()
    {
        if (!System.IO.File.Exists(SceneBuilder.ScenePath)) SceneBuilder.Build();
        var r = BuildPipeline.BuildPlayer(new[] { SceneBuilder.ScenePath }, "Builds/Windows/DigitalRoommate.exe", BuildTarget.StandaloneWindows64, BuildOptions.None);
        Debug.Log("[Digital Roommate] Windows build result: " + r.summary.result + " errors=" + r.summary.totalErrors);
        if (Application.isBatchMode && r.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
    }
}
