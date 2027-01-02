"""tools/ride_sounds/booth: a recording is cut into the takes that are in it, and only the booth's own page can write one."""
import http.client
import json
import pathlib
import re
import subprocess
import tempfile
import unittest

TOOLS = pathlib.Path(__file__).resolve().parent
BOOTH = TOOLS / "ride_sounds" / "booth"
DSP = TOOLS.parent / "unity/Assets/Game/Audio/Dsp"
# a microphone's hiss with a 200 Hz voice said at each [from, to, level]
RECORDING = """
const rate = 48000;
const recording = (seconds, said, hiss = 0.001) => {
  let seed = 1;
  const x = new Float32Array(seconds * rate).map(() => hiss * ((seed = seed * 16807 % 2147483647) / 1073741823.5 - 1));
  for (const [from, to, level] of said) for (let i = from * rate; i < to * rate; i++) x[i] += level * Math.sin(i * 400 * Math.PI / rate);
  return x;
};
const cuts = (x, gap) => m.cut(x, rate, gap).map((t) => [t.seconds, t.wrong, t.samples.reduce((p, v) => Math.max(p, Math.abs(v)), 0)]);
"""


def js(expr):
    script = f"import * as m from '{(BOOTH / 'takes.mjs').as_uri()}'; {RECORDING} console.log(JSON.stringify({expr}));"
    out = subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True)
    if out.returncode:
        raise AssertionError(out.stderr)
    return json.loads(out.stdout)


class TakesTests(unittest.TestCase):
    def test_the_slots_are_the_games(self):
        folders = re.search(r"VoiceFolders = \{([^}]*)\}", (DSP / "SoundTakes.cs").read_text(encoding="utf-8"))[1]
        self.assertEqual(js("m.SLOTS.map(s => s.slot)"), re.findall(r'"([^"]+)"', folders))

    def test_each_word_is_a_take_at_the_games_peak(self):
        takes = js("cuts(recording(6, [[1, 1.3, .3], [2.5, 2.9, .05], [4, 4.5, .6]]), .5)")
        self.assertEqual(len(takes), 3)
        for (seconds, wrong, peak), said in zip(takes, (0.3, 0.4, 0.5)):
            self.assertAlmostEqual(seconds, said + 0.18, delta=0.03)
            self.assertEqual(wrong, "")
            self.assertAlmostEqual(peak, 0.9, delta=0.01)

    def test_quiet_inside_a_take_does_not_split_it(self):
        self.assertEqual(len(js("cuts(recording(6, [[1, 1.4, .3], [2, 2.4, .3], [3, 3.4, .3]]), 1.5)")), 1)

    def test_a_long_take_and_one_with_no_pause_round_it(self):
        self.assertEqual(len(js("cuts(recording(12, [[1, 11, .3]]), 1.5)")), 1)
        self.assertEqual(len(js("cuts(recording(4, [[0, 4, .3]]), .5)")), 1)

    def test_silence_a_click_and_nothing_are_no_takes(self):
        self.assertEqual(js("[cuts(new Float32Array(rate), .5), cuts(new Float32Array(0), .5), cuts(recording(3, [[1, 1.03, .5]]), .5)]"),
                         [[], [], []])

    def test_a_bad_take_says_what_is_wrong(self):
        wrong = js("[[.97, .001], [.01, .0001], [.1, .03]].map(([level, hiss]) => cuts(recording(3, [[1, 1.5, level]], hiss), .5)[0][1])")
        for said, expected in zip(wrong, ("too loud", "very quiet", "noisy")):
            self.assertIn(expected, said)


class BoothTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.voice = pathlib.Path(self.tmp.name) / "voice"
        script = f"""import http from 'node:http'; import {{ booth }} from '{(BOOTH / 'booth.mjs').as_uri()}';
            const [voice, bin] = {json.dumps([str(self.voice), self.tmp.name + '/bin'])};
            const s = http.createServer((q, r) => booth(voice, bin, s.address().port)(q, r));
            s.listen(0, '127.0.0.1', () => console.log(s.address().port));"""
        self.server = subprocess.Popen(["node", "--input-type=module", "-e", script], stdout=subprocess.PIPE,
                                       stderr=subprocess.DEVNULL, text=True)
        self.addCleanup(self.server.stdout.close)
        self.addCleanup(self.server.wait)
        self.addCleanup(self.server.kill)
        self.port = int(self.server.stdout.readline())

    def ask(self, method, path, body=None, **headers):
        c = http.client.HTTPConnection("127.0.0.1", self.port)
        c.request(method, path, body, headers)
        r = c.getresponse()
        data = r.read()
        c.close()
        return r.status, data

    def files(self):
        return sorted(p.relative_to(self.tmp.name).as_posix() for p in pathlib.Path(self.tmp.name).rglob("*") if p.is_file())

    def test_a_kept_take_lands_with_its_meta_and_a_deleted_one_can_be_had_back(self):
        for n in (1, 2):
            self.assertEqual(self.ask("POST", "/take/oof", b"RIFF" + bytes([n]))[0], 200)
        self.assertEqual(self.files(), ["voice.meta", "voice/oof.meta", "voice/oof/oof-1.wav", "voice/oof/oof-1.wav.meta",
                                        "voice/oof/oof-2.wav", "voice/oof/oof-2.wav.meta"])
        metas = [p.read_text() for p in self.voice.parent.rglob("*.meta")]
        self.assertEqual(len({re.search(r"guid: ([0-9a-f]{32})\n", m)[1] for m in metas}), 4)
        self.assertEqual(self.ask("GET", "/take/oof/oof-2.wav")[1], b"RIFF\2")
        self.ask("DELETE", "/take/oof/oof-1.wav")
        self.assertEqual(json.loads(self.ask("DELETE", "/take/oof/oof-2.wav")[1])["oof"], [])
        self.assertEqual([re.sub(r"\d+-", "", f, count=1) for f in self.files()], ["bin/oof-1.wav", "bin/oof-2.wav"])

    def test_a_take_dropped_in_by_hand_is_found_by_its_name(self):
        (self.voice / "laugh").mkdir(parents=True)
        (self.voice / "laugh" / "on the lift.ogg").write_bytes(b"x")
        self.assertEqual(self.ask("GET", "/take/laugh/on%20the%20lift.ogg"), (200, b"x"))

    def test_only_this_page_may_write_and_only_takes(self):
        self.assertEqual(self.ask("POST", "/take/oof", b"RIFF", Origin="https://elsewhere.example")[0], 403)
        self.assertEqual(self.ask("POST", "/take/oof", b"RIFF", Host="elsewhere.example")[0], 403)
        self.assertEqual(self.ask("POST", "/take/..", b"RIFF")[0], 404)
        self.assertEqual(self.ask("POST", "/take/oof", b"<html>")[0], 400)
        self.assertEqual(self.ask("DELETE", "/take/oof/..%2F..%2Fvoice.meta")[0], 404)
        self.assertEqual(self.ask("GET", "/take/oof/%E0%A4%A")[0], 500, "a bad name is an answer, not the end of the booth")
        self.assertEqual(self.files(), [])
        self.assertEqual(self.ask("POST", "/take/oof", b"RIFF", Origin=f"http://localhost:{self.port}")[0], 200)

    def test_the_page_its_ride_and_the_games_level_are_served(self):
        self.assertIn(b"voice booth", self.ask("GET", "/")[1])
        quiet = float(re.search(r"Quiet = ([\d.]+);", (DSP / "RiderVoice.cs").read_text(encoding="utf-8"))[1])
        self.assertAlmostEqual(json.loads(self.ask("GET", "/level")[1]), quiet)
        for clip, _ in js("m.SLOTS.filter(s => s.ride).map(s => s.ride)"):
            self.assertEqual(self.ask("GET", f"/ride/{clip}")[0], 200, clip)
        self.assertEqual(self.ask("GET", "/ride/ice")[0], 404)


if __name__ == "__main__":
    unittest.main()
