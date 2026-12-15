using UnityEngine;

namespace SnowboardAnywhere.Game.Options
{
    /// <summary>
    /// The options of this run, held on the Unity side because engine-free code keeps no mutable statics
    /// (docs/dev/csharp-conventions.md, rule 16). With domain reload off a static outlives a Play session, so each session
    /// starts from null and <see cref="DevConsole"/> sets them from the command line before the first scene. Outside Play
    /// (Editor tools, EditMode tests) the first read parses the command line, which is fixed for the process.
    /// </summary>
    public static class RunOptions
    {
        static GameOptions _current;

        /// <summary>the dev console changes the live ones; a test sets its own and puts null back</summary>
        public static GameOptions Current
        {
            get => _current ??= GameOptions.FromCommandLine();
            set => _current = value;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ForgetLastSession() => _current = null;
    }
}
