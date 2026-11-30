using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// FEAT-165: the rider physics and feel constants (sim/rider/tuning.ts), same names and values. The notes on what
    /// each one means live in the TS file; only the grouping is kept here.
    /// </summary>
    public static class Tuning
    {
        // ---- units and the fixed step
        public const double G = 9.81;
        public const double STEP = 1.0 / 120;
        public const double D2R = Math.PI / 180;

        // ---- brake (FEAT-065, FEAT-133)
        public const double STOP_GAMMA = 84 * D2R;
        public const double GAMMA_SOFT = 40 * D2R, GAMMA_HARD = 90 * D2R, PSI_SOFT = 25 * D2R, PSI_DIG = 12 * D2R, BRAKE_MOD_IN = 0.2;
        public const double HEAD_FOLLOW = 10;
        public const double BRAKE_TRENCH = 0.35, BRAKE_TRENCH_T = 0.12;
        public const double SWING_IN = 0.25, SWING_OUT = 0.3;
        public const double BRAKE_MAX = 14;
        public const double PARK_SPEED = 1;
        public const double PLOUGH_SPEED = 5;

        // ---- on foot (FEAT-067, FEAT-068, BUG-045, BUG-112)
        public const double UNSTRAP_TIME = 0.8, STRAP_TIME = 1.0;
        public const double UNSTRAP_SPEED = 1.5, STRAP_SPEED = 0.3;
        public const double STEP_UP = 0.45, STEP_TIME = 0.25, CLIMB_UP = 1.4, MANTLE_TIME = 0.9, MANTLE_PROBE = 0.7;
        public const double WALK = 1.4, SPRINT = 3.8, JOG = 2.4, BACK = 0.6;
        public const double STAMINA = 4;
        public const double STAMINA_RESUME = 1.5;
        public const double CLIMB_MAX = 35, CRAWL_MAX = 45, CRAWL = 0.6, BODY_L = 2.5;
        public const double CRAWL_FLOOR = 0.6, CRAWL_SPRINT = 1.5, SINK_SLOW = 2.2, SINK_FLOOR = 0.4, CRAWL_SINK = 0.5, CLIMB_MIN_PACE = 0.4;

        // ---- snow conditions: powder, presses in powder, chop (FEAT-053, FEAT-152, FEAT-159)
        public const double PLANE_SPEED = 12; public const double POWDER_DRAG = 0.012, SINK_DRAG = 0.08, SINK_SPEED = 6;
        public const double SHRUB_DRAG = 1.0, SHRUB_DRAG_V = 0.1;
        public const double SINK_NOSE = 0.6, SINK_NOSE_SPEED = 0.6, SINK_TAIL = 0.75, PD_NOSE_DRAG = 1.5, PD_TAIL_EASE = 1;
        public const double CHOP_GAP = 0.2, CHOP_YAW = 0.035, CHOP_KICK = 0.3, CHOP_SPEED = 12;

        // ---- edge and carve (FEAT-127, BUG-053), the fall line and edge catch (FEAT-134), the hard carve (FEAT-148)
        public static readonly Feel FEEL_BOARD = new Feel(1.9, 0.9, 9, 7.8, 72 * D2R, 45 * D2R, 400 * D2R, 0.12, 0.55, 0.9, 0.45, true, 0.0055, 0.0025);
        public static readonly Feel FEEL_SKI = new Feel(2.4, 1.1, 8, 13, 68 * D2R, 42 * D2R, 460 * D2R, 0.08, 0.65, 0.75, 0.6, false, 0.005, 0.0021);
        /// <summary>TS FEEL[discipline]</summary>
        public static Feel FEEL(Discipline d) => d == Discipline.ski ? FEEL_SKI : FEEL_BOARD;
        public const double EDGE_FULL = 60 * D2R;
        public const double GRIP_EDGE = 40 * D2R;
        public const double PHI_MAX = 68 * D2R;
        public const double ANG_SLOW = 25 * D2R;
        public const double TUCK_EDGE = 0.85, SQUAT_EDGE = 5 * D2R, PRESS_EDGE = 0.4;
        public const double EDGE_EASE = 30;
        public const double EDGE_SNAP = 1.5;
        public const double STEER_YAW = 0.25;
        public const double GIN_FIGHT = 0.5;
        public const double GRIP_FLAT_REAL = 0.12, FALL_YAW = 2, FALL_YAW_SPEED = 15, FALL_EDGE = 12 * D2R, STAND_EDGE = 10 * D2R;
        public const double FALL_LEAD_V = 1.5, FALL_CLIMB = 0.7;
        public const double FALL_FOLLOW = 2;
        public const double CATCH_EDGE = 15 * D2R, CATCH_GUARD = 6 * D2R, CATCH_DIG = 25, CATCH_FLAT = 1.5, CATCH_ROUGH = 0.15;
        public const double CATCH_DRIFT = 1, CATCH_DRIFT_SPAN = 2, CATCH_SLIP = 20 * D2R, CATCH_SLIP_SPAN = 20 * D2R;
        public const double SLIP_HOLD = 4 * D2R, SLIP_WASH = 30 * D2R;
        public const double HARD_IN = 0.12, HARD_PSI = 80 * D2R, HARD_ROLL = 1.5, HARD_ROLL_V = 10, HARD_ROLL_MIN = 0.45, HARD_PHI = 69 * D2R, HARD_G = 2.6;
        public const double HARD_DRIVE_T = 0.15, WASH_SHARE = 0.35, WASH_V0 = 8, WASH_SPAN = 12, WASH_RATE = 38, WASH_DRAIN = 3;
        public const double GROOMED_BONUS = 0.4, GROOMED_GRIP = 1 + GROOMED_BONUS;
        public const double HARD_SLACK = 1.2;
        public const double HARD_DRAG = 0.06;
        public const double HARD_SKID = 1.2;
        public const double HARD_DEEP = 0.3;
        public const double HARD_STEER = 0.3, HARD_MIN_SPEED = 3;

        // ---- squat (FEAT-111), jumps (FEAT-311, BUG-055), rocks (BUG-141) and flips (FEAT-110)
        public const double SQUAT_IN = 0.25;
        public const double SQUAT_GRIP = 0.08;
        public const double SQUAT_AERO = 0.3;
        public static readonly JumpPop JUMP_POP_ARCADE = new JumpPop(2.5, 4.5, 1.15, 1.3, 1.2, 3.5, true);
        public static readonly JumpPop JUMP_POP_REAL = new JumpPop(1.3, 1.46, 1.1, 1.1, 0.6, 6.5, false);
        /// <summary>TS JUMP_POP[jumpMode]</summary>
        public static JumpPop JUMP_POP(JumpMode m) => m == JumpMode.arcade ? JUMP_POP_ARCADE : JUMP_POP_REAL;
        /// <summary>TS ROCK_RAMP.arcade</summary>
        public const double ROCK_RAMP_ARCADE_BASE = 1.5, ROCK_RAMP_ARCADE_KICK = 0.5, ROCK_RAMP_ARCADE_LOSS = 0.12;
        public static readonly double ROCK_STEEPEST = Math.Tan(60 * D2R);
        public const double ROCK_ON = 0.05;
        public static readonly double ROCK_FACE = Math.Tan(40 * D2R);
        public const double ROCK_SPAN = 1.0;
        public const double SQUAT_SPRING_WINDOW = 0.25;
        public const double FLIP_RATE = 1.1 * Math.PI * 2;
        public const double FLIP_EASE = 6, FLIP_DECAY = 4;
        public const double I_OPEN = 16, I_TUCK = 4.7, TUCK_TIME = 0.2;
        public const double FLIP_CLEAN = 35 * Math.PI / 180, FLIP_CRASH = 60 * Math.PI / 180;

        // ---- switch (FEAT-139), skating (FEAT-085, BUG-054), the press lean (FEAT-112)
        public const double FAKIE_SPEED = 2.5;
        public const double SWITCH_GRIP = 0.04;
        public const double SKATE_ACC = 4.2, SKATE_MAX = 5.5, SKATE_SLOPE = 20, SKATE_PERIOD = 0.6;
        public const double SKATE_UNCLIP = 0.3, SKATE_CLIP = 0.4, SKATE_PUSH = 0.45, SKATE_STEER = 0.35, SKATE_YAW = 1.2, SKATE_HYST = 0.5;
        public const double LEAN_IN = 0.2, PRESS_GRIP = 0.35, PRESS_DRAG = 0.05;

        // ---- leaving the snow off lips and side hits (FEAT-277)
        public const double TAKEOFF_LIFT = 1.5, LIP_LIFT = 0.1;
        public const double LIP_SPAN = 3, LIP_BEND0 = 0.1, LIP_BEND1 = 0.2;
        public const int LIP_SAMPLES = 3;
        public const double LIP_RISE = 0.1;
        public const double LIP_PRELOAD = 0.8, LIP_FLEX = 0.6;

        // ---- press balance (FEAT-140, FEAT-152)
        public const double PB_DRIFT = 0.2, PB_HOLD_MAX = 1.6, PB_HOLD_T = 4.6, PB_SPEED = 0.04, PB_UNSTABLE = 1.0, PB_BUMP = 2.4, PB_PUSH = 0.35, PB_CORRECT = 1.5, PB_STALL = 3;
        public const double PB_GAP_MIN = 0.8, PB_GAP_MAX = 2.2, PB_PUSH_T = 0.15;
        public const double PB_CORRECT_OVER = 1.4;
        public const double PB_SHIFT_T = 0.15;
        public const double PRESS_RANGE = 1.6;
        /// <summary>TS PB_LEVEL[mode]: drift, jitter and push scale, runaway scale</summary>
        public static (double, double) PB_LEVEL(PressMode m) => m == PressMode.easy ? (0.5, 0.6) : m == PressMode.hard ? (1.5, 1.3) : (1.0, 1.0);
        public const double PB_BUMP_ACC = 15, PB_CRUD = 0.35, PB_BUMP_DRIFT = 2, PB_AIR = 0.3;
        public const double PB_LAND_WINDOW = 0.5;
        public const double PB_POWDER = 0.55, PB_POWDER_FAST = 0.4, PB_POWDER_STEADY = 0.4, PB_POWDER_CALM = 0.25;
        public const double PRESS_MIN_REPORT = 0.5;

        // ---- the crash slide (FEAT-288)
        public const double CRASH_MU_TUMBLE = 0.5, CRASH_MU_SLIDE = 0.3, CRASH_TUMBLE_T = 1.5, CRASH_TUMBLE_EASE = 0.5;
        /// <summary>TS CRASH_MU_SNOW: friction by snow</summary>
        public const double CRASH_MU_GROOMED = 1, CRASH_MU_POWDER = 1.4, CRASH_MU_CHOP = 1.15, CRASH_MU_ICE = 0.55, CRASH_MU_SLUSH = 1.3, CRASH_MU_ROCK = 1.5;
        public const double CRASH_DRAG = 0.01;
        public const double CRASH_LOSS = 0.25;
        public const double CRASH_UP_SPEED = 2;
        public const double CRASH_ARREST_T = 4, CRASH_ARREST = 8, CRASH_MAX = 6;
        public const double CRASH_ASSIST_MU = 0.6;
        public const double CRASH_DROP = 0.3;
        public const double CRASH_LAND_DRAG = 0.03, CRASH_ROLLOVER_SPEED = 3;
        public const double CRASH_HIT_LOSS = 0.8, CRASH_WALL_SPEED = 3;
        public const double BODY_R = 0.4;
    }

    /// <summary>FEAT-127: feel constants per discipline (TS Feel)</summary>
    public sealed class Feel
    {
        public readonly double pivot, pivotTuck, pivotFade, sidecut, psiMax, psiPowder, roll, angulation, gripFlat, gripEdge, brake, aero, aeroTuck;
        public readonly bool fakie;

        public Feel(double pivot, double pivotTuck, double pivotFade, double sidecut, double psiMax, double psiPowder, double roll, double angulation,
            double gripFlat, double gripEdge, double brake, bool fakie, double aero, double aeroTuck)
        {
            this.pivot = pivot; this.pivotTuck = pivotTuck; this.pivotFade = pivotFade; this.sidecut = sidecut; this.psiMax = psiMax;
            this.psiPowder = psiPowder; this.roll = roll; this.angulation = angulation; this.gripFlat = gripFlat; this.gripEdge = gripEdge;
            this.brake = brake; this.fakie = fakie; this.aero = aero; this.aeroTuck = aeroTuck;
        }
    }

    /// <summary>FEAT-311: one JUMP_POP row (base is `@base`: a C# keyword)</summary>
    public sealed class JumpPop
    {
        public readonly double @base, charge, squat, ollie, pitch, spin;
        public readonly bool slopeKick;

        public JumpPop(double @base, double charge, double squat, double ollie, double pitch, double spin, bool slopeKick)
        {
            this.@base = @base; this.charge = charge; this.squat = squat; this.ollie = ollie; this.pitch = pitch; this.spin = spin; this.slopeKick = slopeKick;
        }
    }
}
