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
        /// <summary>
        /// The 10 m canopy score where you hear from, 0..1 (TreeRenderer.Canopy, the camera's, eased as the
        /// light reads it); with the rider's own canopy it sets how much forest the rider's sounds get (ForestMix.Stand)
        /// </summary>
        double listenerCanopy { get; }
        /// <summary>edge 0..1 signed, and the sign that makes it toe side (Rider.ToeSign)</summary>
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
        /// <summary>"ramp", "graze", ... (Rider.LastHit) this frame</summary>
        string lastHit { get; }
        SurfaceInfo surface { get; }
        SnowState snow { get; }
        bool unstrapped { get; }
        bool onFoot { get; }
        double exertion { get; }
        StrapState strapState { get; }
        SkateState skate { get; }
        /// <summary>how long the back foot takes out of its binding (s)</summary>
        double skateUnclip { get; }
        Discipline discipline { get; }
        bool pressing { get; }
        /// <summary>Arcade's press alone, as TS sounds it; Realistic's balance is <see cref="tipping"/></summary>
        double pressBalance { get; }
        /// <summary>how near he is to losing his balance, on a press or a rail (<see cref="Tipping.Alarm"/>, 0 to 1)</summary>
        double tipping { get; }
        /// <summary>the rail or box being ground, null off them (FEAT-555)</summary>
        JibType? grind { get; }
    }

    /// <summary>
    /// the sim's Rider as IRideSounds; the driver sets the frame flags (lift, chair, tuck, tree thump, the canopy heard)
    /// before each RideAudio.Update
    /// </summary>
    public sealed class RiderSounds : IRideSounds
    {
        public readonly Rider r;
        public bool onLift { get; set; }
        public bool chairPassed { get; set; }
        public bool tuck { get; set; }
        public double treeThump { get; set; }
        public double listenerCanopy { get; set; }
        public RiderSounds(Rider r) { this.r = r; }

        public double speed => r.Speed;
        /// <summary>a late hop along a jib (GrindState.Lift) sounds like the air it looks like, and lands with the clank</summary>
        bool Hopping => r.Grinding && r.Rail.Lifted;
        public bool onGround => r.OnGround && !Hopping;
        public double edgeAngle => r.EdgeAngle;
        public double toeSign => r.ToeSign;
        public double hardCarve => r.HardCarve;
        public double lateralG => r.LateralG;
        public double skid => r.Skid;
        public double scrape => r.Grinding ? Grind.Scrape(r) : r.Scrape;
        public double landingShock => r.LandingShock;
        public double slopeDeg => r.SlopeDeg;
        public double airTime => r.AirTime;
        public double vz => r.Vz;
        public double crashed => r.Crashed;
        public string lastHit => r.LastHit;
        public SurfaceInfo surface => r.Surface;
        public SnowState snow => r.Snow;
        public bool unstrapped => r.Unstrapped;
        public bool onFoot => r.IsOnFoot;
        public double exertion => r.Exertion;
        public StrapState strapState => r.StrapState;
        public SkateState skate => r.Skate;
        public double skateUnclip => r.SkateTune.Unclip;
        public Discipline discipline => r.Discipline;
        public bool pressing => r.Pressing;
        public double pressBalance => r.JumpMode == JumpMode.Real ? 0 : r.PressBalance;
        public double tipping => Tipping.Held(r).Alarm;
        public JibType? grind => r.Grinding && !Hopping ? r.Rail.Jib.Type : (JibType?)null;
    }
}
