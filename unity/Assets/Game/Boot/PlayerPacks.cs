// FEAT-467 (U-93): the tester's way to hand a player packs without dev tools. Before the first scene, in a player only,
// with SBA_PACKS unset: a `packs` folder beside SnowboardAnywhere.exe or beside SnowboardAnywhere.app becomes SBA_PACKS.
// `-packs <dir>` wins over both (PackStream.DefaultPacksDir, the folder every pack reader looks in). With none of them,
// nothing changes. The Editor keeps the checkout's packs/.
using System;
using System.IO;
using SnowboardAnywhere.Game.World;
using UnityEngine;

static class PlayerPacks
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Set()
    {
        if (Application.isEditor) return;
        // dataPath: <dir>/SnowboardAnywhere_Data on Windows, SnowboardAnywhere.app/Contents on a Mac
        string beside = Path.GetFullPath(Path.Combine(Application.dataPath, Application.platform == RuntimePlatform.OSXPlayer ? "../.." : "..", "packs"));
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SBA_PACKS")) && Directory.Exists(beside))
            Environment.SetEnvironmentVariable("SBA_PACKS", beside);
        Debug.Log($"packs: {PackStream.DefaultPacksDir()} (SBA_PACKS={Environment.GetEnvironmentVariable("SBA_PACKS") ?? "unset"})");
    }
}
