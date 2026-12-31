// Batchmode player builds (FEAT-400). From the repo root:
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.EditorTools.Build.Windows -logFile -
// Players land in unity/Builds/<platform>/ (gitignored). The scenes are the enabled ones in Build Settings.
// FEAT-467 (U-93): Release builds both (Windows x64 and the Apple Silicon .app, Mono, unsigned) in one Unity run, for
// tools/release/package.mjs, with the SBA_RELEASE define (U-80: the hosted build, no dev console or debug HUD); Windows
// and Mac leave it off. The version is PlayerSettings.bundleVersion (ProjectSettings.asset); for a release,
// package.mjs writes the release's version there for the length of the build.
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SnowboardAnywhere.EditorTools
{
    public static class Build
    {
        static readonly string[] ReleaseDefines = { "SBA_RELEASE" };

        public static void Windows() => Exit(BuildWindows(null));

        // For the Frame Debugger, RenderDoc and the per-pass GPU times: URP names its passes only in a development player.
        // Its own folder, so its times are never taken for the shipped player's.
        public static void WindowsDevelopment() => Exit(Run(BuildTarget.StandaloneWindows64,
            "Builds/WindowsDevelopment/SnowboardAnywhere.exe", null, BuildOptions.Development));

        public static void Mac() => Exit(BuildMac(null));

        public static void Release() => Exit(BuildWindows(ReleaseDefines) && BuildMac(ReleaseDefines));

        // tools/release/package.mjs --update-test: a release that asks this PC for its updates, never one to publish
        public static void UpdateTest() => Exit(BuildWindows(ReleaseDefines.Append("SBA_UPDATE_TEST").ToArray()));

        static bool BuildWindows(string[] defines) => Run(BuildTarget.StandaloneWindows64, "Builds/Windows/SnowboardAnywhere.exe", defines);

        static bool BuildMac(string[] defines)
        {
            // Apple Silicon only (D3); a string setting, so this compiles without the Mac Build Support module
            EditorUserBuildSettings.SetPlatformSettings(BuildPipeline.GetBuildTargetName(BuildTarget.StandaloneOSX), "Architecture", "ARM64");
            return Run(BuildTarget.StandaloneOSX, "Builds/Mac/SnowboardAnywhere.app", defines);
        }

        static bool Run(BuildTarget target, string path, string[] defines, BuildOptions options = BuildOptions.None)
        {
            if (defines == null) WhatsNewFile.Write(); // a release's is package.mjs's, dated for its version
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = path,
                target = target,
                options = options,
                extraScriptingDefines = defines,
            });
            var summary = report.summary;
            Debug.Log($"Build {target} {PlayerSettings.bundleVersion}{(defines == null ? "" : " " + string.Join(" ", defines))}: {summary.result}, {summary.totalErrors} errors, {summary.totalSize} bytes, {summary.totalTime} -> {path}");
            return summary.result == BuildResult.Succeeded;
        }

        static void Exit(bool ok)
        {
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
