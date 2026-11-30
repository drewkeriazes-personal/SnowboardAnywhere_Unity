using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Game.Options
{
    /// <summary>
    /// FEAT-463 (U-80): the dev console. F1 opens and closes it (TS has no console, and Backquote is free fly, TS
    /// Settings fly); type a line and Enter (<see cref="OptionConsole"/>: `weather storm`, `time 16`, `debug moguls`,
    /// `help`, `show`, `reset weather`), Up and Down walk the lines typed before, Escape closes it. Made at boot in every
    /// scene, except in a release build (scripting define SBA_RELEASE, for U-93's packaging), as TS keeps its dev tools
    /// off a hosted build. It also sets <see cref="GameOptions.Current"/> from the command line and logs the options and their warnings.
    /// Whatever reads a live option either reads it each frame or listens to <see cref="GameOptions.Changed"/>.
    /// </summary>
    public sealed class DevConsole : MonoBehaviour
    {
        const int Keep = 40;

        /// <summary>the console has the keyboard: riding and camera keys should not act on what is typed</summary>
        public static bool IsOpen { get; private set; }

        readonly List<string> lines = new List<string>(), typed = new List<string>();
        string entry = "";
        int back;
        Vector2 scroll;

#if SBA_RELEASE
        const bool Release = true;
#else
        const bool Release = false;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            var o = GameOptions.Current = GameOptions.FromCommandLine(hosted: Release);
            string given = o.ToString();
            Debug.Log($"GameOptions: {(given == "" ? "(none)" : given)}");
            foreach (var w in o.Warnings) Debug.LogWarning($"GameOptions: {w}");
            if (o.Hosted || Application.isBatchMode) return;
            var go = new GameObject("Dev console");
            DontDestroyOnLoad(go);
            go.AddComponent<DevConsole>();
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (k.f1Key.wasPressedThisFrame || (IsOpen && k.escapeKey.wasPressedThisFrame)) IsOpen = !IsOpen;
        }

        void OnDisable() => IsOpen = false;

        void OnGUI()
        {
            if (!IsOpen) return;
            var e = Event.current;
            if (e.type == EventType.KeyDown)
            {
                // the text field never gets the keys that run, walk or close it
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { Submit(); e.Use(); }
                else if (e.keyCode == KeyCode.UpArrow || e.keyCode == KeyCode.DownArrow) { Walk(e.keyCode == KeyCode.UpArrow ? 1 : -1); e.Use(); }
                else if (e.keyCode == KeyCode.F1 || e.keyCode == KeyCode.Escape) e.Use();
            }
            float w = Screen.width, h = Mathf.Min(Screen.height * 0.45f, 360);
            GUI.Box(new Rect(0, 0, w, h), GUIContent.none);
            GUILayout.BeginArea(new Rect(8, 6, w - 16, h - 12));
            scroll = GUILayout.BeginScrollView(scroll);
            foreach (var l in lines) GUILayout.Label(l);
            GUILayout.EndScrollView();
            GUI.SetNextControlName("entry");
            entry = GUILayout.TextField(entry);
            GUILayout.EndArea();
            GUI.FocusControl("entry");
        }

        void Submit()
        {
            string line = entry.Trim();
            entry = "";
            back = 0;
            if (line == "") return;
            typed.Add(line);
            Say("> " + line);
            Say(OptionConsole.Run(GameOptions.Current, line));
            scroll.y = float.MaxValue;
        }

        void Walk(int step)
        {
            back = Mathf.Clamp(back + step, 0, typed.Count);
            entry = back == 0 ? "" : typed[typed.Count - back];
        }

        void Say(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            lines.AddRange(text.Split('\n'));
            if (lines.Count > Keep) lines.RemoveRange(0, lines.Count - Keep);
        }
    }
}
