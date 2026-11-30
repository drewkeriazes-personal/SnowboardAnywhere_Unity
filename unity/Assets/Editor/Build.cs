// Batchmode player builds (FEAT-400). From the repo root:
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.EditorTools.Build.Windows -logFile -
// Players land in unity/Builds/<platform>/ (gitignored). The scenes are the enabled ones in Build Settings.
// FEAT-467 (U-93): Release builds both (Windows x64 and the Apple Silicon .app, Mono, unsigned) in one Unity run, for
// tools/release/package.mjs. The version is PlayerSettings.bundleVersion (ProjectSettings.asset), the one source.
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SnowboardAnywhere.EditorTools
{
    public static class Build
    {
        public static void Windows() => Exit(BuildWindows());

        public static void Mac() => Exit(BuildMac());

        public static void Release() => Exit(BuildWindows() && BuildMac());

        static bool BuildWindows() => Run(BuildTarget.StandaloneWindows64, "Builds/Windows/SnowboardAnywhere.exe");

        static bool BuildMac()
        {
            // Apple Silicon only (D3); a string setting, so this compiles without the Mac Build Support module
            EditorUserBuildSettings.SetPlatformSettings(BuildPipeline.GetBuildTargetName(BuildTarget.StandaloneOSX), "Architecture", "ARM64");
            return Run(BuildTarget.StandaloneOSX, "Builds/Mac/SnowboardAnywhere.app");
        }

        static bool Run(BuildTarget target, string path)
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
            Debug.Log($"Build {target} {PlayerSettings.bundleVersion}: {summary.result}, {summary.totalErrors} errors, {summary.totalSize} bytes, {summary.totalTime} -> {path}");
            return summary.result == BuildResult.Succeeded;
        }

        static void Exit(bool ok)
        {
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
