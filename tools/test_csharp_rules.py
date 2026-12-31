"""Tests for tools/ci/csharp_rules.py on plain text (run by CI's tools tests). The git side is in test_repo_rules.py."""
import os
import sys
import unittest

sys.path.insert(0, os.path.join(os.path.dirname(__file__), "ci"))
import csharp_rules  # noqa: E402

GAME = "unity/Assets/Game/Props/Lamps.cs"
GROUND = """
public interface IStandGround { double groundHeight(double x, double y); }
public interface IWellGround : IStandGround { double[] fallAt(double x) => null; bool lit { get; } event Action moved; }
"""


def names(text, path=GAME, interfaces=()):
    """[(line, the start of the message)] for a file's idioms"""
    found = csharp_rules.idioms(path, text, lambda: csharp_rules.interface_members(interfaces))
    return [(n, msg.split(":")[0]) for n, msg in found]


def member(name, line=1):
    return (line, f"Lowercase public member `{name}`")


class MemberTests(unittest.TestCase):
    def test_every_kind_of_member_is_found(self):
        for code, name in {
            "public double speed;": "speed",
            "public double Speed, turn;": "turn",
            "public double x, y, z;": "x",
            "public const double g = 9.81;": "g",
            "public static readonly double[] line = { 1 };": "line",
            "public bool riding { get; }": "riding",
            "public double speed => _speed;": "speed",
            "public event Action<int> changed;": "changed",
            "public delegate void visit(double x);": "visit",
            "public class lamp : MonoBehaviour": "lamp",
            "public T find<T>(string key) where T : class": "find",
            "public (double x, double y) seatAt(double s)": "seatAt",
            "public Dictionary<string, (int a, int b)[]> cells = null;": "cells",
            "public double? depth;": "depth",
            "public int @switch;": "@switch",
            "[SerializeField] public float width;": "width",
        }.items():
            with self.subTest(code):
                self.assertEqual(names(code), [member(name)])

    def test_each_declaration_on_a_line_is_found(self):
        self.assertEqual(names("public sealed class Best { public double score, time; public string date; }"),
                         [member("date"), member("score")])

    def test_the_name_gives_the_line(self):
        self.assertEqual(names("\n\npublic static double\n    height(double x)\n"), [member("height", 4)])

    def test_what_is_no_lowercase_member_passes(self):
        for code in (
            "public double Speed { get; private set; }",
            "public Lamps(double x, double y) : base(x) { }",
            "public double this[int i] => _v[i];",
            "public static V3 operator +(V3 a, V3 b) => new V3(a.x + b.x);",
            "public static bool operator true(V3 a) => a.x > 0;",
            "public static implicit operator double(V3 a) => a.x;",
            "public static double\n    Height(double x)",
            "double speed;",
            "internal double speed;",
            "public override float preferredWidth => 1;",
            "// public double speed;",
            "/* the TS class:\npublic double speed;\n*/",
            'var s = "public double speed;";',
            'var s = @"C:\\";\nvar t = @"\npublic double ""speed;\npublic double turn;\n";',
            "var c = '\"'; // public double speed;",
        ):
            with self.subTest(code):
                self.assertEqual(names(code), [])

    def test_code_after_a_string_or_comment_is_still_read(self):
        self.assertEqual(names("""char a = '"', b = '\\'', c = '\\\\'; /* " */ public double speed;"""), [member("speed")])


