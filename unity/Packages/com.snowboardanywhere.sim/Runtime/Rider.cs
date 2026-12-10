using System;
using System.Diagnostics;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Snowboard rider as a point mass with a board heading (sim/Rider.ts, translated line for line in double precision;
    /// the design notes on the edge, carve and brake models are in the TS file). Members keep their TS names, so the
    /// golden traces (fixtures/traces/) map onto the fields by name. Coordinates are pack metres: x east, y north, z up;
    /// heading 0 = north, increasing clockwise.
    /// </summary>
    public sealed class Rider
    {
        public double x, y, z;
        public double vx, vy, vz;
        public double heading;
        /// <summary>FEAT-139: riding switch (the other foot forward, the tail leading); snowboard only</summary>
        public bool @switch;
        /// <summary>FEAT-139: the rider's normal stance has the right foot forward</summary>
        public bool goofy;
        public bool onGround = true;
        public double airTime, jumpCharge;
        /// <summary>0..1 how far into the deep squat (FEAT-111)</summary>
        public double squat;
        public double speed;
        /// <summary>FEAT-127: the board's edge angle to the snow (rad), + = the heading's right-hand edge</summary>
        public double edge;
        /// <summary>the edge as a share of EDGE_FULL (sound, poses, replays and ghosts)</summary>
        public double edgeAngle { get => edge / EDGE_FULL; set => edge = value * EDGE_FULL; }
        /// <summary>BUG-056: the edge angle and lean the inputs are easing toward, for the rider view's body lead</summary>
        public double edgeTarget, leanTarget;
        /// <summary>BUG-053: radius of the turn the heading follows (m, Infinity going straight), the heading rate and the lateral acceleration</summary>
        public double turnRadius = double.PositiveInfinity, turnRate, carveAcc;
        // ---- FEAT-148 hard carve
        public double hardCarve, carveShort, washout;
        /// <summary>called when a hard carve washes out: -1 heelside, +1 toeside</summary>
        public Action<double> onWashout;
        public double crashSide;
        /// <summary>FEAT-133: eased steer while braking, and the brake's snow-cut edge angle</summary>
        public double brakeMod, brakePsi;
        public double spin;
        /// <summary>FEAT-110 / FEAT-311: pitch rotation in the air, its rate, and the tuck</summary>
        public double flip, flipRate, tuckDir, tuckT, tuckRate;
        /// <summary>FEAT-112: the board's lean, eased: -1 nose up .. +1 tail up</summary>
        public double lean;
        // ---- FEAT-140 press balance
        public PressMode pressMode = PressMode.on;
        public bool pressing;
        public double pressBalance, pressDir, pressT, pressDist;
        /// <summary>called when a press ends (how, which end, s, m, riding switch, landed from)</summary>
        public Action<PressEnd, double, double, double, bool, string> onPress;
        public string pressFrom = "";
        /// <summary>BUG-054: skating with the back foot out of its binding, seconds into the phase, and the stroke phase</summary>
        public SkateState skate = SkateState.none;
        public double skateT, skatePhase;
        public Action onSkateStroke;
        public Action<string> onTrick;
        /// <summary>seconds remaining of a crash's minimum time; FEAT-288: held just above 0 while the body still slides</summary>
        public double crashed, crashT, crashMu = 0.3;
        public bool crashAir;
        public double crashFall;
        public readonly SurfaceInfo surface = new SurfaceInfo();
        public readonly SnowState snow = new SnowState();
        public readonly SnowWorld snowWorld = new SnowWorld();
        public double chop, noseSink;
        public readonly double[] normal = { 0, 0, 1 };
        public double slopeDeg, skid;
        /// <summary>board yaw: the heading, swung across the travel direction while braking</summary>
        public double boardYaw;
        public double brakeAmt;
        /// <summary>brake stance: -1 heelside, +1 toeside, 0 not braking</summary>
        public double brakeSide;
        public double brakeAcc, scrape, slip;
        // ---- on foot (FEAT-067)
        public bool onFoot;
        public StrapState strapState = StrapState.none;
        public double strapT, stamina = STAMINA;
        public bool tired, sprinting;
        public double exertion, sink, slideVx, slideVy, mantle;
        public bool crawling;
        public double walkSlopeDeg, slipT, lateralG, landingShock;
        /// <summary>last collision this step: "ramp" | "graze" | "wall" | "catch" | "" (cleared each frame by the caller)</summary>
        public string lastHit = "";
        public bool rockOn;
        public double hitSpeed;
        public bool boost;
        public double distance, maxSpeed;
        public Discipline discipline = Discipline.board;
        /// <summary>FEAT-134: 1 realistic, 0.5 assisted, 0 off</summary>
        public double fallLine = 1;
        public JumpMode jumpMode = JumpMode.real;
        public double catchRisk;
        /// <summary>FEAT-398: called after every 1/120 s step</summary>
        public Action onStep;
        /// <summary>called with the coarse-terrain warning (TS console.warn)</summary>
        public Action<string> onWarn;
        public readonly Rng rng = new Rng(1);
        public int steps, coarseSteps;
        // ---- internal: state the rider modules keep between steps (public only as in TS)
        public readonly IGround pack;
        public readonly ICollider collider;
        public double squatUp = 9, hardDrive, chopT, travelYaw, brakeGamma = STOP_GAMMA;
        public string landTrick = "";
        public double landStep = -1e9, pressLock;
        public double pbDrift = 1, pbPushT, pbPushLeft, pbPushV, pbNoise, pbNoiseTo, pbNoiseT, pbBump, pbVz, pbCorr;
        public double walkVx, walkVy;
        public bool hopHeld;
        public readonly double[] mantleFrom = new double[3], mantleTo = new double[3];
        public double stepT;
        // ---- private to Rider
        double accum;
        bool crashing;
        readonly double[] lineTmp = new double[1];
        readonly double[] maskTmp = new double[4], exposureTmp = new double[2], coverTmp = new double[2];
        readonly double[] prev = new double[5];
        readonly double[] end = { double.NaN, double.NaN, double.NaN, double.NaN };
        readonly double[] stash = new double[5];
        double alpha = 1;
        bool posed;
        double lastWarn = double.NegativeInfinity;
        static readonly Stopwatch clock = Stopwatch.StartNew();

        public Rider(IGround pack, ICollider collider)
        {
            this.pack = pack;
            this.collider = collider;
        }

        /// <summary>FEAT-288: crash, down for at least `minTime` s, the speed cut once by `loss`</summary>
        public void crash(double minTime, double loss = CRASH_LOSS) => Crash.startCrash(this, minTime, loss);

        /// <summary>FEAT-139: which side of the heading the toe edge is on: +1 the right, -1 the left</summary>
        public double toeSign => discipline == Discipline.board && @switch != goofy ? -1 : 1;

        /// <summary>FEAT-139: turn the steering axis round to the direction of travel and toggle the stance</summary>
        public void turnRound()
        {
            heading += Math.PI; boardYaw += Math.PI;
            edge = -edge; edgeTarget = -edgeTarget;
            lateralG = -lateralG; lean = -lean; crashSide = -crashSide;
            pressBalance = -pressBalance; pressDir = -pressDir; pbDrift = -pbDrift; pressLock = -pressLock;
            if (discipline == Discipline.board) @switch = !@switch;
        }

        public void reset(double x, double y, double heading, double seed = 1)
        {
            this.x = x; this.y = y; z = pack.groundHeight(x, y) + 0.5;
            vx = vy = vz = 0;
            this.heading = heading; @switch = false; onGround = true; airTime = 0; jumpCharge = 0;
            crashed = 0; crashT = 0; crashAir = false; crashing = false; crashFall = 0; spin = 0; skid = 0; distance = 0; maxSpeed = 0;
            edge = 0; edgeTarget = 0; leanTarget = 0; lean = 0; pressing = false; pressBalance = 0; pressDir = 0; pressLock = 0; turnRadius = double.PositiveInfinity; turnRate = 0; carveAcc = 0; lateralG = 0; landingShock = 0;
            hardCarve = 0; hardDrive = 0; carveShort = 0; washout = 0; crashSide = 0; catchRisk = 0;
            accum = 0; alpha = 1; steps = 0; coarseSteps = 0;
            onFoot = false; strapState = StrapState.none; strapT = 0; stamina = STAMINA; tired = false; mantle = 0; stepT = 0;
            sprinting = false; crawling = false; slipT = 0; exertion = 0; slideVx = slideVy = walkVx = walkVy = 0;
            chop = 0; noseSink = 0; chopT = 0;
            endSkate();
            rng.seed(seed);
            squareBoard();
            snapPose();
        }

        /// <summary>0 = strapped in and riding, 1 = on foot carrying the board; in between during the transitions</summary>
        public double footU
        {
            get
            {
                if (strapState == StrapState.off) return Math.Min(1, strapT / UNSTRAP_TIME);
                if (strapState == StrapState.on) return Math.Max(0, 1 - strapT / STRAP_TIME);
                return onFoot ? 1 : 0;
            }
        }
        /// <summary>off the board or getting on or off it</summary>
        public bool unstrapped => onFoot || strapState != StrapState.none;
        public bool canUnstrap => !onFoot && strapState == StrapState.none && onGround && crashed <= 0 && speed < UNSTRAP_SPEED;
        public bool canStrapIn => onFoot && strapState == StrapState.none && onGround && speed < STRAP_SPEED;

        /// <summary>The board key: unstrap or strap in. Returns "" when it started, else why not ("fast", "moving", "air", "busy").</summary>
        public string toggleBoard()
        {
            if (strapState != StrapState.none) return "busy";
            if (!onGround) return "air";
            if (!onFoot)
            {
                if (!canUnstrap) return "fast";
                strapState = StrapState.off; strapT = 0;
                endSkate();
                if (toeSign < 0) heading += Math.PI;
                @switch = false;
                return "";
            }
            if (!canStrapIn) return "moving";
            strapState = StrapState.on; strapT = 0;
            vx = vy = walkVx = walkVy = slideVx = slideVy = 0;
            return "";
        }

        public bool skating => skate == SkateState.on;
        public bool oneFooted => skate != SkateState.none && discipline == Discipline.board;
        /// <summary>BUG-054: how far the back foot is out, 0 strapped in .. 1 on the snow skating</summary>
        public double skateFoot
        {
            get
            {
                if (discipline != Discipline.board) return 0;
                if (skate == SkateState.unclip) return Math.Min(1, skateT / SKATE_UNCLIP);
                if (skate == SkateState.clip) return Math.Max(0, 1 - skateT / SKATE_CLIP);
                return skate == SkateState.on ? 1 : 0;
            }
        }
        public void endSkate() { skate = SkateState.none; skateT = 0; skatePhase = 0; }

        /// <summary>Back on the board at once (boarding a lift on foot, or skating onto it: BUG-054).</summary>
        public void strapInNow()
        {
            endSkate();
            if (!unstrapped) return;
            onFoot = false; strapState = StrapState.none; strapT = 0;
            walkVx = walkVy = slideVx = slideVy = 0;
            squareBoard();
        }

        /// <summary>End any brake swing: the board lines up with the heading again.</summary>
        public void squareBoard()
        {
            boardYaw = travelYaw = heading;
            brakeAmt = 0; brakeSide = 0; brakeAcc = 0; brakePsi = 0; brakeMod = 0; scrape = 0; slip = 0; rockOn = false;
        }

        /// <summary>
        /// Advance the sim by real time dt in fixed 1/120 s steps. Catch-up is capped at 0.1 s per call (12 steps), so a
        /// long hitch drops time instead of fast-forwarding the run.
        /// </summary>
        public void update(double dt, Input input)
        {
            // moved from outside since the last step (lift, reset, teleport): nothing to interpolate from
            if (x != end[0] || y != end[1] || z != end[2] || heading != end[3]) { squareBoard(); snapPose(); }
            accum += Math.Min(dt, 0.1);
            pack.physicsSampling = true;
            try { runSteps(input); } finally { pack.physicsSampling = false; }
            end[0] = x; end[1] = y; end[2] = z; end[3] = heading;
            alpha = accum / STEP;
        }

        void runSteps(Input raw)
        {
            while (accum >= STEP)
            {
                // BUG-054: one-footed the riding inputs are off: a weak steer and the skate key only
                var input = oneFooted ? skateInput(raw) : raw;
                prev[0] = x; prev[1] = y; prev[2] = z; prev[3] = heading; prev[4] = boardYaw;
                int fb = pack.coarseFallbacks;
                easeSquat(STEP, input.squat && onGround && !onFoot);
                // FEAT-140: a lost press keeps the board flat until the press key is let go
                double want = input.lean;
                if (pressLock != 0 && DetMath.sign(want) != pressLock) pressLock = 0;
                leanTarget = (onGround || !input.jumpHeld) && pressLock == 0 ? want : 0;
                lean += (leanTarget - lean) * Math.Min(1, STEP / LEAN_IN);
                Press.pressStep(this, STEP, input);
                step(STEP, input);
                steps++;
                if (pack.coarseFallbacks != fb) onCoarse();
                accum -= STEP;
                raw.jumpReleased = false; // consume the release edge
                onStep?.Invoke();
            }
        }

        readonly Input skateIn = new Input();
        Input skateInput(Input raw)
        {
            var s = skateIn;
            s.steer = raw.steer * SKATE_STEER; s.skate = raw.skate;
            return s;
        }

        /// <summary>BUG-054: the back foot out and back in (skis have no binding to open: they skate while held)</summary>
        void skateStep(double dt, Input input)
        {
            double spd = DetMath.hypot(vx, vy);
            bool can = input.skate && onGround && slopeDeg < SKATE_SLOPE;
            bool keep = can && spd < SKATE_MAX, start = can && spd < SKATE_MAX - SKATE_HYST;
            if (discipline != Discipline.board)
            {
                if (!keep) endSkate();
                else if (skate != SkateState.on) { skate = SkateState.on; skatePhase = 0; }
                return;
            }
            var s = skate;
            if (s == SkateState.none) { if (start) { skate = SkateState.unclip; skateT = 0; } return; }
            skateT += dt;
            if (s == SkateState.unclip)
            {
                if (!keep) { skate = SkateState.clip; skateT = (1 - Math.Min(1, skateT / SKATE_UNCLIP)) * SKATE_CLIP; }
                else if (skateT >= SKATE_UNCLIP) { skate = SkateState.on; skateT = 0; skatePhase = 0; onSkateStroke?.Invoke(); }
            }
            else if (s == SkateState.on)
            {
                if (!keep) { skate = SkateState.clip; skateT = 0; }
            }
            else if (start) { skate = SkateState.unclip; skateT = Math.Max(0, 1 - skateT / SKATE_CLIP) * SKATE_UNCLIP; }
            else if (skateT >= SKATE_CLIP) endSkate();
        }

        /// <summary>FEAT-111: blend into or out of the squat, and time how long ago a deep squat was released</summary>
        void easeSquat(double dt, bool held)
        {
            double was = squat;
            squat = held ? Math.Min(1, was + dt / SQUAT_IN) : Math.Max(0, was - dt / SQUAT_IN);
            if (!held && was >= 0.6 && squatUp > 1) squatUp = 0;
            else squatUp += dt;
        }

        void snapPose()
        {
            prev[0] = end[0] = x; prev[1] = end[1] = y;
            prev[2] = end[2] = z; prev[3] = end[3] = heading; prev[4] = boardYaw;
        }

        void onCoarse()
        {
            coarseSteps++;
            double now = clock.Elapsed.TotalMilliseconds;
            if (now - lastWarn < 2000) return;
            lastWarn = now;
            onWarn?.Invoke($"physics: 1 m terrain not loaded at {x:F0}, {y:F0}; riding on a coarser set ({coarseSteps}/{steps} steps so far)");
        }

        /// <summary>
        /// Swap in the pose interpolated between the last two physics steps for drawing (call restoreSimPose after).
        /// Big heading jumps (fakie flip, landing snap) are not blended.
        /// </summary>
        public void applyRenderPose()
        {
            if (posed) return;
            posed = true;
            double[] s = stash, p = prev;
            double a = alpha;
            s[0] = x; s[1] = y; s[2] = z; s[3] = heading; s[4] = boardYaw;
            if (x != end[0] || y != end[1] || z != end[2] || heading != end[3]) return; // moved outside the sim
            x = p[0] + (s[0] - p[0]) * a; y = p[1] + (s[1] - p[1]) * a; z = p[2] + (s[2] - p[2]) * a;
            double dh = s[3] - p[3];
            if (Math.Abs(dh) < 1) heading = p[3] + dh * a;
            double db = s[4] - p[4];
            if (Math.Abs(db) < 1) boardYaw = p[4] + db * a;
        }

        public void restoreSimPose()
        {
            if (!posed) return;
            posed = false;
            var s = stash;
            x = s[0]; y = s[1]; z = s[2]; heading = s[3]; boardYaw = s[4];
        }

        void step(double dt, Input input)
        {
            var n = Collision.groundNormalAt(this, x, y, z, normal); // BUG-141: a rock's dome too
            double ground = Collision.groundAt(this, x, y, z);
            slopeDeg = Math.Acos(Math.Min(1, n[2])) * 57.2958;
            var m = pack.maskSample(x, y, maskTmp);
            if (m != null)
            {
                // BUG-043: rock and scree as the terrain shader draws them (crisp patches), not the soft mask
                // BUG-035: with the steep-face, ridge and talus rock the terrain adds to the mask
                var ex = pack.exposureAt(x, y, exposureTmp);
                var cov = RockCover.rockCover(ex[0], ex[1], x, z, -y, n[2], coverTmp);
                surface.rock = cov[0]; surface.scree = cov[1]; surface.groomed = m[2] * (1 - ex[0]); surface.canopy = m[3];
            }
            var rb = onGround ? Collision.rockBumpAt(this, x, y) : null;
            if (rb != null && rb.b > ROCK_ON) surface.rock = 1;
            var lt = lineTmp; lt[0] = 0;
            double mogA = pack.mogulAmp(x, y, false, lt);
            surface.moguls = mogA * Moguls.lineEase(Math.Tan(slopeDeg / 57.2958), lt[0]);
            surface.shrub = collider != null ? collider.brushAt(x, y, z, 0.35) : 0; // FEAT-159
            surface.worn = pack.wornAt(x, y); // FEAT-333
            SnowConditions.snowAt(surface, n, z, snowWorld, snow); // FEAT-053
            chop *= Math.Exp(-dt * 6);
            if (strapState != StrapState.none) { OnFoot.strapStep(this, dt, ground); return; }
            if (onFoot) { OnFoot.walkStep(this, dt, input, n, ground); return; }
            if (crashed > 0)
            {
                endSkate();
                // FEAT-288: slide and tumble down the hill; a crash set straight on `crashed` starts its clock here
                if (!crashing) { crashT = 0; crashAir = false; crashing = true; }
                Crash.crashStep(this, dt, n);
                return;
            }
            crashing = false;
            skateStep(dt, input);
            if (!onGround) { Jumps.airStep(this, dt, input); return; }
            Ride.rideStep(this, dt, input, n, ground);
        }

        /// <summary>On foot and sliding down the snow (a slip): the boots skid instead of stepping.</summary>
        public bool slipping => onFoot && onGround && (slipT > 0 || slideSpeed > 0.6);
        /// <summary>Sliding speed (m/s) when slipping down a slope too steep to climb.</summary>
        public double slideSpeed => DetMath.hypot(slideVx, slideVy);

        /// <summary>BUG-056: where the edge will be `lead` seconds from now if the steer holds (visual only)</summary>
        public double predictEdge(double lead) => EdgeModel.edgeIn(this, lead);
        /// <summary>BUG-056: the inclination that balances the edge `lead` seconds from now (visual only)</summary>
        public double predictIncline(double lead) => EdgeModel.inclineIn(this, lead);
        /// <summary>BUG-056: where the press lean will be `lead` seconds from now if the input holds (visual only)</summary>
        public double predictLean(double lead) => EdgeModel.leanIn(this, lead);
    }
}
