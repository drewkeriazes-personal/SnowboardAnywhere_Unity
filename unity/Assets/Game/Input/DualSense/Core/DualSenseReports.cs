using System;

namespace SnowboardAnywhere.Game.DualSense
{
    /// <summary>
    /// U-79: the DualSense report formats, ported from TS sim/DualSense.ts (FEAT-137), which follows the Linux hid-playstation
    /// driver: input USB 0x01 (63 bytes after the id) and Bluetooth 0x31 (one extra header byte first); output USB 0x02 (the
    /// 47-byte common block) and Bluetooth 0x31 (77 bytes: seq, tag 0x10, the common block, padding, then a CRC-32 over 0xA2,
    /// 0x31 and the report); adaptive trigger effects in the common block at 10 (R2) and 21 (L2), 11 bytes each, encoded as in
    /// Nielk1's trigger effect notes (Feedback 0x21, Weapon 0x25). Plain C#: dotnet/SnowboardAnywhere.DualSense.Tests checks
    /// every byte against the TS functions (fixtures/dualsense/ts-vectors.json).
    /// </summary>
    public static class DualSenseReports
    {
        public const ushort SONY = 0x054c, DUALSENSE = 0x0ce6, DUALSENSE_EDGE = 0x0df2;
        /// <summary>the only devices this code ever opens for writing</summary>
        public static bool IsDualSense(ushort vendor, ushort product) => vendor == SONY && (product == DUALSENSE || product == DUALSENSE_EDGE);

        /// <summary>gyro: the driver's uncalibrated scale, 2048 deg/s over the int16 range</summary>
        public const double GYRO_DEG_PER_UNIT = 2048.0 / 32767;
        /// <summary>accelerometer: 8192 raw units per g (the driver's uncalibrated scale; not read by TS)</summary>
        public const double ACCEL_G_PER_UNIT = 1.0 / 8192;

        static readonly uint[] CrcTable = BuildCrcTable();
        static uint[] BuildCrcTable()
        {
            var t = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320 ^ (c >> 1) : c >> 1;
                t[n] = c;
            }
            return t;
        }

        /// <summary>standard finalised CRC-32 (zlib) of `count` bytes from `start` (Crc32("123456789") = 0xCBF43926), seeded with `crc` before the bytes</summary>
        public static uint Crc32(byte[] bytes, int start, int count, uint crc = 0xffffffff)
        {
            for (int i = start; i < start + count; i++) crc = CrcTable[(crc ^ bytes[i]) & 0xff] ^ (crc >> 8);
            return ~crc;
        }

        /// <summary>CRC-32 state after the Bluetooth output header bytes 0xA2, 0x31</summary>
        static readonly uint BtSeed = ~Crc32(new byte[] { 0xa2, 0x31 }, 0, 2);

        // ---- adaptive trigger effects: 11 bytes (mode + 10 parameters)
        public static byte[] TriggerOff() { var e = new byte[11]; e[0] = 0x05; return e; }

        /// <summary>Resistance from zone `position` (0..9, a tenth of the travel each) to the end, `strength` 1..8 (0 is off).</summary>
        public static byte[] TriggerFeedback(double position, double strength) => TriggerFeedback(position, strength, strength);

        /// <summary>The same, growing evenly to `last` in the last zone.</summary>
        public static byte[] TriggerFeedback(double position, double strength, double last)
        {
            if (strength <= 0) return TriggerOff();
            int pos = (int)Clamp(JsRound(position), 0, 9);
            uint active = 0, forces = 0;
            for (int i = pos; i < 10; i++)
            {
                double at = pos == 9 ? strength : strength + (last - strength) * (i - pos) / (9 - pos);
                active |= 1u << i; forces |= (uint)(((int)Clamp(JsRound(at), 1, 8) - 1) & 7) << (3 * i);
            }
            var e = new byte[11];
            e[0] = 0x21; e[1] = (byte)active; e[2] = (byte)(active >> 8);
            e[3] = (byte)forces; e[4] = (byte)(forces >> 8); e[5] = (byte)(forces >> 16); e[6] = (byte)(forces >> 24);
            return e;
        }

