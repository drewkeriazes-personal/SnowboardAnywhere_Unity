using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Game.Audio.Chase;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Ride.Tests
{
    /// <summary>Level snow at height 0 everywhere.</summary>
    sealed class Flat : IGround
    {
        public static readonly Flat Ground = new Flat();

        public double groundHeight(double x, double y, double z = double.NaN) => 0;

        public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
        {
            o ??= new double[3];
            o[0] = 0; o[1] = 0; o[2] = 1;
            return o;
        }

        public double mogulAmp(double x, double y, bool render, double[] line) => 0;
        public double wornAt(double x, double y) => 0;
        public double[] maskSample(double x, double y, double[] o) => null;
        public double[] exposureAt(double x, double y, double[] o) { o[0] = 0; o[1] = 0; return o; }
        public int coarseFallbacks => 0;
        public bool physicsSampling { get; set; }
    }

    /// <summary>A real rider on flat snow, on the ride's shipped clock; the teleports and holds go in the host's log.</summary>
    sealed class FakeRide : IRide
    {
        readonly List<string> _log;
        bool _seated;

        public FakeRide(List<string> log, IGround ground = null)
        {
            _log = log;
            Rider = new Rider(ground ?? Flat.Ground, null);
            Rider.Reset(0, 0, 0);
            Clock = new RideSteps(Rider);
        }

        public Rider Rider { get; }
        public RideSteps Clock { get; }
        /// <summary>set: on a lift whatever the clock says, for the tests with no lift ride</summary>
        public bool OnLift { get => _seated || Clock.OnLift; set => _seated = value; }
        public LiftRide Lift { get => Clock.Lift; set => Clock.Lift = value; }
        public event Action Stepped { add => Clock.Stepped += value; remove => Clock.Stepped -= value; }
        public double Alpha => Clock.Alpha;
        public void Halt() => Clock.Halt();

        public void Place(double x, double y, double heading, bool groomed)
        {
            _log.Add("Place");
            Clock.Clear();
            Rider.Reset(x, y, heading);
        }

        public void Hold(double dt)
        {
            _log.Add("Hold");
            OnLift = false;
            Clock.Hold(dt);
        }
    }

    sealed class FakeTrialView : ITrialView
    {
        public bool Shown;
        public int Frames, Clears;

        public void Show() => Shown = true;
        public void Hide() => Shown = false;
        public void ClearTracks() => Clears++;
        public void Frame(TimeTrial trial, double dt, double alpha) => Frames++;
    }

    sealed class FakeMusic : IChaseMusic
    {
        public readonly List<string> Calls = new List<string>();
        public void Stage(double gain, double lowpass) => Calls.Add($"stage {gain} {lowpass}");
        public void ScratchStop() => Calls.Add("scratch");
        public void Resume() => Calls.Add("resume");
    }

    sealed class FakeOutrunView : IOutrunView
    {
        public bool Eating { get; set; }
        public bool Eaten { get; set; }
        public int Clears, Draws;
        /// <summary>each catch's gentle, in order</summary>
        public readonly List<bool> Catches = new List<bool>();

        public void Caught(MonsterState m, double x, double y, double z, bool gentle)
        {
            Eating = true;
            Catches.Add(gentle);
        }
        public void Frame(Outrun outrun, float dt, double alpha) { }
        public void DrawHeld(float dt) => Draws++;
        public bool AfterCamera() => Eating;
        public void Clear() => Clears++;
    }

    /// <summary>
    /// The game around the mode flow: each call goes in <see cref="Log"/> by name, in order, with the arguments that
    /// matter kept beside it; the state the flow reads is a settable field.
    /// </summary>
    sealed class FakeHost : IRideHost
    {
        public readonly List<string> Log = new List<string>();
        /// <summary>the reasons a running trial was cancelled, in order</summary>
        public readonly List<string> Cancels = new List<string>();
        public readonly List<string> Toasts = new List<string>();
        public FakeRide FakeRide;
        public readonly FakeTrialView TrialView = new FakeTrialView();
        /// <summary>the trial's bests</summary>
        public readonly MemorySaveStore TrialSaves = new MemorySaveStore();
        public readonly FakeOutrunView OutrunView = new FakeOutrunView();
        /// <summary>the lifts Outrun's monster can follow</summary>
        public ILiftNetwork Lifts = NoLifts.Instance;
        /// <summary>the Outrun gentle setting the next chase starts with</summary>
        public bool Gentle;
        /// <summary>the chase sounds Outrun plays through, with their log, and the music they ask of</summary>
        public readonly FakeMusic Music = new FakeMusic();
        public ChaseAudio Chase;
        public List<Course> Courses = new List<Course> { TestCourse("c1", "Run", 0, 200), TestCourse("c2", "Other", 1000, 1200) };
        public StartPoint StartAt = new StartPoint { X = 500, Y = 500, Heading = 0.5 };
        /// <summary>the resort start the trial picks its course by (nearest "Run"'s gate)</summary>
        public StartPoint ResortStart = new StartPoint { X = 0, Y = 250 };

        public bool TimeTrials, IsPaused, Picking, IsPickerFrame, IsViewerOpen, IsRewinding, IsDetached;
        public bool IsRopeVisible = true;
        public string Blocked;
        public bool WantsRewind, Lands = true, StrapStarts, InteractPresses, InteractOpensPicker;
        public bool? PadRiding, YetiLive, YetiFrozen, PowderHeld;
        public double? Ring;
        /// <summary>the ride camera's last field of view boost, degrees</summary>
        public float Fov;

        /// <summary>
        /// a straight course from (x, startY) down to (x, startY - 200), dropping 50 m; points are [x, y, z] as
        /// <c>Courses.buildCourses</c> makes them (it reads z for the drop, and <c>Courses.pointAt</c> interpolates it)
        /// </summary>
        public static Course TestCourse(string id, string name, double x, double startY) => new Course
        {
            id = id, name = name, difficulty = "easy",
            points = new[] { new[] { x, startY, 50.0 }, new[] { x, startY - 200, 0.0 } },
            cum = new[] { 0.0, 200 }, length = 200, drop = 50, checkpoints = new double[0],
            start = new[] { x, startY }, finish = new[] { x, startY - 200 }, dir = new[] { 0.0, -1 },
        };

        public IRide Session => FakeRide;

        public IRide EnsureSession() => FakeRide ??= new FakeRide(Log);

        public TrialMode MakeTrial() => new TrialMode("test", Courses, ResortStart, TrialSaves, (e, n) =>
        {
            if (e.kind == TrialEventKind.cancel) Cancels.Add(e.reason);
        }, () => false, 10, TrialView, _ => { });

        public OutrunMode MakeOutrun()
        {
            EnsureSession();
            Chase ??= new ChaseAudio(48000, new Rng(9).next, Music) { Log = new List<object[]>() };
            var sim = new Outrun(FakeRide.Rider.Pack, new Features(), "test", Lifts, new MemorySaveStore()) { seed = 1 };
            return new OutrunMode(sim, OutrunView, _ => { }, () => new OutrunConfig { escape = Escape.endless, gentle = Gentle }, 2.5,
                _ => { }, Chase);
        }

        public bool TimeTrialsSetting => TimeTrials;
        public StartPoint Start() => StartAt;
        public void SaveSpawn(double x, double y, double heading) => Log.Add("SaveSpawn");
        public void Placed() => Log.Add("Placed");
        public void EndRun() => Log.Add("EndRun");
        public void CountRun(double dt) => Log.Add("CountRun");
        public void YetiMoved() => Log.Add("YetiMoved");
        public void YetiEnd() => Log.Add("YetiEnd");

        public void YetiFrame(double dt, bool outrunRunning, bool onLift, bool live, bool frozen)
        {
            Log.Add("YetiFrame");
            YetiLive = live;
            YetiFrozen = frozen;
        }

        public bool Paused => IsPaused;
        public void OpenPause() => Log.Add("OpenPause");
        public void HidePause() => Log.Add("HidePause");
        public void HideOutrunCard() => Log.Add("HideOutrunCard");

        public void OutrunToast(string text)
        {
            Log.Add("OutrunToast");
            Toasts.Add(text);
        }

        public void FrameStart() => Log.Add("FrameStart");

        public void RestartRing(double? fill)
        {
            Log.Add("RestartRing");
            Ring = fill;
        }

        public void PadIdle() => Log.Add("PadIdle");
        public void MutePad() => Log.Add("MutePad");
        public void CountFps(float dt) => Log.Add("CountFps");
        public bool LiftPicking => Picking;
        public void PickerKey(bool pressed) => Log.Add("PickerKey");
        public bool PickerFrame => IsPickerFrame;

        public bool Interact(bool pressed, bool outrunRunning)
        {
            Log.Add("Interact");
            if (InteractOpensPicker) Picking = true;
            return InteractPresses;
        }

        public bool Strap(bool board, bool interact, bool boost, bool outrunRunning)
        {
            Log.Add("Strap");
            return StrapStarts;
        }

        public bool ViewerOpen => IsViewerOpen;
        public bool Rewinding => IsRewinding;
        public string ReplayBlocked(bool outrunRunning) => Blocked;
        public void OpenViewer() => Log.Add("OpenViewer");
        public void CloseViewer() => Log.Add("CloseViewer");
        public void ViewerFrame(float dt) => Log.Add("ViewerFrame");
        public bool RewindWanted(bool held, bool outrunRunning) => WantsRewind;
        public void StartRewind() => Log.Add("StartRewind");
        public void RewindFrame(float dt) => Log.Add("RewindFrame");

        public bool LandRewind()
        {
            Log.Add("LandRewind");
            return Lands;
        }

        public void OpenMap() => Log.Add("OpenMap");
        public void TogglePiste() => Log.Add("TogglePiste");
        public void FeedPadLook(float dt) => Log.Add("FeedPadLook");

        public Input ReadInput()
        {
            Log.Add("ReadInput");
            return new Input();
        }

        public void HudFrame(float dt) => Log.Add("HudFrame");
        public void FrameEnd(float dt) => Log.Add("FrameEnd");
        public bool Detached => IsDetached;
        public bool RopeVisible => IsRopeVisible;
        public void FovBoost(float degrees)
        {
            Log.Add("FovBoost");
            Fov = degrees;
        }
        public double CameraTimeScale { get; set; } = 1;
        /// <summary>the seconds the ride has run</summary>
        public double Ridden;
        /// <summary>the rider steps in Ride (he stands still by default)</summary>
        public bool Steps;
        public void Ride(double dt, Input input, bool interact)
        {
            Log.Add("Ride");
            Ridden += dt;
            if (Steps) FakeRide.Clock.Ride(dt, input, interact);
            else FakeRide.Clock.Carry(dt);
        }
        public void Held(double dt)
        {
            Log.Add("Held");
            FakeRide.Clock.Carry(dt);
        }

        public void FeedPad(double dt, bool riding)
        {
            Log.Add("FeedPad");
            PadRiding = riding;
        }

        public void HoldPowder(bool held)
        {
            Log.Add("HoldPowder");
            PowderHeld = held;
        }

        /// <summary>the last CrowdFrame's live flag</summary>
        public bool? CrowdLive;
        public void CrowdFrame(double dt, bool live)
        {
            Log.Add("CrowdFrame");
            CrowdLive = live;
        }
        public void EndFrame(double dt) => Log.Add("EndFrame");
        public void MaintainPeople() => Log.Add("MaintainPeople");
    }
}
