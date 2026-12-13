using System;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.Options;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Game.DualSense
{
    /// <summary>
    /// U-79: the DualSense extras in the game. On Windows it looks for a DualSense every 2 s (USB or Bluetooth, WindowsHid)
    /// and keeps it open; on macOS it is MacDualSense (a stub for now). `Feedback` is the ride's PadFeedback: the ride session
    /// calls Feedback.Update each frame with a PadFxFrame (Idle in menus, Stop at the end), and its rumble falls back to the
    /// Input System's motors for any other pad. Buttons and sticks stay with the Input System; this adds what it can't do.
    /// Starts with the player (not in batchmode); `-dualsenseTest` on the player's command line opens the hardware test panel,
    /// `-debug pad` the controller overlay.
    /// </summary>
    public static class DualSenseService
    {
        const float SEARCH_S = 2;

        /// <summary>the open DualSense on Windows, or null</summary>
        public static DualSenseDevice Device { get; private set; }
        public static readonly PadFeedback Feedback = new PadFeedback { fallbackRumble = (s, w) => Gamepad.current?.SetMotorSpeeds((float)s, (float)w) };
        /// <summary>what feedback goes to: the Windows device, the macOS stub, or null</summary>
        public static IPadOutput Output => (IPadOutput)Device ?? Mac;
        static readonly MacDualSense Mac = Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor ? new MacDualSense() : null;
        static bool Windows => Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor;

        static Task<DualSenseDevice> search;
        static float nextSearch;
        public static string Status { get; private set; } = "not started";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Application.isBatchMode) return;
            var go = new GameObject("DualSense") { hideFlags = HideFlags.HideInHierarchy };
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
            if (GameOptions.Current.DualSenseTest) go.AddComponent<DualSenseTestPanel>();
            if (GameOptions.Current.Debug == "pad") go.AddComponent<PadDebugOverlay>(); // as TS, on a release build too
        }

        /// <summary>Each frame (the player's Runner, or the Editor test window): finds a DualSense, drops one that went away, sends what changed.</summary>
        public static void Poll()
        {
            Feedback.pad = Output;
            if (!Windows) { Status = Mac != null ? MacDualSense.NOTE : "DualSense extras are Windows and macOS only"; return; }
            if (Device != null && !Device.Connected) { Device.Dispose(); Device = null; Status = "Disconnected"; }
            if (Device == null)
            {
                if (search != null && search.IsCompleted)
                {
                    Device = search.Status == TaskStatus.RanToCompletion ? search.Result : null;
                    if (search.IsFaulted) Status = $"Could not open the DualSense: {search.Exception.GetBaseException().Message}";
                    search = null;
                    if (Device != null) Status = $"Connected over {(Device.Bluetooth ? "Bluetooth" : "USB")}";
                }
                else if (search == null && Time.realtimeSinceStartup >= nextSearch)
                {
                    nextSearch = Time.realtimeSinceStartup + SEARCH_S;
                    if (Status == "not started") Status = "Looking for a DualSense (USB or Bluetooth)";
                    search = Task.Run(() =>
                    {
                        var hid = WindowsHid.Find();
                        if (hid == null) return null;
                        var d = new DualSenseDevice(hid);
                        try { d.Open(); }
                        catch { hid.Dispose(); throw; }
                        return d;
                    });
                }
            }
            Device?.Flush();
        }

        /// <summary>Motors and triggers off, handle closed (quit, the end of play mode, a domain reload).</summary>
        public static void Shutdown()
        {
            Device?.Dispose();
            Device = null;
            search?.ContinueWith(t => { if (t.Status == TaskStatus.RanToCompletion) t.Result?.Dispose(); });
            search = null;
            Status = "not started";
        }

        sealed class Runner : MonoBehaviour
        {
            void Update() => Poll();
            void OnDestroy() => Shutdown();
        }
    }
}
