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
}
