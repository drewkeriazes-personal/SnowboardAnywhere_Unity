using System.IO;
using System.Text.Json;
using NUnit.Framework;

namespace SnowboardAnywhere.InputTests
{
    /// <summary>
    /// While a controller button is muted, RideControls reads each Ride action's bound controls itself, the largest
    /// unmuted travel winning, instead of the action's own value. The two agree only while every Ride action is a plain
    /// Button (or the sticks' Value axes) and no binding has a processor, an interaction or a composite: this fails when
    /// Ride.inputactions gains one. Rebinds keep it, since Settings > Controls erases and adds plain paths (Bindings.Apply).
    /// </summary>
    public sealed class RideBindingsTests
    {
        static JsonElement RideMap()
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                var p = Path.Combine(d.FullName, "unity", "Assets", "Game", "Ride", "Ride.inputactions");
                if (!File.Exists(p)) continue;
                foreach (var m in JsonDocument.Parse(File.ReadAllText(p)).RootElement.GetProperty("maps").EnumerateArray())
                    if (m.GetProperty("name").GetString() == "Ride") return m.Clone();
            }
            throw new FileNotFoundException("no unity/Assets/Game/Ride/Ride.inputactions with a Ride map above the test directory");
        }

        static string Str(JsonElement e, string key) => e.TryGetProperty(key, out var v) ? v.GetString() ?? "" : "";
        static bool Flag(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.GetBoolean();

        [Test]
        public void EveryRideActionAndBindingIsPlain()
        {
            var map = RideMap();
            foreach (var a in map.GetProperty("actions").EnumerateArray())
            {
                string name = Str(a, "name");
                bool stick = name == "StickX" || name == "StickY";
                Assert.AreEqual(stick ? "Value" : "Button", Str(a, "type"), name);
                Assert.AreEqual("", Str(a, "processors"), name + ": no processor");
                Assert.AreEqual("", Str(a, "interactions"), name + ": no interaction");
            }
            foreach (var b in map.GetProperty("bindings").EnumerateArray())
            {
                string what = Str(b, "action") + " " + Str(b, "path");
                Assert.False(Flag(b, "isComposite") || Flag(b, "isPartOfComposite"), what + ": no composite");
                Assert.AreEqual("", Str(b, "processors"), what + ": no processor");
                Assert.AreEqual("", Str(b, "interactions"), what + ": no interaction");
            }
        }
    }
}
