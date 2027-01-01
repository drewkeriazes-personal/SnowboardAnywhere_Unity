using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The rider physics and feel constants. Port of game/src/sim/rider/tuning.ts: the same values, each TS name in
    /// PascalCase (STOP_GAMMA is StopGamma; I_OPEN and I_TUCK are InertiaOpen and InertiaTuck). The notes on what each
    /// one means live in the TS file; only the grouping is kept here.
    /// </summary>
    public static class Tuning
    {
        // ---- units and the fixed step
        public const double G = 9.81;
        public const double Step = 1.0 / 120;
        public const double D2R = Math.PI / 180;

        // ---- brake (FEAT-065, FEAT-133)
        public const double StopGamma = 84 * D2R;
        public const double GammaSoft = 40 * D2R, GammaHard = 90 * D2R, PsiSoft = 25 * D2R, PsiDig = 12 * D2R, BrakeModIn = 0.2;
        public const double HeadFollow = 10;
        public const double BrakeTrench = 0.35, BrakeTrenchT = 0.12;
        public const double SwingIn = 0.25, SwingOut = 0.3;
        public const double BrakeMax = 14;
        public const double ParkSpeed = 1;
        public const double PloughSpeed = 5;

        // ---- on foot (FEAT-067, FEAT-068, BUG-045, BUG-112)
        public const double UnstrapTime = 0.8, StrapTime = 1.0;
        public const double UnstrapSpeed = 1.5, StrapSpeed = 0.3;
        public const double StepUp = 0.45, StepTime = 0.25, ClimbUp = 1.4, MantleTime = 0.9, MantleProbe = 0.7;
        public const double Walk = 1.4, Sprint = 3.8, Back = 0.6;
        public const double ClimbMax = 35, CrawlMax = 45, Crawl = 0.6, BodyL = 2.5;
        public const double CrawlFloor = 0.6, CrawlSprint = 1.5, SinkSlow = 2.2, SinkFloor = 0.4, CrawlSink = 0.5, ClimbMinPace = 0.4;

        // ---- snow conditions: powder, presses in powder, chop (FEAT-053, FEAT-152, FEAT-159)
        public const double PlaneSpeed = 12; public const double PowderDrag = 0.012, SinkDrag = 0.08, SinkSpeed = 6;
        public const double ShrubDrag = 1.0, ShrubDragV = 0.1;
        public const double SinkNose = 0.6, SinkNoseSpeed = 0.6, SinkTail = 0.75, PdNoseDrag = 1.5, PdTailEase = 1;
        public const double ChopGap = 0.2, ChopYaw = 0.035, ChopKick = 0.3, ChopSpeed = 12;

        // ---- edge and carve (FEAT-127, BUG-053), the fall line and edge catch (FEAT-134), the hard carve (FEAT-148)
        public static readonly Feel FeelBoard = new Feel(1.9, 0.9, 9, 7.8, 72 * D2R, 45 * D2R, 400 * D2R, 0.12, 0.55, 0.9, 0.45, true, 0.0055, 0.0025);
        public static readonly Feel FeelSki = new Feel(2.4, 1.1, 8, 13, 68 * D2R, 42 * D2R, 460 * D2R, 0.08, 0.65, 0.75, 0.6, false, 0.005, 0.0021);
        /// <summary>TS FEEL[discipline]</summary>
        public static Feel FeelFor(Discipline d) => d == Discipline.Ski ? FeelSki : FeelBoard;
        public const double EdgeFull = 60 * D2R;
        public const double GripEdge = 40 * D2R;
        public const double PhiMax = 68 * D2R;
        public const double AngSlow = 25 * D2R;
        public const double TuckEdge = 0.85, SquatEdge = 5 * D2R, PressEdge = 0.4;
        public const double EdgeEase = 30;
        public const double EdgeSnap = 1.5;
        public const double SteerYaw = 0.25;
        public const double GinFight = 0.5;
        public const double GripFlatReal = 0.12, FallYaw = 2, FallYawSpeed = 15, FallEdge = 12 * D2R, StandEdge = 10 * D2R;
        public const double FallLeadV = 1.5, FallClimb = 0.7;
        public const double FallFollow = 2;
        public const double CatchEdge = 15 * D2R, CatchGuard = 6 * D2R, CatchDig = 25, CatchFlat = 1.5, CatchRough = 0.15;
        public const double CatchDrift = 1, CatchDriftSpan = 2, CatchSlip = 20 * D2R, CatchSlipSpan = 20 * D2R;
        public const double SlipHold = 4 * D2R, SlipWash = 30 * D2R;
        public const double HardIn = 0.12, HardPsi = 80 * D2R, HardRoll = 1.5, HardRollV = 10, HardRollMin = 0.45, HardPhi = 69 * D2R, HardG = 2.6;
        public const double HardDriveT = 0.15, WashShare = 0.35, WashV0 = 8, WashSpan = 12, WashRate = 38, WashDrain = 3;
        public const double GroomedBonus = 0.4, GroomedGrip = 1 + GroomedBonus;
        public const double HardSlack = 1.2;
        public const double HardDrag = 0.06;
        public const double HardSkid = 1.2;
        public const double HardDeep = 0.3;
        public const double HardSteer = 0.3, HardMinSpeed = 3;

        // ---- squat (FEAT-111), jumps (FEAT-311, BUG-055), rocks (BUG-141) and flips (FEAT-110)
        public const double SquatIn = 0.25;
        public const double SquatGrip = 0.08;
        public const double SquatAero = 0.3;
        public static readonly JumpPop JumpPopArcade = new JumpPop(2.5, 4.5, 1.15, 1.3, 1.2, 3.5, true);
        public static readonly JumpPop JumpPopReal = new JumpPop(1.3, 1.46, 1.1, 1.1, 0.6, 6.5, false);
        /// <summary>TS JUMP_POP[jumpMode]</summary>
        public static JumpPop JumpPopFor(JumpMode m) => m == JumpMode.Arcade ? JumpPopArcade : JumpPopReal;
        /// <summary>TS ROCK_RAMP.arcade</summary>
        public const double RockRampArcadeBase = 1.5, RockRampArcadeKick = 0.5, RockRampArcadeLoss = 0.12;
        public static readonly double RockSteepest = Math.Tan(60 * D2R);
        public const double RockOn = 0.05;
        public static readonly double RockFace = Math.Tan(40 * D2R);
        public const double RockSpan = 1.0;
        public const double SquatSpringWindow = 0.25;
        public const double FlipRate = 1.1 * Math.PI * 2;
        public const double FlipEase = 6, FlipDecay = 4;
        public const double InertiaOpen = 16, InertiaTuck = 4.7, TuckTime = 0.2;
        public const double FlipClean = 35 * Math.PI / 180, FlipCrash = 60 * Math.PI / 180;
        /// <summary>
        /// The air's spin needs a wind-up, as the ollie's pop needs the press (Drew, Dec 15: a slight turn off a bump spun
        /// the rider round): a turn held while the jump charges coils it fully in SpinWindTime s, and off the charge it
        /// lets go in SpinWindFade s. Taste values
        /// </summary>
        public const double SpinWindTime = 0.3, SpinWindFade = 0.4;
        /// <summary>
        /// The air time (s) from which a spin or flip with no set-up answers (<see cref="AirTune"/>), chosen at the takeoff:
        /// at once off a lip or built snow; off other snow only past the longest pop off the flat (0.7 s), so a hop holds its
        /// line and a big drop is not dead; and never off a bump field, of at least LateBumps of a full one. LateEase: how
        /// fast it comes in after that (s)
        /// </summary>
        public const double LateAtOnce = -1, LateOpen = 0.7, LateNever = double.PositiveInfinity, LateBumps = 0.5, LateEase = 0.2;
        /// <summary>how hard a flip with no set-up closes on the pitch it stops at (1/s): it overshoots by under 5%</summary>
        public const double LateFlipPull = 2.7;

        // ---- switch (FEAT-139), skating (FEAT-085, BUG-054), the press lean (FEAT-112)
        public const double FakieSpeed = 2.5;
        public const double SwitchGrip = 0.04;
        public const double SkateAcc = 4.2, SkateMax = 5.5, SkateSlope = 20, SkatePeriod = 0.6;
        public const double SkateUnclip = 0.3, SkateClip = 0.4, SkatePush = 0.45, SkateSteer = 0.35, SkateYaw = 1.2, SkateHyst = 0.5;
        public const double LeanIn = 0.2, PressGrip = 0.35, PressDrag = 0.05;

        // ---- leaving the snow off lips and side hits (FEAT-277)
        public const double TakeoffLift = 1.5, LipLift = 0.1;
        public const double LipSpan = 3, LipBend0 = 0.1, LipBend1 = 0.2;
        public const int LipSamples = 3;
        /// <summary>the slowest a rider leaves the snow over a rollover, and over a built kicker's lip (m/s)</summary>
        public const double TakeoffSpeed = 6, KickerSpeed = 2;
        public const double LipRise = 0.1;
        /// <summary>
        /// <see cref="TakeoffLift"/> on a fully bumped up groomer: standing on stiff legs the board leaves where the snow falls
        /// away at about 1.5 g, on soft knees (a full squat) at about 3.5 g, as the moguls' legs hold it
        /// </summary>
        public const double SoftLiftStiff = 0.04, SoftLiftKnees = 0.2;
        public const double LipPreload = 0.8, LipFlex = 0.6;

        // ---- press balance (FEAT-140, FEAT-152)
        public const double PbDrift = 0.2, PbHoldMax = 1.6, PbHoldT = 4.6, PbSpeed = 0.04, PbUnstable = 1.0, PbBump = 2.4, PbPush = 0.35, PbCorrect = 1.5, PbStall = 3;
        public const double PbGapMin = 0.8, PbGapMax = 2.2, PbPushT = 0.15;
        public const double PbCorrectOver = 1.4;
        public const double PbShiftT = 0.15;
        public const double PressRange = 1.6;
        /// <summary>TS PB_LEVEL[mode]: drift, jitter and push scale, runaway scale</summary>
        public static (double, double) PbLevel(PressMode m) => m == PressMode.Easy ? (0.5, 0.6) : m == PressMode.Hard ? (1.5, 1.3) : (1.0, 1.0);
        public const double PbBumpAcc = 15, PbCrud = 0.35, PbBumpDrift = 2, PbAir = 0.3;
        public const double PbLandWindow = 0.5;
        public const double PbPowder = 0.55, PbPowderFast = 0.4, PbPowderSteady = 0.4, PbPowderCalm = 0.25;
        public const double PressMinReport = 0.5;

        // ---- the crash slide (FEAT-288)
        public const double CrashMuTumble = 0.5, CrashMuSlide = 0.3, CrashTumbleT = 1.5, CrashTumbleEase = 0.5;
        /// <summary>TS CRASH_MU_SNOW: friction by snow</summary>
        public const double CrashMuGroomed = 1, CrashMuPowder = 1.4, CrashMuChop = 1.15, CrashMuIce = 0.55, CrashMuSlush = 1.3, CrashMuRock = 1.5;
        public const double CrashDrag = 0.01;
        public const double CrashLoss = 0.25;
        public const double CrashUpSpeed = 2;
        public const double CrashArrestT = 4, CrashArrest = 8, CrashMax = 6;
        public const double CrashAssistMu = 0.6;
        public const double CrashDrop = 0.3;
        public const double CrashLandDrag = 0.03, CrashRolloverSpeed = 3;
        public const double CrashHitLoss = 0.8, CrashWallSpeed = 3;
        public const double BodyR = 0.4;
    }

    /// <summary>FEAT-127: feel constants per discipline (TS Feel)</summary>
    public sealed class Feel
    {
        public readonly double Pivot, PivotTuck, PivotFade, Sidecut, PsiMax, PsiPowder, Roll, Angulation, GripFlat, GripEdge, Brake, Aero, AeroTuck;
        public readonly bool Fakie;
        /// <summary>
        /// what a board of its own changes (<see cref="BoardTune"/>), each at 1 where nothing does: the grip, and again on slick snow,
        /// how far the tail slides out, the pop, the edge catch, float in loose snow, chop, riding backward, balancing a press, what a
        /// skid costs, how long a trigger takes to swing it across, and how overloaded the edge can be before he goes down
        /// </summary>
        public readonly double Hold, Ice, Slide, Pop, Catch, Float, Chop, Backward, Press, Scrub, Swing, Wash;
        /// <summary>the most a hard carve pulls (g) and the lean that balances it (rad)</summary>
        public readonly double HardG, HardPhi;

        public Feel(double pivot, double pivotTuck, double pivotFade, double sidecut, double psiMax, double psiPowder, double roll, double angulation,
            double gripFlat, double gripEdge, double brake, bool fakie, double aero, double aeroTuck,
            double hold = 1, double ice = 1, double slide = 1, double pop = 1, double @catch = 1, double @float = 1, double chop = 1,
            double backward = 1, double press = 1, double scrub = 1, double swing = 1, double wash = 1,
            double hardG = Tuning.HardG, double hardPhi = Tuning.HardPhi)
        {
            this.Pivot = pivot; this.PivotTuck = pivotTuck; this.PivotFade = pivotFade; this.Sidecut = sidecut; this.PsiMax = psiMax;
            this.PsiPowder = psiPowder; this.Roll = roll; this.Angulation = angulation; this.GripFlat = gripFlat; this.GripEdge = gripEdge;
            this.Brake = brake; this.Fakie = fakie; this.Aero = aero; this.AeroTuck = aeroTuck;
            Hold = hold; Ice = ice; Slide = slide; Pop = pop; Catch = @catch; Float = @float; Chop = chop; Backward = backward;
            Press = press; Scrub = scrub; Swing = swing; Wash = wash;
            HardG = hardG; HardPhi = hardPhi;
        }

        /// <summary>the snow's own grip where it starts to be slick, and on ice, where a sharp edge tells most</summary>
        const double SlickFrom = 0.85, SlickFull = 0.5;

        /// <summary>the share of the plain board's grip this one has here: none of it is the edge's in deep snow (`deep`, 0..1)</summary>
        internal double Holds(SnowState snow, double deep)
        {
            double firm = Hold * (1 + (Ice - 1) * Math.Clamp((SlickFrom - snow.grip) / (SlickFrom - SlickFull), 0, 1));
            return firm + (1 - firm) * deep;
        }

        internal Feel Copy() => (Feel)MemberwiseClone();
    }

    /// <summary>FEAT-311: one row of TS JUMP_POP</summary>
    public sealed class JumpPop
    {
        public readonly double Base, Charge, Squat, Ollie, Pitch, Spin;
        public readonly bool SlopeKick;

        public JumpPop(double @base, double charge, double squat, double ollie, double pitch, double spin, bool slopeKick)
        {
            this.Base = @base; this.Charge = charge; this.Squat = squat; this.Ollie = ollie; this.Pitch = pitch; this.Spin = spin; this.SlopeKick = slopeKick;
        }
    }
}
