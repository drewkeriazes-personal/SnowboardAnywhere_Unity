using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.Audio.Chase;
using SnowboardAnywhere.Game.Audio.Music;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace SnowboardAnywhere.Game.Audio
{
    /// <summary>
    /// U-77: the music. Plays the playlists of the music folder (Playlists.FromFolder) through the MusicQueue, file
    /// tracks as AudioClips streamed from disk and stations with no files as the procedural Jukebox, rendered on the
    /// audio thread. One AudioSource into the GameAudio mixer's Music group; the music bus low-pass (MusicBus) runs over
    /// both in OnAudioFilterRead, and the volume goes to the mixer's MusicVolume. N (or the pad's D-pad down, TS's
    /// track action) skips to the next track while <see cref="TrackKeyActive"/>, and each new track shows TS's
    /// now-playing toast for 4 s.
    /// Files: .ogg, .wav, .mp3 and .aif / .aiff (Unity's decoders on Windows and macOS). Outrun stages it, scratches it to
    /// a stop when caught and resumes it after the run (<see cref="IChaseMusic"/>).
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class MusicPlayer : MonoBehaviour, IMusicOut, IMusicHost, IChaseMusic
    {
        /// <summary>the player's music folder: SBA_MUSIC, else &lt;persistentDataPath&gt;/music</summary>
        public static string OwnFolder
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("SBA_MUSIC");
                return !string.IsNullOrEmpty(env) ? env : Path.Combine(Application.persistentDataPath, "music");
            }
        }

        /// <summary>
        /// the music bundle the game expects (tools/release/music.mjs --pin; StreamingAssets is a plain folder on Windows and
        /// macOS); a test sets its own, and null reads the shipped one again
        /// </summary>
        public static MusicManifest Pin
        {
            get => pin ?? MusicManifest.Read(Path.Combine(Application.streamingAssetsPath, "music-bundle.json"));
            set => pin = value;
        }
        static MusicManifest pin;

        /// <summary>where the bundle installs: the App sets the profile's folder's music-bundle/ (SBA_USER_DIR in tests)</summary>
        public static string BundleRoot
        {
            get => bundleRoot ?? Path.Combine(Application.persistentDataPath, MusicBundle.Folder);
            set => bundleRoot = value;
        }
        static string bundleRoot;

        /// <summary>the folder that plays: <see cref="OwnFolder"/> when it has music, else the installed bundle, else none (the jukebox)</summary>
        public static string Folder
        {
            get
            {
                string own = OwnFolder, picked = Playlists.Pick(own, MusicBundle.Installed(BundleRoot, Pin));
                if (picked != own && Directory.Exists(own) && Directory.EnumerateFileSystemEntries(own).Any())
                    Debug.LogWarning($"[music] {own} has no playlists that load; playing the music bundle");
                return picked;
            }
        }

        /// <summary>a folder other than Folder (the tests); Init sets it to Folder otherwise</summary>
        public string folder;
        public MusicQueue queue;
        /// <summary>the now-playing text and until when it shows (unscaled time)</summary>
        public string toast;
        float toastUntil;
        GUIStyle toastStyle;
        Vector2 toastSize;

        readonly object gate = new object();
        AudioSource src;
        AudioClip silent;
        JukeSynth synth;
        Jukebox jukebox;
        MusicBus bus;
        InputAction track;
        UnityWebRequest loading;
        float[] mono = new float[0];
        volatile bool builtin;
        bool filePlaying, failPending;
        /// <summary>caught in Outrun: the file track is held paused (or held unstarted while it loads) until Resume</summary>
        bool held, startOnResume;
        /// <summary>when the record scratch began (realtime s), -1 when none is winding down</summary>
        float scratchFrom = -1;

        public bool builtinPlaying { get { lock (gate) return jukebox.playing; } }

        void Awake() => Init();

        /// <summary>build the player and start the music (Awake; an edit mode test calls it, Awake does not run there)</summary>
        public void Init()
        {
            if (queue != null) return;
            int sr = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            var rng = new Rng(Rng.freshSeed());
            synth = new JukeSynth(sr, rng.next);
            jukebox = new Jukebox(synth);
            bus = new MusicBus(sr);
            src = GetComponent<AudioSource>();
            src.outputAudioMixerGroup = GameMixer.Group("Music");
            src.spatialBlend = 0;
            src.playOnAwake = false;
            // the jukebox plays over a silent looping clip; OnAudioFilterRead writes over it
            silent = AudioClip.Create("Jukebox", sr, 1, sr, false);
            track = new InputAction("Track");
            BindTrack(new[] { "<Keyboard>/n", "<Gamepad>/dpad/down" });
            queue = new MusicQueue(this, rng.next) { onTrack = Toast };
            ApplyGain();
            if (string.IsNullOrEmpty(folder)) folder = Folder; // resolved once, so the files play from the folder the playlists came from
            queue.Load(Playlists.FromFolder(folder));
        }

        /// <summary>the music bundle just installed: stop, pick the folder again and play its playlists (the credits follow)</summary>
        public void Reload()
        {
            Stop();
            folder = Folder;
            queue.Load(Playlists.FromFolder(folder));
        }

        MusicManifest IMusicHost.Pin => Pin;
        string IMusicHost.BundleRoot => BundleRoot;
        int IMusicHost.OwnPlaylists => Playlists.FromFolder(OwnFolder).Count;

        /// <summary>
        /// The settings (TS Session applySettings): music volume 0..1, mute, the source ("files", "builtin", "off")
        /// and the playlist (a name or Playlists.SHUFFLE_ALL). Until the first call TS's defaults play (0.5, files,
        /// Lofi hip-hop).
        /// </summary>
        public void Apply(double music, bool mute, string source, string playlist)
        {
            bus.music = mute ? 0 : music;
            ApplyGain();
            queue.SetSource(source);
            queue.SetPlaylist(playlist);
        }

        /// <summary>TS setMusicStage, for Outrun: a gain 0..1 and the low-pass cutoff (Hz); (1, MusicBus.OPEN) undoes it</summary>
        public void SetMusicStage(double gain, double lowpass)
        {
            lock (gate) bus.Stage(gain, lowpass);
            ApplyGain();
        }

        /// <summary>TS scratchStop's wind-down (s) and the slowest rate before the pause (TS performance.now, playbackRate)</summary>
        const float ScratchSeconds = 0.4f, ScratchSlowest = 0.1f;

        /// <summary>a file track is held by the record scratch until the run ends</summary>
        public bool Held => held;

        void IChaseMusic.Stage(double gain, double lowpass) => SetMusicStage(gain, lowpass);

        /// <summary>
        /// Caught (TS scratchStop): a file track winds down to a tenth of its speed over 0.4 s and pauses (one still loading
        /// waits unstarted), and the jukebox stops dead; the queue stays where it is until <see cref="Resume"/>.
        /// </summary>
        public void ScratchStop()
        {
            if (filePlaying || loading != null)
            {
                held = true;
                if (src.isPlaying) scratchFrom = Time.realtimeSinceStartup;
            }
            lock (gate) jukebox.Stop();
        }

        /// <summary>
        /// After an Outrun run (TS resumeMusic): the stage back to full and open, a held file track playing on, else, with
        /// the jukebox silent, the music started again.
        /// </summary>
        public void Resume()
        {
            SetMusicStage(1, MusicBus.OPEN);
            scratchFrom = -1;
            src.pitch = 1;
            bool wasHeld = held;
            held = false;
            if (queue.source == "off") return;
            var it = queue.qi < queue.queue.Count ? queue.queue[queue.qi] : null;
            if (it?.track != null)
            {
                if (!wasHeld || src.clip == null) return; // still loading: it starts when it arrives
                if (startOnResume) src.Play();
                else src.UnPause();
                startOnResume = false;
            }
            else if (!builtinPlaying) queue.StartMusic();
        }

        /// <summary>the record scratch's wind-down, a frame of it</summary>
        void Scratch()
        {
            if (scratchFrom < 0) return;
            float u = Mathf.Min(1, (Time.realtimeSinceStartup - scratchFrom) / ScratchSeconds);
            src.pitch = Mathf.Max(ScratchSlowest, 1 - u);
            if (u < 1) return;
            src.Pause();
            src.pitch = 1;
            scratchFrom = -1;
        }

        /// <summary>the music's gain behind the pause menu, a share of its volume (TS PausedState setDuck)</summary>
        public const double PausedDuck = 0.3;

        /// <summary>behind the pause menu the music plays at <see cref="PausedDuck"/> (TS GameAudio.setDuck)</summary>
        public bool Paused
        {
            get => bus.duck < 1;
            set
            {
                double duck = value ? PausedDuck : 1;
                if (bus.duck == duck) return;
                bus.duck = duck;
                ApplyGain();
            }
        }

        /// <summary>
        /// whether N and D-pad down skip the track: TS reads its track action only while riding, on the map and in the replay
        /// viewer, so on the menus D-pad down only moves the focus. The ride scene sets it from its view each frame; a player
        /// on its own (the spike ride) keeps it on.
        /// </summary>
        public bool TrackKeyActive { get; set; } = true;

        void ApplyGain() => GameMixer.SetGain("MusicVolume", bus.gain);

        void Toast(string text)
        {
            toast = "♫ " + text;
            toastUntil = Time.unscaledTime + 4;
            toastSize = default;
            Debug.Log($"[music] {text}");
        }

        public void PlayFile(TrackInfo t)
        {
            Stop();
            var path = Path.Combine(folder, t.file);
            var type = AudioTypeOf(path);
            if (type == AudioType.UNKNOWN || !File.Exists(path)) { failPending = true; return; }
            loading = Request(path, type);
            loading.SendWebRequest();
        }

        /// <summary>
        /// The request for a track, streamed from the file as it plays. Without streaming, GetContent decodes the whole
        /// file on the main thread when the track starts (236 to 603 ms for the bundle's 1.5 to 4 min .ogg tracks, a
        /// visible freeze on every song change); streamed, it takes 2 to 5 ms.
        /// </summary>
        public static UnityWebRequest Request(string path, AudioType type)
        {
            var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(Path.GetFullPath(path)).AbsoluteUri, type);
            ((DownloadHandlerAudioClip)req.downloadHandler).streamAudio = true;
            return req;
        }

        public static AudioType AudioTypeOf(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".ogg": return AudioType.OGGVORBIS;
                case ".wav": return AudioType.WAV;
                case ".mp3": return AudioType.MPEG;
                case ".aif": case ".aiff": return AudioType.AIFF;
                default: return AudioType.UNKNOWN;
            }
        }

        public void PlayBuiltin(string style, int seed)
        {
            Stop();
            lock (gate) jukebox.Play(seed, style);
            src.clip = silent;
            src.loop = true;
            builtin = true;
            src.Play();
        }

        public void Stop()
        {
            loading?.Dispose(); loading = null;
            failPending = false;
            filePlaying = false;
            builtin = false;
            held = startOnResume = false; // a new track (N, a settings change) plays at its own speed
            scratchFrom = -1;
            src.pitch = 1;
            src.Stop();
            var old = src.clip;
            src.clip = null;
            if (old != null && old != silent) { if (Application.isPlaying) Destroy(old); else DestroyImmediate(old); }
            lock (gate) jukebox.Stop();
        }

        void Update() => Tick();

        /// <summary>one frame: N, a file loaded or failed or ended, the jukebox track ended (Update; an edit mode test calls it)</summary>
        public void Tick()
        {
            if (TrackKeyActive && track.WasPressedThisFrame()) queue.NextTrack();
            Scratch();
            if (loading != null && loading.isDone) Loaded();
            if (failPending) { failPending = false; queue.TrackFailed(); }
            else if (filePlaying && !held && !src.isPlaying && src.clip != null) // a held track is paused, not over
            {
                filePlaying = false;
                queue.Advance();
            }
            bool ended;
            lock (gate) ended = jukebox.TakeEnded();
            if (ended) queue.Advance();
        }

        void Loaded()
        {
            var req = loading;
            loading = null;
            var clip = req.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(req) : null;
            req.Dispose();
            if (clip == null || clip.loadState == AudioDataLoadState.Failed || clip.length <= 0) { failPending = true; return; }
            src.clip = clip;
            src.loop = false;
            filePlaying = true;
            if (held) startOnResume = true; // caught while it loaded: it waits for the run to end
            else src.Play();
            queue.TrackPlaying();
        }

        /// <summary>Settings > Controls' Next track keys and buttons, as Input System paths (TS 'track': N, D-pad down)</summary>
        public void BindTrack(IEnumerable<string> paths)
        {
            if (track == null) Init();
            track.Disable();
            for (int i = track.bindings.Count - 1; i >= 0; i--) track.ChangeBinding(i).Erase();
            foreach (var p in paths) track.AddBinding(p);
            track.Enable();
        }

        /// <summary>the Next track key's binding paths</summary>
        public IEnumerable<string> TrackBindings => track.bindings.Select(b => b.path);

        void OnDestroy()
        {
            track?.Dispose();
            loading?.Dispose();
        }

        /// <summary>the audio thread: the jukebox written over the silent clip (or mixed in while its last notes ring under a file), then the bus low-pass</summary>
        void OnAudioFilterRead(float[] data, int channels) => Fill(data, channels);

        public void Fill(float[] data, int channels)
        {
            int n = data.Length / channels;
            lock (gate)
            {
                if (builtin || synth.voiceCount > 0)
                {
                    if (mono.Length < n) mono = new float[n];
                    jukebox.Schedule();
                    synth.Render(mono, 0, n);
                    for (int i = 0, k = 0; i < n; i++)
                        for (int c = 0; c < channels; c++, k++) data[k] = builtin ? mono[i] : data[k] + mono[i];
                }
                bus.Process(data, channels);
            }
        }

        void OnGUI()
        {
            if (toast == null || Time.unscaledTime > toastUntil) return;
            toastStyle ??= new GUIStyle(GUI.skin.box) { fontSize = 18, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            if (toastSize.x == 0) toastSize = toastStyle.CalcSize(new GUIContent(toast)) + new Vector2(24, 12);
            var size = toastSize;
            GUI.Box(new Rect((Screen.width - size.x) / 2, Screen.height - size.y - 48, size.x, size.y), toast, toastStyle);
        }
    }
}
