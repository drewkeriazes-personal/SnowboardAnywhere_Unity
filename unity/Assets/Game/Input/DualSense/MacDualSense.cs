namespace SnowboardAnywhere.Game.DualSense
{
    /// <summary>
    /// U-79 macOS: a stub with the Windows device's interface; it never connects, so PadFeedback's rumble goes to the Input
    /// System and nothing else happens. Not built yet (no Mac to test on). The plan is Apple's GameController framework,
    /// which should give all of it over USB and Bluetooth (macOS 11.3+): GCController.current with a GCDualSenseGamepad profile;
    /// adaptiveTriggers via GCDualSenseAdaptiveTrigger setModeFeedbackWithStartPosition:resistiveStrength: (L2, the
    /// TriggerFeedback zones as 0..1) and setModeWeaponWithStartPosition:endPosition:resistiveStrength: (R2), setModeOff;
    /// the lightbar via controller.light.color (GCColor); rumble via controller.haptics (CHHapticEngine for the
    /// GCHapticsLocalityLeftHandle / RightHandle motors); gyro and accelerometer via controller.motion (rotationRate in rad/s,
    /// sensorsActive = YES first); the touchpad via the profile's touchpadPrimary. It needs a small Objective-C plugin (a .mm file under
    /// Plugins/macOS) or objc_msgSend P/Invoke from C#.
    /// </summary>
    public sealed class MacDualSense : IPadOutput
    {
        public const string NOTE = "macOS: the DualSense extras (GameController) are not built yet; rumble goes through the Input System";
        public bool Connected => false;
        public bool Live => false;
        public void SetRumble(double strong, double weak) { }
        public void SetLight(byte[] rgb) { }
        public void SetTriggers(byte[] left, byte[] right) { }
        public void Flush() { }
    }
}
