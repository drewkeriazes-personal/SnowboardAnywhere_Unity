using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// What <see cref="RideModes"/> asks of the game around it: the session, the scene, the HUD, the pause menu, the
    /// replays, the yeti, the pad and the people. <c>RideFlow</c> implements it over Unity; the dotnet tests record the
    /// calls, so the order a frame makes them in is checked.
    /// </summary>
    interface IRideHost
    {
        /// <summary>the session, or null before the first ride</summary>
        IRide Session { get; }
        IRide EnsureSession();
        /// <summary>the trial and Outrun modes, each made once, on its first ride</summary>
        TrialMode MakeTrial();
        OutrunMode MakeOutrun();
        /// <summary>Settings > Gameplay > Time trials: the gates out in every mode</summary>
        bool TimeTrialsSetting { get; }
        /// <summary>where a ride starts: the map drop-in if there is one, else the resort start</summary>
        StartPoint Start();
        /// <summary>a map drop-in is the resort's new start</summary>
        void SaveSpawn(double x, double y, double heading);
        /// <summary>the rider was teleported: what follows it catches up</summary>
        void Placed();

        /// <summary>the run so far closed (it counts if it was a real one)</summary>
        void EndRun();
        /// <summary>the run stats after the rider's steps</summary>
        void CountRun(double dt);
        /// <summary>a teleport: the out of bounds yeti is left behind</summary>
        void YetiMoved();
        /// <summary>a real Outrun starts: the yeti's chase ends</summary>
        void YetiEnd();
        void YetiFrame(double dt, bool outrunRunning, bool onLift, bool live, bool frozen);

        bool Paused { get; }
        void OpenPause();
        void HidePause();
        void HideOutrunCard();
        void OutrunToast(string text);

        /// <summary>the frame's first calls: a replayed pose put back, the restart ring cleared, the HUD shown or hidden</summary>
        void FrameStart();
        /// <summary>the restart ring's fill, 0 to 1, or null hidden</summary>
        void RestartRing(double? fill);
        /// <summary>behind the pause menu: no rumble, triggers off</summary>
        void PadIdle();
        /// <summary>the controller buttons held now read as up until let go (a menu press handing back to the ride, TS padMute)</summary>
        void MutePad();
        /// <summary>a drawn frame for the frame rate readout (the HUD line, Settings over the pause)</summary>
        void CountFps(float dt);

        bool LiftPicking { get; }
        /// <summary>the interact key while the lift picker is open</summary>
        void PickerKey(bool pressed);
        /// <summary>this frame the lift picker picked or closed, so its key is not also a ride press</summary>
        bool PickerFrame { get; }
        /// <summary>E as the ride's interact (board, skip), or false when it opened the lift picker</summary>
        bool Interact(bool pressed, bool outrunRunning);
        /// <summary>the strap keys; true when an unstrap started</summary>
        bool Strap(bool board, bool interact, bool boost, bool outrunRunning);

        bool ViewerOpen { get; }
        bool Rewinding { get; }
        /// <summary>null when the replay viewer may open, else why not</summary>
        string ReplayBlocked(bool outrunRunning);
        void OpenViewer();
        void CloseViewer();
        /// <summary>one replay viewer frame on its own keys</summary>
        void ViewerFrame(float dt);
        bool RewindWanted(bool held, bool outrunRunning);
        void StartRewind();
        void RewindFrame(float dt);
        /// <summary>the rewind let go: true when the rider landed on a recorded moment</summary>
        bool LandRewind();

        void OpenMap();
        void TogglePiste();
        /// <summary>the DualSense's tilt and swipe for this frame's camera</summary>
        void FeedPadLook(float dt);
        /// <summary>this frame's steering and stance input from the devices</summary>
        Input ReadInput();
        /// <summary>the HUD after the frame</summary>
        void HudFrame(float dt);
        /// <summary>the frame's last calls, after the HUD</summary>
        void FrameEnd(float dt);

        /// <summary>the free camera is off the rider</summary>
        bool Detached { get; }
        /// <summary>the boundary rope is drawn</summary>
        bool RopeVisible { get; }
        void FovBoost(float degrees);
        /// <summary>how fast the camera asks the ride to run, 1 but while it comes in on a grind (ChaseCamera.TimeScale)</summary>
        double CameraTimeScale { get; }
        /// <summary>the ride scene's frame: the lift ride or the rider's steps, and what follows the rider</summary>
        void Ride(double dt, Input input, bool interact);
        /// <summary>a frame behind the map: no step, but a lift ride carries on with the rider drawn on it</summary>
        void Held(double dt);
        /// <summary>the pad's rumble, lightbar and triggers; <paramref name="riding"/> on the board on the snow</summary>
        void FeedPad(double dt, bool riding);
        void HoldPowder(bool held);
        /// <summary>the other riders round the rider; <paramref name="live"/>: riding, so a touch bumps the rider</summary>
        void CrowdFrame(double dt, bool live);
        void EndFrame(double dt);
        /// <summary>the static people kept round the rider</summary>
        void MaintainPeople();
    }
}
