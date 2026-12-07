using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildIntegrationChecks
{
    [MenuItem("Tools/Compass Run/Build macOS Integration Check")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length == 0 || scenes[0] != "Assets/Scenes/SimulareVR.unity")
            throw new System.InvalidOperationException("The playable course must be the startup scene.");
        const string output = "Backups/BuildValidation-Dec07/CompassRun.app";
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = scenes, locationPathName = output, target = BuildTarget.StandaloneOSX,
            options = BuildOptions.Development
        });
        string result = report.summary.result + ": errors=" + report.summary.totalErrors +
            ", warnings=" + report.summary.totalWarnings + ", size=" + report.summary.totalSize;
        File.WriteAllText("/tmp/compass-build-check.txt", result);
        if (report.summary.result != BuildResult.Succeeded) throw new System.Exception(result);
        Debug.Log("COMPASS BUILD CHECK PASSED: " + result);
    }
}
