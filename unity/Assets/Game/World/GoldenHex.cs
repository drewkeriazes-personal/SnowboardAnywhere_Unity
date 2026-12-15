using System;
using System.Globalization;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// Floats and doubles as their bit patterns in hex, for golden fixtures that Unity records and dotnet compares bit for
    /// bit: Mono's float "R" formatting is not a guaranteed round trip, the bits are.
    /// </summary>
    public static class GoldenHex
    {
        public static string Of(float f) => BitConverter.SingleToInt32Bits(f).ToString("x8", CultureInfo.InvariantCulture);
        public static string Of(double d) => BitConverter.DoubleToInt64Bits(d).ToString("x16", CultureInfo.InvariantCulture);

        public static float Float(string hex) =>
            BitConverter.Int32BitsToSingle(int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

        public static double Double(string hex) =>
            BitConverter.Int64BitsToDouble(long.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }
}
