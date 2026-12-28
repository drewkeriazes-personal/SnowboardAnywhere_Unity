using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// The sounds with a place on the mountain, heard from the camera: a side, quieter and duller with distance, a hit as late
    /// as sound travels. Whatever makes them says so each frame (<see cref="Keep"/> for a steady one, <see cref="Hit"/> for a
    /// single one), then <see cref="Step"/> ends the frame: the loudest <see cref="Voices"/> steady ones play, and one nobody
    /// asked for again fades out. A frame behind a screen ends with <see cref="Rest"/> instead, which fades the hits too.
    /// The main thread's, but for <see cref="Render"/>.
    /// </summary>
    public sealed class WorldSound
    {
        /// <summary>
        /// how many steady sounds, and how many hits, play at once; a hit past that is skipped. Eight steady: a busy base has four
        /// lift stations in reach, its people, its music and two riders, and with fewer each rider passing would cut the music off
        /// </summary>
        public const int Voices = 8, Hits = 6;
        /// <summary>m/s, in air a little below freezing</summary>
        public const double SpeedOfSound = 330;
        /// <summary>how much louder a new sound must be to take a voice from one playing, so two alike do not trade it</summary>
        const double Holds = 1.25;
        /// <summary>a level (before the volume) nobody hears</summary>
        const double Silent = 1e-4;
        /// <summary>how far a hit's pitch sits from its recording's, either way, and how much quieter than asked it may be</summary>
        const double PitchSpread = 0.07, LevelSpread = 0.3;

        readonly WorldTakes _takes;
        readonly Rng _random;
        readonly TakePicker[] _pickers;
        readonly List<(WorldSource source, double loud)> _offers = new List<(WorldSource, double)>();
        readonly WorldSource[] _chosen = new WorldSource[Voices];
        readonly WorldMix _mix;
        Ear _ear = new Ear(default, new V3(0, 1, 0), new V3(0, 0, 1));
        double _level = 1;

        public WorldSound(double sampleRate, WorldTakes takes, uint seed)
        {
            _takes = takes;
            _random = new Rng(seed);
            _pickers = Array.ConvertAll((WorldSlot[])Enum.GetValues(typeof(WorldSlot)), _ => new TakePicker(sitsOut: false));
            _mix = new WorldMix(sampleRate, takes, seed + 1);
        }

        /// <summary>the ambience volume, 0..1; at 0 nothing is rendered</summary>
        public double Level { get => _level; set => _level = SnowShares.Unit(value); }

        /// <summary>takes every hit while it is set, and the delay it was asked for with (s), for the tests</summary>
        public List<(WorldSlot slot, V3 at, double delay)> Log { get; set; }

        /// <summary>the loudest steady sound of the last frame, before the volume</summary>
        public double Loudest { get; private set; }

        /// <summary>render quanta dropped because they were not finite</summary>
        public int Faults => _mix.Faults;

        /// <summary>where the world is heard from now</summary>
        public void Listen(in Ear ear)
        {
            if (ear.Finite) _ear = ear;
        }

        /// <summary>where the world is heard from, pack metres</summary>
        public V3 At => _ear.At;

        /// <summary>is this place near enough to hear this sound from at all?</summary>
        public bool Carries(WorldSlot slot, V3 at) => Loud(slot, at, 1) > 0;

        double Loud(WorldSlot slot, V3 at, double level) => level * WorldTakes.CarryOf(slot).Gain((at - _ear.At).Length);

        /// <summary>
        /// A steady sound this frame. <paramref name="id"/> tells it from the slot's others and stays the same from frame to
        /// frame; a <paramref name="level"/> of 1 is <see cref="Take.SteadyRms"/>.
        /// </summary>
        public void Keep(int id, WorldSlot slot, V3 at, double level, double pitch = 1)
        {
            double loud = Loud(slot, at, level);
            if (Heard(loud) && pitch > 0 && !double.IsInfinity(pitch)) _offers.Add((new WorldSource(id, slot, at, level, pitch), loud));
        }

        /// <summary>a single sound, <paramref name="delay"/> s from now and as late again as it takes to get here</summary>
        public void Hit(WorldSlot slot, V3 at, double level, double delay = 0)
        {
            if (_level <= 0 || !Heard(Loud(slot, at, level)) || !(delay >= 0) || double.IsInfinity(delay)) return;
            var takes = _takes.Of(slot);
            int pick = _pickers[(int)slot].Next(takes.Length, _random.next());
            if (pick < 0) return;
            Log?.Add((slot, at, delay));
            double pitch = 1 + PitchSpread * (2 * _random.next() - 1), quieter = 1 - LevelSpread * _random.next();
            _mix.Play(new WorldSource(0, slot, at, level * quieter, pitch), takes[pick], delay + (at - _ear.At).Length / SpeedOfSound);
        }

        /// <summary>false for a NaN too</summary>
        static bool Heard(double loud) => loud > Silent && !double.IsInfinity(loud);

        /// <summary>the frame is over, and the world is not heard in it: everything fades, a hit already playing with the rest</summary>
        public void Rest()
        {
            _offers.Clear();
            End(resting: true);
        }

        /// <summary>the frame is over: what was asked for in it is what plays</summary>
        public void Step() => End(resting: false);

        void End(bool resting)
        {
            Loudest = 0;
            for (int i = 0; i < _offers.Count; i++)
            {
                var (source, loud) = _offers[i];
                Loudest = Math.Max(Loudest, loud);
                if (VoiceOf(source) >= 0) _offers[i] = (source, loud * Holds);
            }
            _offers.Sort((a, b) => b.loud.CompareTo(a.loud));
            if (_offers.Count > Voices) _offers.RemoveRange(Voices, _offers.Count - Voices);
            for (int v = 0; v < Voices; v++)
                if (!Offered(_chosen[v])) _chosen[v] = default;
            foreach (var (source, _) in _offers)
            {
                int v = VoiceOf(source);
                _chosen[v >= 0 ? v : Array.FindIndex(_chosen, c => c.Level <= 0)] = source;
            }
            _offers.Clear();
            _mix.Set(_ear, _chosen, _level, resting);
        }

        bool Offered(in WorldSource playing)
        {
            foreach (var (source, _) in _offers) if (source.Same(playing)) return true;
            return false;
        }

        int VoiceOf(in WorldSource source)
        {
            for (int v = 0; v < Voices; v++) if (source.Same(_chosen[v])) return v;
            return -1;
        }

        /// <summary>the audio thread: adds <paramref name="count"/> samples to both sides</summary>
        public void Render(float[] left, float[] right, int count) => _mix.Render(left, right, count);
    }

    /// <summary>a sound at a place; one at level 0 is none</summary>
    readonly struct WorldSource
    {
        public WorldSource(int id, WorldSlot slot, V3 at, double level, double pitch)
        {
            Id = id;
            Slot = slot;
            At = at;
            Level = level;
            Pitch = pitch;
        }

        public int Id { get; }
        public WorldSlot Slot { get; }
        public V3 At { get; }
        public double Level { get; }
        public double Pitch { get; }

        public bool Same(in WorldSource o) => Level > 0 && o.Level > 0 && Id == o.Id && Slot == o.Slot;
    }
}
