using System;
using System.Collections.Generic;
using System.Diagnostics;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Snowboard rider as a point mass with a board heading. Port of game/src/sim/Rider.ts in double precision; the design
    /// notes on the edge, carve and brake models are in the TS file. The golden traces (fixtures/traces/) name the fields
    /// by their TS names, mapped to these members in the tests' TraceNames. Coordinates are pack metres: x east, y north,
    /// z up; heading 0 = north, increasing clockwise.
    /// </summary>
    public sealed class Rider
    {
        public double X, Y, Z;
        public double Vx, Vy, Vz;
        public double Heading;
        /// <summary>FEAT-139: riding switch (the other foot forward, the tail leading); snowboard only</summary>
        public bool Switch;
        /// <summary>FEAT-139: the rider's normal stance has the right foot forward</summary>
        public bool Goofy;
        public bool OnGround = true;
        public double AirTime, JumpCharge;
        /// <summary>0..1 how far into the deep squat (FEAT-111)</summary>
        public double Squat;
        /// <summary>how fast he is going down into the squat this step (1/s), negative standing up</summary>
        public double SquatRate;
        public double Speed;
        /// <summary>FEAT-127: the board's edge angle to the snow (rad), + = the heading's right-hand edge</summary>
        public double Edge;
        /// <summary>the edge as a share of EdgeFull (sound, poses, replays and ghosts)</summary>
        public double EdgeAngle { get => Edge / EdgeFull; set => Edge = value * EdgeFull; }
        /// <summary>BUG-056: the edge angle and lean the inputs are easing toward, for the rider view's body lead</summary>
        public double EdgeTarget, LeanTarget;
        /// <summary>BUG-053: radius of the turn the heading follows (m, Infinity going straight), the heading rate and the lateral acceleration</summary>
        public double TurnRadius = double.PositiveInfinity, TurnRate, CarveAcc;
        // ---- FEAT-148 hard carve
        public double HardCarve, CarveShort, Washout;
        /// <summary>raised when a hard carve washes out: -1 heelside, +1 toeside</summary>
        public event Action<double> WashedOut;
        public double CrashSide;
        /// <summary>FEAT-133: eased steer while braking, and the brake's snow-cut edge angle</summary>
        public double BrakeMod, BrakePsi;
        public double Spin;
        /// <summary>how fast he spins in the air (rad/s), as of the last step; and how his body goes ahead of the board</summary>
        public double SpinRate;
        public BodyLead BodyLead;
        /// <summary>where his balance and the stick take his weight, for the drawn body</summary>
        public BodyWeight BodyWeight;
        /// <summary>how fast his weight moves in a press or a grind (its own range, 1/s), see <see cref="BalanceWeight"/></summary>
        public double LeanRate;
        /// <summary>his weight across the board on an edge, which rolls it (<see cref="EdgeShift"/>)</summary>
        public WeightAcross WeightAcross;
        /// <summary>what makes his balance hard, and how hard it is now: 1 easy, to <see cref="BalanceTask.Most"/>, for the body and the meter</summary>
        public readonly BalanceTask Task = new BalanceTask();
        public double Difficulty => Task.Difficulty;
        /// <summary>
        /// the spin's wind-up, -1 to 1 signed as the steer that coiled it on the snow: how far the steer may spin the
        /// rider in the air
        /// </summary>
        public double SpinCharge;
        /// <summary>the air time (s) from which a spin or flip with no set-up answers in this air, chosen at the takeoff</summary>
        public double LateFrom = LateOpen;
        /// <summary>the takeoff was off a loaded nose or tail (a nollie or ollie), so W / S flip all the way round</summary>
        public bool FlipLoaded;
        /// <summary>a pop that still counts just after the takeoff</summary>
        public readonly LatePop LatePop = new LatePop();
        /// <summary>in the air off a park kicker's lip, where <see cref="Sim.AirTune.Drop"/> judges the landing</summary>
        public bool OffKicker;
        /// <summary>in the air popped off a kicker's ramp: higher than its lip sends him, so neither that nor his legs' limit judges it</summary>
        public bool PoppedKicker;
        /// <summary>FEAT-110 / FEAT-311: pitch rotation in the air, its rate, and the tuck</summary>
        public double Flip, FlipRate, TuckDir, TuckT, TuckRate;
        /// <summary>FEAT-112: the board's lean, eased: -1 nose up .. +1 tail up</summary>
        public double Lean;
        // ---- FEAT-140 press balance
        public PressMode PressMode = PressMode.On;
        public bool Pressing;
        public double PressBalance, PressDir, PressT, PressDist;
        /// <summary>raised when a press held long enough to report ends</summary>
        public event Action<PressEnded> PressEnded;
        /// <summary>the trick the press started from; a string because trick names are built from spin and flip counts, an open set</summary>
        public string PressFrom = "";
        /// <summary>
        /// the held press is an ollie or nollie loaded on a held jump (<see cref="JumpHold"/>): its lean holds while jump
        /// is held, its balance at the release scales the pop, and its end is never reported as a press
        /// </summary>
        public bool Loading;
        /// <summary>the key that picked a load's end has been let go, so W / S (the stick's fore-aft) now balance it</summary>
        public bool LoadArmed;
        /// <summary>
        /// the held jump will not pop: a press button cancelled it into a press, or its load caught; cleared when jump
        /// is let go
        /// </summary>
        public bool JumpCancelled;
        /// <summary>how long a flat jump charge has sat full while held (s): past the tune's Hold it bleeds</summary>
        public double JumpFullT;
        /// <summary>the press button's sign on the last step, to see one pressed</summary>
        public int PressButtonWas;
        /// <summary>the `-jumpHold` knobs; null rides the jump mode's</summary>
        public JumpHoldTune HoldKnobs;
        public JumpHoldTune HoldTune => HoldKnobs ?? JumpHoldTune.For(JumpMode);
        /// <summary>the `-airTrick` knobs; null rides the jump mode's</summary>
        public AirTune AirKnobs;
        public AirTune AirTune => AirKnobs ?? AirTune.For(JumpMode);
        /// <summary>the `-landing` knobs; null rides the jump mode's</summary>
        public LandTune LandKnobs;
        public LandTune LandTune => LandKnobs ?? LandTune.For(JumpMode);
        /// <summary>in the air with his legs bent for the landing, and for how much of the last <see cref="Sim.LandTune.Window"/> (s)</summary>
        public bool Soaking { get; private set; }
        double _soakT;
        /// <summary>how much of a landing now his legs would take, 0 straight .. 1</summary>
        public double Absorb => Math.Min(1, _soakT / LandTune.Window);
        /// <summary>how deep the last landing's soak sank him, 0..1: only a hard one that he soaked. For what is drawn</summary>
        public double LandingSoak;
        /// <summary>the `-grind` knobs; null rides the jump mode's, and Press balance Off always the plain grind</summary>
        public GrindTune GrindKnobs;
        public GrindTune GrindTune => PressMode == PressMode.Off ? GrindTune.Off(JumpMode) : GrindKnobs ?? GrindTune.For(JumpMode);
        /// <summary>the spin on the snow's feel numbers (`-spin`)</summary>
        public SpinTune SpinTune = SpinTune.Real;
        public SpinBite SpinBite;
        /// <summary>BUG-054: skating with the back foot out of its binding, seconds into the phase, and the stroke phase</summary>
        public SkateState Skate = SkateState.None;
        public double SkateT, SkatePhase;
        /// <summary>skating on his own: the feel numbers, off until the ride sets them, and what he makes of the ground ahead</summary>
        public SkateTune SkateTune = SkateTune.Off;
        public readonly SkateSense SkateSense = new SkateSense();
        /// <summary>pumping the snow's shape for speed: how strong, off until the ride sets it, and his legs as he does it</summary>
        public PumpTune PumpTune = PumpTune.Unset;
        public PumpLegs Legs;
        internal readonly BodyShape Under = new BodyShape();
        /// <summary>raised as the boot plants for a skate stroke</summary>
        public event Action SkateStroked;
        /// <summary>raised with the trick's name on a landing that is not a crash; a string, not an enum, because names are built from spin and flip counts</summary>
        public event Action<string> TrickLanded;
        /// <summary>raised as each turn ends, when the edge crosses to the other side</summary>
        public event Action<TurnEnded> TurnEnded;
        /// <summary>raised on every touchdown from the air, a slam included (before its Fell)</summary>
        public event Action<Landing> Landed;
        /// <summary>raised as a grind on a park rail or box ends</summary>
        public event Action<GrindEnded> GrindEnded;
        /// <summary>raised as a crash starts</summary>
        public event Action<FallReason> Fell;
        /// <summary>seconds remaining of a crash's minimum time; FEAT-288: held just above 0 while the body still slides</summary>
        public double Crashed, CrashT, CrashMu = 0.3;
        public bool CrashAir;
        public double CrashFall;
        public readonly SurfaceInfo Surface = new SurfaceInfo();
        public readonly SnowState Snow = new SnowState();
        /// <summary>something laid on the snow that rides differently (a time trial ghost's path), or null for none</summary>
        public ISnowPatch SnowPatch;
        public readonly SnowWorld SnowWorld = new SnowWorld();
        public double Chop, NoseSink;
        public readonly double[] Normal = { 0, 0, 1 };
        public double SlopeDeg, Skid;
        /// <summary>board yaw: the heading, swung across the travel direction while braking</summary>
        public double BoardYaw;
        public double BrakeAmt;
        /// <summary>brake stance: -1 heelside, +1 toeside, 0 not braking</summary>
        public double BrakeSide;
        public double BrakeAcc, Scrape, Slip;
        /// <summary>what L2 and R2 do on the snow in Realistic (<see cref="Swing"/>); it may change mid-ride</summary>
        public SnowTriggers SnowTriggers;
        public readonly SwingState Triggers = new SwingState();
        // ---- on foot (FEAT-067)
        public bool IsOnFoot;
        public StrapState StrapState = StrapState.None;
        public double StrapT;
        public bool Sprinting;
        public double Exertion, Sink, SlideVx, SlideVy, Mantle;
        public bool Crawling;
        public double WalkSlopeDeg, SlipT, LateralG, LandingShock;
        /// <summary>last collision this step: "ramp" | "graze" | "wall" | "catch" | "" (cleared each frame by the caller)</summary>
        public string LastHit = "";
        public bool RockOn;
        public double HitSpeed;
        public bool Boost;
        public double Distance, MaxSpeed;
        public Discipline Discipline = Discipline.Board;
        /// <summary>FEAT-134: 1 realistic, 0.5 assisted, 0 off</summary>
        public double FallLine = 1;
        public JumpMode JumpMode = JumpMode.Real;
        /// <summary>The baked tree lines the line assist follows (the ground's, set by the ride); null: none</summary>
        public TreeLines Lines;
        /// <summary>The line assist's knobs; Off by default, so a rider nobody sets rides unassisted</summary>
        public LineAssistTune LineAssist = LineAssistTune.Off;
        /// <summary>the park's rails and boxes the board can grind (set by the ride); null: none, and the grind never runs</summary>
        public IReadOnlyList<JibShape> Jibs;
        /// <summary>the grind in progress, if any (<see cref="Grind"/>)</summary>
        public readonly GrindState Rail = new GrindState();
        public bool Grinding => Rail.Jib != null;
        /// <summary>the halfpipes the ride has (set by the ride); null: none, and <see cref="PipeRide"/> never runs</summary>
        public IReadOnlyList<PipeShape> Pipes;
        /// <summary>the pipe being ridden, if any</summary>
        public readonly PipeState Pipe = new PipeState();
        public bool InPipe => Pipe.Shape != null;
        public double CatchRisk;
        /// <summary>the edge that would catch, or did: the one that leads as he slides (+1 the board's right, -1 its left)</summary>
        public double CatchSide;
        /// <summary>
        /// the share of the edge's hold in use, signed as <see cref="Edge"/>: the force it gives now over the most this snow gives
        /// a fully set edge, and swung across, over the hardest brake. Written on the snow only, for the HUD
        /// </summary>
        public double GripUsed;
        /// <summary>the speed (m/s) under which deep snow takes the nose down (<see cref="NoseSink"/>)</summary>
        public double SinkSpeed = Tuning.SinkSpeed;
        /// <summary>
        /// Raised after every 1/120 s step, for samples evenly spaced at any frame rate (StepSampler). An event, so the
        /// time trial's ghost, Outrun's crumbs and a replay recorder each add and remove their own handler.
        /// </summary>
        public event Action OnStep;
        /// <summary>raised with the coarse-terrain warning (TS console.warn)</summary>
        public event Action<string> Warned;
        public readonly Rng Rng = new Rng(1);
        public int Steps, CoarseSteps;
        // ---- internal: state the rider modules keep between steps (public only as in TS)
        public readonly IGround Pack;
        public readonly ICollider Collider;
        public double SquatUp = 9, HardDrive, ChopT, TravelYaw, BrakeGamma = StopGamma;
        public string LandTrick = "";
        public double LandStep = -1e9, PressLock;
        /// <summary>
        /// the last balance that tipped all the way: the step (<see cref="LostAgo"/>), a rail's side or a press's end (its sign), what
        /// it cost, and
        /// whether it was a rail's. For what is shown; nothing in the sim reads it
        /// </summary>
        double _lostStep = -1e9;
        public double LostEnd { get; private set; }
        public TipEnd LostTo { get; private set; }
        public bool LostOnRail { get; private set; }
        /// <summary>how long ago that was (s)</summary>
        public double LostAgo => (Steps - _lostStep) * Tuning.Step;
        internal void LoseBalance(bool rail, double end, TipEnd to)
        {
            _lostStep = Steps; LostOnRail = rail; LostEnd = Math.Sign(end); LostTo = to;
        }
        /// <summary>none lost (a reset, a rewind)</summary>
        public void ForgetLost() => _lostStep = -1e9;
        /// <summary>the step a landing's settle ends at (<see cref="EdgeModel.Settling"/>)</summary>
        internal double SettleTo;
        public double PbDrift = 1, PbPushT, PbPushLeft, PbPushV, PbNoise, PbNoiseTo, PbNoiseT, PbBump, PbVz, PbCorr;
        public double WalkVx, WalkVy;
        public bool HopHeld;
        public readonly double[] MantleFrom = new double[3], MantleTo = new double[3];
        public double StepT;
        // ---- private to Rider
        double _accum;
        bool _crashing;
        readonly double[] _lineTmp = new double[1];
        readonly double[] _maskTmp = new double[4], _exposureTmp = new double[2], _coverTmp = new double[2];
        readonly IStandGround _stand;
        readonly IBuiltGround _built;
        readonly ISoftBumpGround _soft;
        readonly double[] _prev = new double[5];
        readonly double[] _end = { double.NaN, double.NaN, double.NaN, double.NaN };
        readonly double[] _stash = new double[5];
        double _alpha = 1;
        bool _posed;
        double _lastWarn = double.NegativeInfinity;
        readonly TurnTracker _turn = new TurnTracker();
        static readonly Stopwatch _clock = Stopwatch.StartNew();

        public Rider(IGround pack, ICollider collider)
        {
            Pack = pack;
            Collider = collider;
            _stand = pack as IStandGround;
            _built = pack as IBuiltGround;
            _soft = pack as ISoftBumpGround;
        }

        /// <summary>the shapes built into the snow under the ride (a park's), or null</summary>
        public TerrainEdits Built => _built?.Built;

        // the rider modules raise the events through these: only the declaring class can invoke an event
        internal void RaiseWashedOut(double side) => WashedOut?.Invoke(side);
        internal void RaisePressEnded(PressEnded press) => PressEnded?.Invoke(press);
        internal void RaiseSkateStroked() => SkateStroked?.Invoke();
        internal void RaiseTrickLanded(string name) => TrickLanded?.Invoke(name);
        internal void RaiseTurnEnded(TurnEnded turn) => TurnEnded?.Invoke(turn);
        internal void RaiseLanded(Landing landing) => Landed?.Invoke(landing);
        internal void RaiseFell(FallReason why) => Fell?.Invoke(why);
        internal void RaiseGrindEnded(GrindEnded grind) => GrindEnded?.Invoke(grind);

        /// <summary>off any jib and out of any pipe at once, unreported (a reset, a teleport, a rewind, a crash)</summary>
        public void DropGrind() { Rail.Clear(); Pipe.Clear(); }
        internal void TrackTurn(double dt, double speed, bool skidding) => _turn.Step(this, dt, speed, skidding);

        /// <summary>FEAT-288: crash, down for at least `minTime` s, the speed cut once by `loss`</summary>
        public void Crash(double minTime, double loss = CrashLoss, FallReason why = FallReason.Crash)
            => Sim.Crash.StartCrash(this, minTime, loss, why);

        /// <summary>FEAT-139: which side of the heading the toe edge is on: +1 the right, -1 the left</summary>
        public double ToeSign => Discipline == Discipline.Board && Switch != Goofy ? -1 : 1;

        /// <summary>FEAT-139: turn the steering axis round to the direction of travel and toggle the stance</summary>
        public void TurnRound()
        {
            Heading += Math.PI; BoardYaw += Math.PI;
            Edge = -Edge; EdgeTarget = -EdgeTarget;
            WeightAcross.At = -WeightAcross.At; WeightAcross.Rate = -WeightAcross.Rate; WeightAcross.Ask = -WeightAcross.Ask;
            LateralG = -LateralG; Lean = -Lean; CrashSide = -CrashSide;
            PressBalance = -PressBalance; PressDir = -PressDir; PbDrift = -PbDrift; PressLock = -PressLock;
            _turn.TurnRound();
            // his weight stays over the end it was over, now the other one
            if (JumpMode == JumpMode.Real) { PbCorr = -PbCorr; LeanRate = -LeanRate; }
            if (Discipline == Discipline.Board) Switch = !Switch;
        }

        /// <summary>The jump charge is gone (popped, spent, off the board, rewound), its full-hold clock and any late pop with it.</summary>
        public void SpendJump() { JumpCharge = 0; JumpFullT = 0; LatePop.Left = 0; }

        /// <summary>
        /// Into the air: its clock and turns start over, `lateFrom` and `loaded` say what a trick with no set-up is worth in it
        /// (<see cref="LateFrom"/>, <see cref="FlipLoaded"/>).
        /// </summary>
        public void LeaveSnow(double lateFrom, bool loaded = false)
        {
            OnGround = false; AirTime = 0; Spin = 0; SpinRate = 0; Flip = 0; FlipRate = 0; TuckDir = 0;
            LateFrom = lateFrom; FlipLoaded = loaded; LatePop.Left = 0; OffKicker = PoppedKicker = false; _soakT = 0;
        }

        /// <summary>No late pop any more: the held jump goes if the lip had spent it.</summary>
        public void EndLatePop()
        {
            if (LatePop.Left > 0 && LatePop.Spent) SpendJump();
            LatePop.Left = 0;
        }

        public void Reset(double x, double y, double heading, double seed = 1)
        {
            X = x; Y = y; Z = Pack.groundHeight(x, y) + 0.5;
            Vx = Vy = Vz = 0;
            Heading = heading; Switch = false; OnGround = true; AirTime = 0; SpendJump();
            Loading = false; LoadArmed = false; JumpCancelled = false; PressButtonWas = 0;
            LateFrom = LateOpen; FlipLoaded = false; OffKicker = PoppedKicker = false;
            Crashed = 0; CrashT = 0; CrashAir = false; _crashing = false; CrashFall = 0; Spin = 0; SpinCharge = 0; Skid = 0; Distance = 0; MaxSpeed = 0;
            Edge = 0; EdgeTarget = 0; LeanTarget = 0; Lean = 0; Pressing = false; PressBalance = 0; PressDir = 0; PressLock = 0; TurnRadius = double.PositiveInfinity; TurnRate = 0; CarveAcc = 0; LateralG = 0; LandingShock = 0; LandingSoak = 0; _soakT = 0; Soaking = false;
            HardCarve = 0; HardDrive = 0; CarveShort = 0; Washout = 0; CrashSide = 0; CatchRisk = CatchSide = GripUsed = 0; SettleTo = 0;
            _accum = 0; _alpha = 1; Rail.Slowed = 0; Steps = 0; CoarseSteps = 0; ForgetLost();
            IsOnFoot = false; StrapState = StrapState.None; StrapT = 0; Mantle = 0; StepT = 0;
            Sprinting = false; Crawling = false; SlipT = 0; Exertion = 0; SlideVx = SlideVy = WalkVx = WalkVy = 0;
            Chop = 0; NoseSink = 0; ChopT = 0;
            _turn.Drop();
            DropGrind();
            BodyWeight = default;
            Legs = default;
            LeanRate = 0;
            Task.Clear();
            Triggers.Clear();
            EndSkate();
            Rng.seed(seed);
            SquareBoard();
            SnapPose();
        }

        /// <summary>0 = strapped in and riding, 1 = on foot carrying the board; in between during the transitions</summary>
        public double FootU
        {
            get
            {
                if (StrapState == StrapState.Off) return Math.Min(1, StrapT / UnstrapTime);
                if (StrapState == StrapState.On) return Math.Max(0, 1 - StrapT / StrapTime);
                return IsOnFoot ? 1 : 0;
            }
        }
        /// <summary>off the board or getting on or off it</summary>
        public bool Unstrapped => IsOnFoot || StrapState != StrapState.None;
        public bool CanUnstrap => !IsOnFoot && StrapState == StrapState.None && OnGround && Crashed <= 0 && Speed < UnstrapSpeed;
        public bool CanStrapIn => IsOnFoot && StrapState == StrapState.None && OnGround && Speed < StrapSpeed;

        /// <summary>The board key: unstrap or strap in. Returns "" when it started, else why not ("fast", "moving", "air", "busy").</summary>
        public string ToggleBoard()
        {
            if (StrapState != StrapState.None || Grinding) return "busy";
            if (!OnGround) return "air";
            if (!IsOnFoot)
            {
                if (!CanUnstrap) return "fast";
                StrapState = StrapState.Off; StrapT = 0;
                EndSkate();
                if (ToeSign < 0) Heading += Math.PI;
                Switch = false;
                return "";
            }
            if (!CanStrapIn) return "moving";
            StrapState = StrapState.On; StrapT = 0;
            Vx = Vy = WalkVx = WalkVy = SlideVx = SlideVy = 0;
            return "";
        }

        public bool Skating => Skate == SkateState.On;
        /// <summary>the foot is out and waits off the snow between two pushes</summary>
        public bool SkateGliding => Skater.Waiting(this);
        public bool OneFooted => Skate != SkateState.None && Discipline == Discipline.Board;
        /// <summary>BUG-054: how far the back foot is out, 0 strapped in .. 1 on the snow skating</summary>
        public double SkateFoot
        {
            get
            {
                if (Discipline != Discipline.Board) return 0;
                if (Skate == SkateState.Unclip) return Math.Min(1, SkateT / SkateTune.Unclip);
                if (Skate == SkateState.Clip) return Math.Max(0, 1 - SkateT / SkateTune.Clip);
                return Skate == SkateState.On ? 1 : 0;
            }
        }
        public void EndSkate() { Skater.Done(this); SkateSense.Clear(); }

        /// <summary>Back on the board at once (boarding a lift on foot, or skating onto it: BUG-054).</summary>
        public void StrapInNow()
        {
            EndSkate();
            if (!Unstrapped) return;
            IsOnFoot = false; StrapState = StrapState.None; StrapT = 0;
            WalkVx = WalkVy = SlideVx = SlideVy = 0;
            SquareBoard();
        }

        /// <summary>End any brake swing: the board lines up with the heading again.</summary>
        public void SquareBoard()
        {
            BoardYaw = TravelYaw = Heading;
            WeightAcross = default;
            Triggers.Square();
            BrakeAmt = 0; BrakeSide = 0; BrakeAcc = 0; BrakePsi = 0; BrakeMod = 0; Scrape = 0; Slip = 0; RockOn = false;
        }

        /// <summary>
        /// Advance the sim by real time dt in fixed 1/120 s steps. Catch-up is capped at 0.1 s per call (12 steps), so a
        /// long hitch drops time instead of fast-forwarding the run.
        /// </summary>
        public void Update(double dt, Input input)
        {
            // moved from outside since the last step (lift, reset, teleport): nothing to interpolate from
            if (X != _end[0] || Y != _end[1] || Z != _end[2] || Heading != _end[3]) { SquareBoard(); SnapPose(); _turn.Drop(); DropGrind(); }
            _accum += Math.Min(dt, 0.1);
            Pack.physicsSampling = true;
            try { RunSteps(input); } finally { Pack.physicsSampling = false; }
            _end[0] = X; _end[1] = Y; _end[2] = Z; _end[3] = Heading;
            _alpha = _accum / Step;
        }

        void RunSteps(Input raw)
        {
            while (_accum >= Step)
            {
                Skater.Look(this, raw, Step);
                var input = Swing.Read(this, raw, _riding, Step);
                // BUG-054: one-footed the riding inputs are off: a weak steer and the skate key only
                if (OneFooted) input = Skater.OneFooted(this, raw, _skateIn);
                _prev[0] = X; _prev[1] = Y; _prev[2] = Z; _prev[3] = Heading; _prev[4] = BoardYaw;
                int fb = Pack.coarseFallbacks;
                EaseSquat(Step, input.Squat && OnGround && !IsOnFoot);
                Soaking = !OnGround && input.Squat;
                _soakT = OnGround ? 0 : Math.Max(0, Math.Min(LandTune.Window, _soakT + (Soaking ? Step : -Step)));
                JumpHold.Step(this, input);
                // FEAT-140: a lost press keeps the board flat until the press key is let go
                double want = JumpHold.LeanWanted(this, input);
                if (PressLock != 0 && Geom2D.Sign(want) != PressLock) PressLock = 0;
                // jump held in the air leaves W / S to the flips, but a load rides its lean through a short hop
                LeanTarget = (OnGround || !input.JumpHeld || Loading) && PressLock == 0 ? want : 0;
                Lean = Butter.Weigh(this, Step);
                Task.Step(this, Step, input);
                Press.PressStep(this, Step, input);
                StepOnce(Step, input);
                Grind.EaseSlow(Rail, Step);
                Legs.EndStep(Step);
                BodyLead = BodyLead.Of(this, OnGround ? 0 : SpinRate);
                BodyWeight = BodyWeight.Of(this);
                Steps++;
                if (Pack.coarseFallbacks != fb) OnCoarse();
                _accum -= Step;
                raw.JumpReleased = false; // consume the release edge
                OnStep?.Invoke();
            }
        }

        readonly Input _skateIn = new Input(), _riding = new Input();

        /// <summary>FEAT-111: blend into or out of the squat, and time how long ago a deep squat was released</summary>
        void EaseSquat(double dt, bool held)
        {
            double was = Squat;
            Squat = held ? Math.Min(1, was + dt / SquatIn) : Math.Max(0, was - dt / SquatIn);
            SquatRate = (Squat - was) / dt;
            if (!held && was >= 0.6 && SquatUp > 1) SquatUp = 0;
            else SquatUp += dt;
        }

        void SnapPose()
        {
            _prev[0] = _end[0] = X; _prev[1] = _end[1] = Y;
            _prev[2] = _end[2] = Z; _prev[3] = _end[3] = Heading; _prev[4] = BoardYaw;
        }

        void OnCoarse()
        {
            CoarseSteps++;
            double now = _clock.Elapsed.TotalMilliseconds;
            if (now - _lastWarn < 2000) return;
            _lastWarn = now;
            Warned?.Invoke($"physics: 1 m terrain not loaded at {X:F0}, {Y:F0}; riding on a coarser set ({CoarseSteps}/{Steps} steps so far)");
        }

        /// <summary>
        /// Swap in the pose interpolated between the last two physics steps for drawing (call RestoreSimPose after).
        /// Big heading jumps (fakie flip, landing snap) are not blended.
        /// </summary>
        public void ApplyRenderPose()
        {
            if (_posed) return;
            _posed = true;
            double[] s = _stash, p = _prev;
            double a = _alpha;
            s[0] = X; s[1] = Y; s[2] = Z; s[3] = Heading; s[4] = BoardYaw;
            if (X != _end[0] || Y != _end[1] || Z != _end[2] || Heading != _end[3]) return; // moved outside the sim
            X = p[0] + (s[0] - p[0]) * a; Y = p[1] + (s[1] - p[1]) * a; Z = p[2] + (s[2] - p[2]) * a;
            double dh = s[3] - p[3];
            if (Math.Abs(dh) < 1) Heading = p[3] + dh * a;
            double db = s[4] - p[4];
            if (Math.Abs(db) < 1) BoardYaw = p[4] + db * a;
        }

        public void RestoreSimPose()
        {
            if (!_posed) return;
            _posed = false;
            var s = _stash;
            X = s[0]; Y = s[1]; Z = s[2]; Heading = s[3]; BoardYaw = s[4];
        }

        void StepOnce(double dt, Input input)
        {
            var n = Collision.GroundNormalAt(this, X, Y, Z, Normal); // BUG-141: a rock's dome too
            double ground = Collision.GroundAt(this, X, Y, Z);
            SlopeDeg = Math.Acos(Math.Min(1, n[2])) * 57.2958;
            var m = Pack.maskSample(X, Y, _maskTmp);
            if (m != null)
            {
                // BUG-043: rock and scree as the terrain shader draws them (crisp patches), not the soft mask
                // BUG-035: with the steep-face, ridge and talus rock the terrain adds to the mask
                var ex = Pack.exposureAt(X, Y, _exposureTmp);
                var cov = RockCover.rockCover(ex[0], ex[1], X, Z, -Y, n[2], _coverTmp);
                Surface.Rock = cov[0]; Surface.Scree = cov[1]; Surface.Groomed = m[2] * (1 - ex[0]); Surface.Canopy = m[3];
            }
            Surface.Stand = _stand != null ? _stand.StandAt(X, Y) : 0;
            var rb = OnGround ? Collision.RockBumpAt(this, X, Y) : null;
            if (rb != null && rb.B > Tuning.RockOn) Surface.Rock = 1;
            var lt = _lineTmp; lt[0] = 0;
            double mogA = Pack.mogulAmp(X, Y, false, lt);
            Surface.Moguls = mogA * Moguls.lineEase(Math.Tan(SlopeDeg / 57.2958), lt[0]);
            Surface.Soft = _soft != null ? _soft.SoftBumps(X, Y) : 0;
            Surface.Shrub = Collider != null ? Collider.brushAt(X, Y, Z, 0.35) : 0; // FEAT-159
            Surface.Worn = Pack.wornAt(X, Y); // FEAT-333
            SnowConditions.snowAt(Surface, n, Z, SnowWorld, Snow); // FEAT-053
            SnowPatch?.Apply(X, Y, Snow, Surface);
            Chop *= Math.Exp(-dt * 6);
            if (Crashed > 0 || Unstrapped) { _turn.Drop(); PipeRide.Leave(this); }
            if (StrapState != StrapState.None) { OnFoot.StrapStep(this, dt, ground); return; }
            if (IsOnFoot) { OnFoot.WalkStep(this, dt, input, n, ground); return; }
            if (Crashed > 0)
            {
                EndSkate();
                DropGrind();
                // FEAT-288: slide and tumble down the hill; a crash set straight on `crashed` starts its clock here
                if (!_crashing) { CrashT = 0; CrashAir = false; _crashing = true; }
                Sim.Crash.CrashStep(this, dt, n);
                return;
            }
            _crashing = false;
            if (Grinding) { Grind.Step(this, dt, input); return; }
            Skater.Step(this, dt, input);
            PipeDrop.Step(this, dt, input);
            if (!OnGround)
            {
                if (Pipe.Air != null) PipeAir.Step(this, dt, input); else Jumps.AirStep(this, dt, input);
                return;
            }
            if (InPipe || PipeRide.Catch(this)) { PipeRide.Step(this, dt, input); return; }
            Ride.RideStep(this, dt, input, n, ground);
        }

        /// <summary>On foot and sliding down the snow (a slip): the boots skid instead of stepping.</summary>
        public bool Slipping => IsOnFoot && OnGround && (SlipT > 0 || SlideSpeed > 0.6);
        /// <summary>Sliding speed (m/s) when slipping down a slope too steep to climb.</summary>
        public double SlideSpeed => Geom2D.Length(SlideVx, SlideVy);

        /// <summary>BUG-056: where the edge will be `lead` seconds from now if the steer holds (visual only)</summary>
        public double PredictEdge(double lead) => EdgeModel.EdgeIn(this, lead);
        /// <summary>BUG-056: the inclination that balances the edge `lead` seconds from now (visual only)</summary>
        public double PredictIncline(double lead) => EdgeModel.InclineIn(this, lead);
        /// <summary>BUG-056: where the press lean will be `lead` seconds from now if the input holds (visual only)</summary>
        public double PredictLean(double lead) => EdgeModel.LeanIn(this, lead);
    }
}
