using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace SnowboardAnywhere.Game.Audio.Editor
{
    /// <summary>
    /// U-76: builds Assets/Game/Audio/Resources/GameAudio.mixer, the TS bus layout: Master (TS master gain 1) with SFX
    /// (TS sfx gain, settings default 0.8) and Music (music gain, default 0.5) under it, their volumes exposed as
    /// SfxVolume and MusicVolume for GameMixer.SetVolumes. Unity has no public API for making mixers, so this goes
    /// through UnityEditor.Audio.AudioMixerController by reflection, as the mixer window does.
    /// Run: Unity.exe -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Game.Audio.Editor.GameMixerBuild.Run
    /// </summary>
    public static class GameMixerBuild
    {
        const string PATH = "Assets/Game/Audio/Resources/GameAudio.mixer";

        [MenuItem("SnowboardAnywhere/Audio/Build GameAudio mixer")]
        public static void Run()
        {
            var ed = typeof(UnityEditor.Editor).Assembly;
            var ctl = ed.GetType("UnityEditor.Audio.AudioMixerController", true);
            AssetDatabase.DeleteAsset(PATH);
            var mixer = Call(ctl, null, "CreateMixerControllerAtPath", PATH);
            var master = Get(mixer, "masterGroup");
            var snapshot = Get(mixer, "TargetSnapshot");
            foreach (var (name, gain, param) in new[] { ("SFX", 0.8f, "SfxVolume"), ("Music", 0.5f, "MusicVolume") })
            {
                var g = Call(ctl, mixer, "CreateNewGroup", name, false);
                Call(ctl, mixer, "AddChildToParent", g, master);
                Call(g.GetType(), g, "SetValueForVolume", mixer, snapshot, GameMixer.Db(gain));
                var guid = Call(g.GetType(), g, "GetGUIDForVolume");
                var path = Activator.CreateInstance(ed.GetType("UnityEditor.Audio.AudioGroupParameterPath", true), g, guid);
                Call(ctl, mixer, "AddExposedParameter", path);
                Rename(mixer, guid, param);
            }
            EditorUtility.SetDirty((UnityEngine.Object)mixer);
            AssetDatabase.SaveAssets();
            Debug.Log($"GameMixerBuild: wrote {PATH}");
        }

        /// <summary>give the exposed parameter for `guid` its name (the mixer window's rename)</summary>
        static void Rename(object mixer, object guid, string name)
        {
            var prop = mixer.GetType().GetProperty("exposedParameters", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var arr = (Array)prop.GetValue(mixer);
            for (int i = 0; i < arr.Length; i++)
            {
                var e = arr.GetValue(i);
                var gf = e.GetType().GetField("guid"); var nf = e.GetType().GetField("name");
                if (!gf.GetValue(e).Equals(guid)) continue;
                nf.SetValue(e, name); arr.SetValue(e, i);
            }
            prop.SetValue(mixer, arr);
        }

        const BindingFlags ALL = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        static object Get(object o, string name) =>
            (o.GetType().GetProperty(name, ALL) ?? throw new MissingMemberException(o.GetType().Name, name)).GetValue(o);

        static object Call(Type t, object o, string name, params object[] args)
        {
            var m = t.GetMethods(ALL).FirstOrDefault(x => x.Name == name && x.GetParameters().Length == args.Length)
                    ?? throw new MissingMethodException(t.Name, name);
            return m.Invoke(o, args);
        }
    }
}