        /// <summary>A click: resistance from zone `start` (2..7) that gives way at `end` (start+1..8), `strength` 1..8.</summary>
        public static byte[] TriggerWeapon(int start, int end, double strength)
        {
            if (strength <= 0 || start < 2 || start > 7 || end <= start || end > 8) return TriggerOff();
            int zones = (1 << start) | (1 << end);
            var e = new byte[11];
            e[0] = 0x25; e[1] = (byte)zones; e[2] = (byte)(zones >> 8); e[3] = (byte)(Clamp(JsRound(strength), 1, 8) - 1);
            return e;
        }

        /// <summary>The 47-byte common output block.</summary>
        public static byte[] OutputCommon(DsOutput o)
        {
            var c = new byte[47];
            c[0] = 0x02 | 0x04 | 0x08; // haptics select (classic rumble), R2 effect, L2 effect
            if (!o.vibrationV2) c[0] |= 0x01; // compatible vibration
            c[2] = Motor(o.weak); // motor_right
            c[3] = Motor(o.strong); // motor_left
            Array.Copy(o.right, 0, c, 10, 11);
            Array.Copy(o.left, 0, c, 21, 11);
            if (o.vibrationV2) c[38] |= 0x04;
            if (o.setupLightbar) { c[38] |= 0x02; c[41] = 0x02; } // lightbar setup control: light out (ends the start-up animation)
            if (o.light != null) { c[1] |= 0x04; c[44] = o.light[0]; c[45] = o.light[1]; c[46] = o.light[2]; }
            return c;
        }
        static byte Motor(double v) => (byte)JsRound(Clamp(v, 0, 1) * 255);

        /// <summary>The report body to send, without the id: USB report 0x02 (the common block), or Bluetooth 0x31 with its sequence and CRC.</summary>
        public static byte[] OutputReport(DsOutput o, bool bt, int seq, out byte id)
        {
            var common = OutputCommon(o);
            if (!bt) { id = 0x02; return common; }
            id = 0x31;
            var d = new byte[77];
            d[0] = (byte)((seq & 0x0f) << 4); d[1] = 0x10;
            Array.Copy(common, 0, d, 2, common.Length);
            uint crc = Crc32(d, 0, 73, BtSeed);
            d[73] = (byte)crc; d[74] = (byte)(crc >> 8); d[75] = (byte)(crc >> 16); d[76] = (byte)(crc >> 24);
            return d;
        }

        /// <summary>Parse a full input report (`data` from `at`, past the id; `o` is 0 on USB, 1 on Bluetooth) into `into`.</summary>
        public static bool ParseInput(byte[] data, int at, int length, int o, DsInput into)
        {
            if (length < o + 53) return false;
            int b = at + o;
            double Stick(int i) => Math.Max(-1, (data[b + i] - 128) / 127.0);
            for (int i = 0; i < 4; i++) into.axes[i] = Stick(i);
            int b0 = data[b + 7], b1 = data[b + 8], b2 = data[b + 9], lt = data[b + 4], rt = data[b + 5];
            void Set(int i, bool p, double v) { into.pressed[i] = p; into.value[i] = v; }
            void Btn(int i, bool p) => Set(i, p, p ? 1 : 0);
            Btn(Pad.X, (b0 & 0x10) != 0); Btn(Pad.A, (b0 & 0x20) != 0); Btn(Pad.B, (b0 & 0x40) != 0); Btn(Pad.Y, (b0 & 0x80) != 0);
            Btn(Pad.LB, (b1 & 0x01) != 0); Btn(Pad.RB, (b1 & 0x02) != 0);
            Set(Pad.LT, (b1 & 0x04) != 0 || lt > 30, lt / 255.0); Set(Pad.RT, (b1 & 0x08) != 0 || rt > 30, rt / 255.0);
            Btn(Pad.SELECT, (b1 & 0x10) != 0); Btn(Pad.START, (b1 & 0x20) != 0); Btn(Pad.L3, (b1 & 0x40) != 0); Btn(Pad.R3, (b1 & 0x80) != 0);
            Btn(Pad.HOME, (b2 & 0x01) != 0); Btn(Pad.TOUCH, (b2 & 0x02) != 0);
            int hat = b0 & 0x0f; // 0 N, 1 NE, 2 E ... 7 NW, 8 centred
            Btn(Pad.UP, hat == 7 || hat == 0 || hat == 1); Btn(Pad.RIGHT, hat >= 1 && hat <= 3); Btn(Pad.DOWN, hat >= 3 && hat <= 5); Btn(Pad.LEFT, hat >= 5 && hat <= 7);
            for (int i = 0; i < 3; i++)
            {
                into.gyro[i] = (short)(data[b + 15 + 2 * i] | data[b + 16 + 2 * i] << 8) * GYRO_DEG_PER_UNIT;
                into.accel[i] = (short)(data[b + 21 + 2 * i] | data[b + 22 + 2 * i] << 8) * ACCEL_G_PER_UNIT;
            }
            into.touchActive = (data[b + 32] & 0x80) == 0;
            into.touchX = data[b + 33] | (data[b + 34] & 0x0f) << 8;
            into.touchY = data[b + 34] >> 4 | data[b + 35] << 4;
            into.battery = Math.Min(100, (data[b + 52] & 0x0f) * 10 + 5);
            return true;
        }