class InterfaceTests(unittest.TestCase):
    def test_a_lowercase_member_of_an_interface_is_found(self):
        self.assertEqual(names("interface ILamp\n{\n    bool lit { get; }\n    double Near(double x);\n    double glow(double x);\n}"),
                         [member("lit", 3), member("glow", 5)])
        self.assertEqual(names("interface ILamp { bool Lit { get; set; } int Twice(int x) => twice(x); int this[int i] { get; } }"), [])

    def test_a_name_an_interface_asks_for_passes(self):
        fake = ("class Fake : Base, IWellGround {\npublic double groundHeight(double x, double y) => 0;\n"
                "public double[] fallAt(double x) => null;\npublic bool lit { get; set; }\npublic event Action moved;\n}")
        self.assertEqual(names(fake, interfaces=[GROUND]), [])

    def test_a_partial_type_may_name_its_interface_in_another_file(self):
        self.assertEqual(names("partial class Lamp { public bool lit { get; } }", interfaces=[GROUND]), [])

    def test_the_type_has_to_implement_it_and_a_field_does_not(self):
        for code in (
            "class Fake : IWellGround { public bool lit; }",
            "class Lamp { IWellGround _g; public bool lit { get; } }",
            "class Fake : IStandGround { public bool lit { get; } }",
            "class Fake : IWellGround { }\nclass Lamp { public bool lit { get; } }",
            "class Fake : IWellGround { class Lamp { public bool lit { get; } } }",
        ):
            with self.subTest(code):
                self.assertEqual([msg for _, msg in names(code, interfaces=[GROUND])], [member("lit")[1]])


class OtherIdiomTests(unittest.TestCase):
    def test_dictionary_as_an_object(self):
        found = [(1, "`Dictionary<string, object>` as a JS object")]
        code = "var o = new Dictionary<string, object>();"
        self.assertEqual(names(code), found)
        self.assertEqual(names("IDictionary<string,object?> o;"), found)
        self.assertEqual(names(code, "dotnet/SnowboardAnywhere.Hud.Tests/HudTests.cs"), [])
        self.assertEqual(names("Dictionary<string, objectId> o; // Dictionary<string, object>"), [])

    def test_js_math(self):
        code = "double d = DetMath.hypot(x, y) + Js.round(z);"
        self.assertEqual([n for n, _ in names(code)], [1, 1])
        for home in ("unity/Packages/com.snowboardanywhere.sim/Runtime/Rng.cs", "unity/Assets/Game/Trees/Generation/Stands.cs",
                     "unity/Assets/Game/People/PeoplePlan.cs", "dotnet/SnowboardAnywhere.TreeKit.Tests/FlatForest.cs"):
            with self.subTest(home):
                self.assertEqual(names(code, home), [])
        self.assertEqual(names("var o = Json.Parse(s);"), [])

    def test_the_code_in_an_interpolated_string_is_read_and_its_text_is_not(self):
        for code, hits in {
            '$"Moguls {DetMath.round(x)}"': 1,
            '$@"C:\\{DetMath.round(x)}"': 1,
            '$"{Name("DetMath.a")} {DetMath.round(x)}"': 1,
            '$"DetMath.round {{DetMath.round}} {x}"': 0,
        }.items():
            with self.subTest(code):
                self.assertEqual(len(names(code)), hits)

    def test_action_with_three_parameters(self):
        found = [(1, "`Action<>` with 3 or more parameters")]
        self.assertEqual(names("Action<int, double, bool> _put;"), found)
        self.assertEqual(names("Action<int,\n    double,\n    bool> _put;"), found)
        for code in ("Action<int, double> _put;", "Action<(int a, int b, int c), int> _put;",
                     "Action<Dictionary<int, string>, List<int>> _put;", "Func<int, int, int> _add;", "Action _go;"):
            with self.subTest(code):
                self.assertEqual(names(code), [])


class ShapeTests(unittest.TestCase):
    def lines(self, text):
        return [n for n, _ in csharp_rules.shape(text)]

    def test_card_ids(self):
        self.assertEqual(self.lines("// why: BUG-142\nint a;\n// FEAT-9\nint b; // U-40\nint c; // U-41\n"), [])
        self.assertEqual(self.lines("/// FEAT-139: the stance\n    /// and\n    /// BUG-142: its fix\n"), [1, 3])
        self.assertEqual(self.lines("/* DATA-8\nand U-40 */"), [1, 2])
        self.assertEqual(self.lines("// FEAT-1\n\n// FEAT-2\n"), [])
        self.assertEqual(self.lines('var s = "FEAT-1 FEAT-2";'), [])

    def test_long_lines(self):
        self.assertEqual(self.lines("x" * 140 + "\n" + "x" * 141), [2])


if __name__ == "__main__":
    unittest.main()
