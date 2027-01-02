using System;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// The band a steady sound keeps of its recording: a highpass at <see cref="Low"/> Hz and a steep lowpass whose
    /// corner the ride moves. Keeping the bands apart is what keeps the snows apart, whatever recording is dropped in.
    /// </summary>
    public readonly struct SnowBand
    {
        /// <summary>Butterworth, in WebAudio's dB</summary>
        const float Q = -3.01f;

        SnowBand(float low, float high, double even)
        {
            Low = low;
            High = high;
            Even = even;
        }

        public float Low { get; }
        /// <summary>Hz: the lowpass corner the recordings are levelled at</summary>
        public float High { get; }
        /// <summary>
        /// how far a recording's own ups and downs are flattened, 0..1: a glide must be steady, whatever knocks the
        /// recording has in it, where a brake keeps its roughness
        /// </summary>
        public double Even { get; }

        /// <summary>a steady slot's band</summary>
        public static SnowBand Of(BoardSlot slot) => slot switch
        {
            BoardSlot.Powder => new SnowBand(90, 380, 0.85),
            BoardSlot.PowderPush => new SnowBand(260, 1300, 0.6),
            BoardSlot.Groomed => new SnowBand(180, 520, 0.9),
            BoardSlot.Carve => new SnowBand(900, 3200, 0.85),
            BoardSlot.Ice => new SnowBand(600, 7500, 0.95),
            BoardSlot.Brake => new SnowBand(200, 6000, 0.7),
            BoardSlot.Wind => new SnowBand(40, 420, 0.2),
            _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, "a hit has no band"),
        };

        /// <summary>a steady world sound's band; its place moves the corner (<see cref="Carry.Corner"/>)</summary>
        public static SnowBand Of(WorldSlot slot) => slot switch
        {
            // clear of the lift ride's own 55 Hz hum and bull wheel, which play while you sit beside it
            WorldSlot.LiftMotor => new SnowBand(130, 4000, 0.5),
            // wide, as heard outdoors: a narrow band would put them in a tube
            WorldSlot.Murmur => new SnowBand(150, 5000, 0),
            WorldSlot.LodgeMusic => new SnowBand(60, 6000, 0),
            // each recording swells as somebody goes by; here the place does that
            WorldSlot.RiderPass => new SnowBand(250, 6500, 0.85),
            // lower than the crowd's hiss: a board with weight on it
            WorldSlot.MatePass => new SnowBand(160, 5200, 0.8),
            _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, "a hit has no band"),
        };

        /// <summary>the low roll under the rider's own chair (<see cref="Dsp.LiftRumble"/>), as it is heard</summary>
        public static SnowBand LiftRumble => new SnowBand(45, 220, 0.5);

        /// <summary>the same band in a recording that will be played at <paramref name="speed"/> times its own</summary>
        public SnowBand Before(double speed) => new SnowBand((float)(Low / speed), (float)(High / speed), Even);

        /// <summary>a loop as it sounds in this band, its last stretch run first to settle the filters</summary>
        public float[] Keep(float[] loop, double rate)
        {
            var filter = new Filter(this);
            filter.Set(High, rate);
            for (int i = Math.Max(0, loop.Length - (int)(rate / 10)); i < loop.Length; i++) filter.Next(loop[i]);
            return Array.ConvertAll(loop, filter.Next);
        }

        /// <summary>one read through the band</summary>
        public sealed class Filter
        {
            readonly SnowBand _band;
            readonly Biquad _low = new Biquad(FilterType.highpass);
            readonly Biquad _high = new Biquad(FilterType.lowpass), _steeper = new Biquad(FilterType.lowpass);

            public Filter(SnowBand band) { _band = band; }

            public void Set(float high, double rate)
            {
                _low.Set(_band.Low, Q, rate);
                _high.Set(high, Q, rate);
                _steeper.Set(high, Q, rate);
            }

            public float Next(float x) => _steeper.Process(_high.Process(_low.Process(x)));

            public void Clear()
            {
                _low.Clear();
                _high.Clear();
                _steeper.Clear();
            }
        }
    }
}