        static double Clamp(double v, double lo, double hi) => Math.Max(lo, Math.Min(hi, v));
        /// <summary>JS Math.round: halves round up (C# Math.Round rounds them to even)</summary>
        internal static double JsRound(double v) => Math.Floor(v + 0.5);
    }

    /// <summary>TS PAD: the button indices of the standard mapping</summary>
    public static class Pad
    {
        public const int A = 0, B = 1, X = 2, Y = 3, LB = 4, RB = 5, LT = 6, RT = 7, SELECT = 8, START = 9, L3 = 10, R3 = 11,
            UP = 12, DOWN = 13, LEFT = 14, RIGHT = 15, HOME = 16, TOUCH = 17, COUNT = 18;
    }

    /// <summary>what goes out to the controller</summary>
    public sealed class DsOutput
    {
        /// <summary>motors 0..1: the left (strong, low) and right (weak, high)</summary>
        public double strong, weak;
        /// <summary>lightbar RGB, or null to leave it alone</summary>
        public byte[] light;
        public byte[] left = DualSenseReports.TriggerOff(), right = DualSenseReports.TriggerOff();
        /// <summary>firmware 2.21+ takes rumble through valid_flag2</summary>
        public bool vibrationV2 = true;
        /// <summary>the first report after connecting resets the lightbar (Bluetooth starts on a pulsing animation)</summary>
        public bool setupLightbar;

        public DsOutput Clone() => (DsOutput)MemberwiseClone();
    }

    /// <summary>what the controller reports</summary>
    public sealed class DsInput
    {
        public readonly bool[] pressed = new bool[Pad.COUNT];
        public readonly double[] value = new double[Pad.COUNT];
        /// <summary>sticks -1..1: left x, left y, right x, right y (down and right positive)</summary>
        public readonly double[] axes = new double[4];
        /// <summary>degrees a second (x pitch, y yaw, z roll), uncalibrated</summary>
        public readonly double[] gyro = new double[3];
        /// <summary>g, uncalibrated</summary>
        public readonly double[] accel = new double[3];
        /// <summary>the touchpad's first finger (0..1919, 0..1079)</summary>
        public bool touchActive;
        public int touchX, touchY;
        /// <summary>battery %</summary>
        public int battery;

        public void CopyTo(DsInput o)
        {
            Array.Copy(pressed, o.pressed, Pad.COUNT); Array.Copy(value, o.value, Pad.COUNT);
            Array.Copy(axes, o.axes, 4); Array.Copy(gyro, o.gyro, 3); Array.Copy(accel, o.accel, 3);
            o.touchActive = touchActive; o.touchX = touchX; o.touchY = touchY; o.battery = battery;
        }
    }
}
