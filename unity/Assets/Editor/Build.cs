// Batchmode player builds (FEAT-400). From the repo root:
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.EditorTools.Build.Windows -logFile -
// Players land in unity/Builds/<platform>/ (gitignored). The scenes are the enabled ones in Build Settings.
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SnowboardAnywhere.EditorTools
{
    public static class Build
    {
        public static void Windows() => Run(BuildTarget.StandaloneWindows64, "Builds/Windows/SnowboardAnywhere.exe");

        public static void Mac() => Run(BuildTarget.StandaloneOSX, "Builds/Mac/SnowboardAnywhere.app");

        static void Run(BuildTarget target, string path)
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = path,
                target = target,
                options = BuildOptions.None,
            });
            var summary = report.summary;
            Debug.Log($"Build {target}: {summary.result}, {summary.totalErrors} errors, {summary.totalSize} bytes, {summary.totalTime} -> {path}");
            if (Application.isBatchMode)
                EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
