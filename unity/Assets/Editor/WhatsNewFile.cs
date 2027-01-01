using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using Debug = UnityEngine.Debug;

namespace SnowboardAnywhere.EditorTools
{
    /// <summary>
    /// The What's new page's data for Play mode and for every player but a release's (tools/release/package.mjs writes that one,
    /// dated for its version), by the same script. Where it cannot run, the page is empty and the log says why.
    /// </summary>
    static class WhatsNewFile
    {
        const int WaitMs = 30_000;
        const string Data = "Assets/StreamingAssets/whats-new.json";

        [InitializeOnLoadMethod]
        static void BeforePlay() => EditorApplication.playModeStateChanged += change =>
        {
            if (change == PlayModeStateChange.ExitingEditMode) Write();
        };

        public static void Write()
        {
            try
            {
                File.Delete(Data); // never the last build's, whose releases may be out of date
                string script = Path.GetFullPath(Path.Combine("..", "tools", "release", "whats_new.mjs"));
                using var node = Process.Start(new ProcessStartInfo("node", $"\"{script}\"")
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true,
                });
                var error = node.StandardError.ReadToEndAsync();
                if (!node.WaitForExit(WaitMs))
                {
                    node.Kill();
                    throw new TimeoutException($"no answer in {WaitMs / 1000} s");
                }
                if (node.ExitCode != 0) throw new InvalidOperationException(error.Result.Trim());
            }
            catch (Exception e)
            {
                Debug.LogWarning($"What's new will be empty: tools/release/whats_new.mjs did not run. {e.Message}");
            }
        }
    }
}
