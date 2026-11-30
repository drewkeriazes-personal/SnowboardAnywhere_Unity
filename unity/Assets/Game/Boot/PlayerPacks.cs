// FEAT-467 (U-93): the tester's way to hand a player packs without dev tools. Before the first scene, in a player only:
// `-packs <dir>` on the command line, else (with SBA_PACKS unset) a `packs` folder beside SnowboardAnywhere.exe or
// beside SnowboardAnywhere.app, becomes SBA_PACKS, the folder every pack reader looks in (PackStream.DefaultPacksDir).
// With neither, nothing changes. The Editor keeps the checkout's packs/.
using System;
using System.IO;
using UnityEngine;

static class PlayerPacks
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Set()
    {
        if (Application.isEditor) return;
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-packs");
        // dataPath: <dir>/SnowboardAnywhere_Data on Windows, SnowboardAnywhere.app/Contents on a Mac
        string beside = Path.GetFullPath(Path.Combine(Application.dataPath, Application.platform == RuntimePlatform.OSXPlayer ? "../.." : "..", "packs"));
        string dir = i >= 0 && i + 1 < args.Length ? Path.GetFullPath(args[i + 1])
            : string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SBA_PACKS")) && Directory.Exists(beside) ? beside
            : null;
        if (dir != null) Environment.SetEnvironmentVariable("SBA_PACKS", dir);
        Debug.Log($"packs: SBA_PACKS={Environment.GetEnvironmentVariable("SBA_PACKS") ?? "(unset)"}");
    }
}
