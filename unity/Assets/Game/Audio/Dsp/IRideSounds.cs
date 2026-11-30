using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// What the ride sounds read each frame: the TS GameAudio.update arguments (the rider, tuck, on a lift, the chair
    /// passing a tower). The sim's Rider has all the rider fields (RiderSounds wraps one); the ride driver adds the frame flags
    /// and the tree thump. A lift ride sets `onLift` while seated and `chairPassed` on the frame the chair passes a tower; until
    /// the lifts land (U-30s) nothing sets them.
    /// </summary>
    public interface IRideSounds
    {
        double speed { get; }
        bool onGround { get; }
        /// <summary>riding a chair (TS `riding`): the wind ducks, the drive hums, chimes and the bull wheel at both ends</summary>
        bool onLift { get; }
        /// <summary>the frame the chair passes a tower (TS LiftRide.passedTower): a clunk</summary>
        bool chairPassed { get; }
        bool tuck { get; }
        /// <summary>
        /// FEAT-217: snow off a tree onto the rider this frame, 0..1 (0 for none): TS TreeBrush.update's return, the thump
        /// of brushing a snowy bough or slamming a trunk (U-47's TreeSnowShed / TreeBrush thump). A puff and a sifting hiss.
        /// </summary>
        double treeThump { get; }
        /// <summary>edge 0..1 signed, and the sign that makes it toe side (Rider.toeSign)</summary>
        double edgeAngle { get; }
        double toeSign { get; }
        double hardCarve { get; }
        double lateralG { get; }
        double skid { get; }
        double scrape { get; }
        double landingShock { get; }
        double slopeDeg { get; }
        double airTime { get; }
        double vz { get; }
        double crashed { get; }
        /// <summary>"ramp", "graze", ... (Rider.lastHit) this frame</summary>
        string lastHit { get; }
        SurfaceInfo surface { get; }
        SnowState snow { get; }
        bool unstrapped { get; }
        bool onFoot { get; }
        double exertion { get; }
        StrapState strapState { get; }
        SkateState skate { get; }
        Discipline discipline { get; }
        bool pressing { get; }
        double pressBalance { get; }
    }

    /// <summary>the sim's Rider as IRideSounds; the driver sets the frame flags (lift, chair, tuck, tree thump) before each RideAudio.Update</summary>
    public sealed class RiderSounds : IRideSounds
    {
        public readonly Rider r;
        public bool onLift { get; set; }
        public bool chairPassed { get; set; }
        public bool tuck { get; set; }
        public double treeThump { get; set; }
        public RiderSounds(Rider r) { this.r = r; }

        public double speed => r.speed;
        public bool onGround => r.onGround;
        public double edgeAngle => r.edgeAngle;
        public double toeSign => r.toeSign;
        public double hardCarve => r.hardCarve;
        public double lateralG => r.lateralG;
        public double skid => r.skid;
        public double scrape => r.scrape;
        public double landingShock => r.landingShock;
        public double slopeDeg => r.slopeDeg;
        public double airTime => r.airTime;
        public double vz => r.vz;
        public double crashed => r.crashed;
        public string lastHit => r.lastHit;
        public SurfaceInfo surface => r.surface;
        public SnowState snow => r.snow;
        public bool unstrapped => r.unstrapped;
        public bool onFoot => r.onFoot;
        public double exertion => r.exertion;
        public StrapState strapState => r.strapState;
        public SkateState skate => r.skate;
        public Discipline discipline => r.discipline;
        public bool pressing => r.pressing;
        public double pressBalance => r.pressBalance;
    }
}
