"""Tests for tools/perf_budgets.mjs: the budget check, the comparison with an older report, and --check's exit codes."""
import json
import os
import subprocess
import tempfile
import unittest

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TOOL = os.path.join(REPO, "tools", "perf_budgets.mjs").replace("\\", "/")
with open(os.path.join(REPO, "tools", "perf_budgets.json"), encoding="utf-8") as fh:
    BUDGETS = json.load(fh)


def call(fn, *args, tool=TOOL):
    script = (f"import {{ {fn} }} from 'file:///{tool.lstrip('/')}';"
              f"console.log(JSON.stringify({fn}(...{json.dumps(list(args))}) ?? null));")
    out = subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True, check=True)
    return json.loads(out.stdout)


def pc(fn, *args):
    return call(fn, *args, tool=TOOL.replace("perf_budgets.mjs", "pc_load.mjs"))


def stat(ms, n=600):
    return {"median": ms, "p15": ms * 0.9, "p95": ms * 1.2, "p99": ms * 1.5, "max": ms * 2, "n": n, "over33": 0}


def row(spot="born-free", view="north", **over):
    r = {"spot": spot, "view": view, "settled": True, "settleMs": 900, "gpuMs": stat(6), "cpuMs": stat(4), "cpuMainMs": stat(3),
         "cpuRenderMs": stat(1), "frameMs": stat(7), "drawCalls": 900, "batches": 800, "setPassCalls": 60, "triangles": 1200000,
         "vertices": 900000, "chunks": 300, "terrainTriangles": 600000, "treesLive": 400000, "treesDrawn": [1, 2, 3, 4],
         "totalUsedMB": 2100.0, "gcUsedMB": 310.0, "systemUsedMB": 3000.0, "gfxUsedMB": -1, "passes": []}
    r.update(over)
    return r


def tile(name, n):
    return {"set": name, "tiles": n, "resident": n, "mb": n * 0.1, "readMs": n * 0.2, "decodeMs": n * 3.0, "decodeMaxMs": 6.0,
            "applyMs": n * 0.1, "applyMaxMs": 0.5, "lastAtMs": 800}


def report(views=None, ride=None, **over):
    r = {"tool": "perf", "engine": "unity", "pack": "vail", "packBuild": "20261125", "preset": "medium", "size": "1920x1080",
         "vsync": False, "development": False, "version": "0.2.0", "unityVersion": "6000.3.29f1", "gpu": "GPU", "api": "Direct3D11",
         "cpu": "CPU", "views": views if views is not None else [row()],
         "ride": ride if ride is not None else [row("ride", "stand"), row("ride", "tuck")]}
    r.update(over)
    return r


class MetricTests(unittest.TestCase):
    def test_a_row_prints_its_collections_and_the_slowest_frame_one_ended_in(self):
        self.assertIn(", GC 2 (frame max 14.00 ms)", call("line", row(gcCollections=2, gcFrameMs=stat(7, n=2))))
        self.assertIn(", no GC", call("line", row(gcCollections=0, gcFrameMs=stat(0, n=0))))
        self.assertNotIn("GC", call("line", row()), "a report from before the count")

    def test_reads_counts_and_dotted_times(self):
        self.assertEqual(call("metric", row(), "drawCalls"), 900)
        self.assertEqual(call("metric", row(), "gpuMs.p15"), 5.4)

    def test_a_missing_counter_or_a_time_with_no_samples_is_not_measured(self):
        self.assertIsNone(call("metric", row(), "gfxUsedMB"))
        self.assertIsNone(call("metric", row(gpuMs=stat(0, n=0)), "gpuMs.p15"))
        self.assertIsNone(call("metric", row(), "noSuch.median"))


def window(group, ms, calls, tris, gpu_n=180):
    return {"group": group, "gpuMs": stat(ms, n=gpu_n), "frameMs": stat(ms, n=180), "drawCalls": calls, "triangles": tris}


class AblationTests(unittest.TestCase):
    def test_each_group_saves_its_difference_from_all_drawn_most_gpu_first(self):
        got = call("ablation", row(ablation=[window("(all drawn)", 10, 1000, 2000000), window("Buildings", 9.5, 880, 1900000),
                                             window("Terrain", 6, 700, 1000000)]))
        self.assertEqual([(r["group"], r["gpuMs"], r["calls"], r["tris"]) for r in got["rows"]],
                         [("Terrain", 4, 300, 1000000), ("Buildings", 0.5, 120, 100000)])

    def test_a_group_saving_no_call_and_under_0_3_ms_is_dropped_but_the_shadow_pass_never(self):
        got = call("ablation", row(ablation=[window("(all drawn)", 10, 1000, 2000000), window("props", 9.8, 1000, 2000000),
                                             window("(shadow pass)", 9.9, 1000, 2000000), window("lifts", 9.6, 1000, 2000000)]))
        self.assertEqual([r["group"] for r in got["rows"]], ["lifts", "(shadow pass)"])

    def test_an_unmeasured_gpu_time_is_no_saving_and_the_frame_decides(self):
        got = call("ablation", row(ablation=[window("(all drawn)", 10, 1000, 2000000, gpu_n=0), window("Terrain", 6, 1000, 2000000)]))
        self.assertEqual(len(got["rows"]), 1)
        self.assertNotIn("gpuMs", got["rows"][0])  # undefined: not in the JSON
        self.assertEqual(got["rows"][0]["frameMs"], 4)

    def test_a_view_not_ablated_has_none(self):
        self.assertIsNone(call("ablation", row()))
        self.assertIsNone(call("ablation", row(ablation=[])))


def term(name, gpu, frame=None, gpu_n=180):
    return {"group": name, "gpuMs": stat(gpu, n=gpu_n), "frameMs": stat(frame if frame is not None else gpu + 1, n=180),
            "drawCalls": 900, "triangles": 1200000}


class TermTests(unittest.TestCase):
    def test_each_term_saves_its_difference_from_the_mean_of_the_shipped_windows_around_it_in_run_order(self):
        got = call("termCosts", row(terms=[term("(shipped)", 10), term("all detail off", 6), term("(shipped)", 10.4),
                                          term("glints", 10.1), term("(shipped)", 10.2)]))
        self.assertEqual([r["term"] for r in got], ["all detail off", "glints"])
        self.assertAlmostEqual(got[0]["gpuMs"], 4.2)
        self.assertAlmostEqual(got[0]["shippedGpuMs"], 10.2)
        self.assertAlmostEqual(got[0]["driftMs"], 0.4)
        self.assertAlmostEqual(got[1]["gpuMs"], 0.2)
        self.assertAlmostEqual(got[1]["frameMs"], 0.2)

    def test_a_term_with_one_shipped_neighbour_takes_that_one_and_has_no_drift(self):
        got = call("termCosts", row(terms=[term("(shipped)", 10), term("moguls", 9)]))
        self.assertAlmostEqual(got[0]["gpuMs"], 1)
        self.assertNotIn("driftMs", got[0])
        # a term beside a term (a truncated report) is no base
        got = call("termCosts", row(terms=[term("(shipped)", 10), term("moguls", 9), term("chop", 8)]))
        self.assertAlmostEqual(got[0]["gpuMs"], 1)
        self.assertNotIn("gpuMs", got[1])

    def test_an_unmeasured_gpu_time_is_no_saving_but_the_frame_still_is(self):
        got = call("termCosts", row(terms=[term("(shipped)", 10, gpu_n=0), term("chop", 9, gpu_n=0), term("(shipped)", 10, gpu_n=0)]))
        self.assertNotIn("gpuMs", got[0])
        self.assertAlmostEqual(got[0]["frameMs"], 1)

    def test_a_view_without_terms_has_none(self):
        self.assertIsNone(call("termCosts", row()))
        self.assertIsNone(call("termCosts", row(terms=[])))
        self.assertEqual(call("termLines", row()), [])

    def test_all_detail_off_inside_the_drift_warns(self):
        lines = call("termLines", row(terms=[term("(shipped)", 10), term("all detail off", 9.9), term("(shipped)", 10.5)]))
        self.assertTrue(any(line.startswith("  WARN") for line in lines), lines)
        lines = call("termLines", row(terms=[term("(shipped)", 10), term("all detail off", 6), term("(shipped)", 10.5)]))
        self.assertFalse(any("WARN" in line for line in lines), lines)


class CheckTests(unittest.TestCase):
    def test_a_report_inside_every_budget_passes(self):
        self.assertEqual(call("check", report(), BUDGETS["desktop"]), [])

    def test_a_break_names_the_row_and_the_metric(self):
        got = call("check", report(views=[row(), row(view="south", drawCalls=1812)]), BUDGETS["desktop"])
        self.assertEqual(got, ["born-free/south: drawCalls 1812 is over 1500"])

    def test_view_and_ride_rows_have_their_own_budgets(self):
        slow_main = dict(stat(3), max=80)
        self.assertEqual(call("check", report(views=[row(cpuMainMs=slow_main)]), BUDGETS["desktop"]), [])
        got = call("check", report(ride=[row("ride", "tuck", cpuMainMs=slow_main)]), BUDGETS["desktop"])
        self.assertEqual(got, ["ride/tuck: cpuMainMs.max 80 is over 50"])

    def test_a_budgeted_metric_that_was_not_measured_is_a_break(self):
        got = call("check", report(views=[row(frameMs=stat(0, n=0))], ride=[]), BUDGETS["desktop"])
        self.assertEqual(got, ["born-free/north: frameMs.median was not measured (budget 16)"])

    def test_an_optional_metric_may_be_unmeasured_but_not_over(self):
        self.assertEqual(call("check", report(views=[row(gfxUsedMB=-1)], ride=[]), BUDGETS["desktop"]), [])
        got = call("check", report(views=[row(gfxUsedMB=512.0)], ride=[]), BUDGETS["desktop"])
        self.assertEqual(got, ["born-free/north: gfxUsedMB 512 is over 300"])

    def test_a_view_that_never_settled_is_a_break(self):
        got = call("check", report(views=[row(settled=False)], ride=[]), BUDGETS["desktop"])
        self.assertEqual(len(got), 1)
        self.assertIn("born-free/north: still streaming", got[0])

    def test_a_run_that_drew_nothing_is_a_break(self):
        # batchmode presents no frame: every counter reads 0, which no budget is over
        got = call("check", report(views=[row(drawCalls=0, triangles=0)], ride=[]), BUDGETS["desktop"])
        self.assertEqual(len(got), 1)
        self.assertIn("born-free/north: nothing was drawn", got[0])

    def test_a_budget_for_a_preset_holds_runs_at_that_preset(self):
        # no shipped profile names a preset; the check stays for a future Low preset profile
        low = {"preset": "low", "views": {"frameMs.median": 33.3}, "ride": {"frameMs.median": 33.3}}
        self.assertEqual(call("check", report(preset="low", views=[row(frameMs=stat(30))], ride=[row("ride", "tuck", frameMs=stat(33))]), low), [])
        got = call("check", report(preset="low", views=[row(frameMs=stat(40))], ride=[]), low)
        self.assertEqual(got, ["born-free/north: frameMs.median 40 is over 33.3"])
        self.assertIn("preset is medium", call("check", report(), low)[0])


class AgainstTests(unittest.TestCase):
    def test_a_rise_over_20_percent_breaks_and_a_smaller_one_does_not(self):
        old = report(views=[row(gpuMs=stat(10)), row(view="south", gpuMs=stat(10))], ride=[row("ride", "tuck", frameMs=stat(10))])
        new = report(views=[row(gpuMs=stat(11.9)), row(view="south", gpuMs=stat(12.1))], ride=[row("ride", "tuck", frameMs=stat(13))])
        got = call("against", new, old)
        self.assertEqual(len(got["lines"]), 3)
        self.assertIn("born-free/north: gpuMs.p15 9 -> 10.71 ms (+19.0%)", got["lines"])
        self.assertEqual([b.split(":")[0] for b in got["breaks"]], ["born-free/south", "ride/tuck"])

    def test_a_row_missing_from_the_old_report_is_listed_not_broken(self):
        got = call("against", report(), report(views=[], ride=[]))
        self.assertEqual(got["breaks"], [])
        self.assertTrue(all("not in both reports" in line for line in got["lines"]))


class ToolTests(unittest.TestCase):
    def run_check(self, rep, *more):
        with tempfile.TemporaryDirectory() as tmp:
            path = os.path.join(tmp, "perf.json")
            with open(path, "w", encoding="utf-8") as fh:
                json.dump(rep, fh)
            return subprocess.run(["node", TOOL, "--check", path, *more], capture_output=True, text=True)

    def test_check_passes_a_good_report_and_prints_every_row(self):
        got = self.run_check(report())
        self.assertEqual(got.returncode, 0, got.stdout + got.stderr)
        for want in ["born-free/north", "ride/stand", "ride/tuck", "900 draw calls", "PASS"]:
            self.assertIn(want, got.stdout)

    def test_check_exits_1_and_names_the_break(self):
        got = self.run_check(report(ride=[row("ride", "tuck", triangles=4500000)]))
        self.assertEqual(got.returncode, 1, got.stdout + got.stderr)
        self.assertIn("BREAK ride/tuck: triangles 4500000 is over 4000000", got.stdout)

    def test_an_unknown_budget_is_a_usage_error(self):
        self.assertEqual(self.run_check(report(), "--budget", "nope").returncode, 2)

    def test_a_report_prints_its_load_and_each_rows_tiles(self):
        load = {"simReadyMs": 2100.4, "menuLiveMs": 8123, "steps": [{"step": "engine start", "startMs": 0, "ms": 900},
                {"step": "terrain", "startMs": 950, "ms": 40}], "tiles": [tile("fine", 40)]}
        got = self.run_check(report(load=load, ride=[row("ride", "stand", tiles=[tile("dir", 3)]), row("ride", "tuck", tiles=[])]))
        self.assertEqual(got.returncode, 0, got.stdout + got.stderr)
        for want in ["load: sim ready 2100 ms, menu live 8123 ms", "     0 +  900  engine start", "   950 +   40  terrain",
                     "fine      40 tiles", "dir        3 tiles", "no tiles"]:
            self.assertIn(want, got.stdout)

    def test_an_old_report_with_no_load_or_tiles_still_prints(self):
        got = self.run_check(report())
        self.assertEqual(got.returncode, 0, got.stdout + got.stderr)
        self.assertIn("load: not in this report", got.stdout)
        self.assertNotIn("no tiles", got.stdout, "an old row has no tile list at all, so nothing is printed for it")

    def test_each_row_prints_its_coarse_fallbacks_and_a_ride_row_its_steps(self):
        views = [row(physicsFallbacks=0, otherFallbacks=12, steps=0, coarseSteps=0)]
        ride = [row("ride", "stand", physicsFallbacks=3, otherFallbacks=40, steps=1200, coarseSteps=2), row("ride", "tuck")]
        got = self.run_check(report(views=views, ride=ride))
        self.assertEqual(got.returncode, 0, got.stdout + got.stderr)
        self.assertIn("coarse height fallbacks: physics 0, other (cameras, tracks, chunk builds) 12", got.stdout)
        self.assertIn("coarse height fallbacks: physics 3 (2/1200 steps on a coarser set), other (cameras, tracks, chunk builds) 40",
                      got.stdout)
        self.assertEqual(got.stdout.count("coarse height fallbacks"), 2, "the older ride/tuck row has none, so prints none")

    def test_the_repeat_median_leaves_out_the_first_launch(self):
        loads = [{"load": {"simReadyMs": s, "menuLiveMs": m}} for s, m in [(9000, 30000), (2000, 8000), (2200, 9000), (1900, 7000)]]
        self.assertEqual(call("repeatMedian", loads), {"n": 3, "simReadyMs": 2000, "menuLiveMs": 8000})
        self.assertIsNone(call("repeatMedian", loads[:1]), "one launch: no median")

    def test_a_load_run_holds_no_views(self):
        args = call("playerArgs", {"pack": "vail", "packs": "P", "out": "o.json", "spotFiles": [], "size": "1920x1080",
                                   "hold": 10, "ride": 10, "preset": None, "vsync": False, "log": "l.log"})
        self.assertNotIn("-perfSpots", args)
        self.assertIn("-perf", args)

    def test_the_player_gets_the_spots_the_size_and_a_clear_noon(self):
        args = call("playerArgs", {"pack": "vail", "packs": "P", "out": "o.json", "spotFiles": ["a/spot.json", "b/spot.json"],
                                   "size": "1920x1080", "hold": 10, "ride": 10, "preset": "low", "vsync": False, "log": "l.log"})
        text = " ".join(args)
        for want in ["-pack vail", "-perf o.json", "-perfSpots a/spot.json;b/spot.json", "-perfPreset low", "-weather clear", "-time 12",
                     "-screen-width 1920 -screen-height 1080 -screen-fullscreen 0", "-mute"]:
            self.assertIn(want, text)
        self.assertNotIn("-vsync", args)
        self.assertNotIn("-perfAblate", args)

    def test_ablate_asks_the_player_for_the_ablation(self):
        args = call("playerArgs", {"pack": "vail", "packs": "P", "out": "o.json", "spotFiles": ["a/spot.json"], "size": "1920x1080",
                                   "hold": 10, "ride": 10, "ablate": True, "log": "l.log"})
        self.assertIn("-perfAblate", args)

    def test_terms_asks_the_player_for_the_terrain_terms(self):
        base = {"pack": "vail", "packs": "P", "out": "o.json", "spotFiles": ["a/spot.json"], "size": "1920x1080", "hold": 10, "ride": 10,
                "log": "l.log"}
        self.assertIn("-perfTerms", call("playerArgs", {**base, "terms": True}))
        self.assertNotIn("-perfTerms", call("playerArgs", base))

    def test_check_prints_each_views_terms(self):
        timed = row(terms=[term("(shipped)", 8), term("snow bump normal", 7), term("(shipped)", 8)])
        got = self.run_check(report(views=[timed]))
        self.assertEqual(got.returncode, 0, got.stdout + got.stderr)
        self.assertIn("terrain shader terms", got.stdout)
        self.assertIn("GPU   1.00 ms saved (7.00 against 8.00, drift 0.00)  frame   1.00 ms  snow bump normal", got.stdout)

    def test_check_prints_each_views_ablation(self):
        ablated = row(ablation=[window("(all drawn)", 8, 900, 1500000), window("Terrain", 5, 600, 500000)])
        got = self.run_check(report(views=[ablated]))
        self.assertEqual(got.returncode, 0, got.stdout + got.stderr)
        self.assertIn("all drawn GPU 8.00 ms", got.stdout)
        self.assertIn("GPU   3.00 ms  frame   3.00 ms    300 calls   1.00 M tris  Terrain", got.stdout)


class PcLoadTests(unittest.TestCase):
    """The game is process 7; 8 works hard, 9 idles."""
    SAMPLES = [{"at": at, "cpu": [[7, 15], [8, cpu], [9, 0.4]], "gpu": [[7, 90], [7, 12], [8, 2]]} for at, cpu in ((1000, 2), (5000, 30))]

    def test_the_total_holds_the_game_and_the_count_does_not(self):
        got = pc("addPcLoad", report(views=[row(fromMs=100, toMs=500), row(fromMs=4000, toMs=4500)], ride=[row("ride", "stand")]), self.SAMPLES, 7)
        self.assertEqual(got["pc"], {"samples": 2, "cpuPct": 31, "gpuPct": 92, "heavy": 1})
        self.assertEqual([v["pc"]["heavy"] for v in got["views"]], [0, 1], "each row by the sample just after its own window")
        self.assertNotIn("pc", got["ride"][0], "a report from before the window's times")

    def test_a_heavy_gpu_alone_counts_and_a_share_is_at_most_all_of_it(self):
        got = pc("load", [{"at": 1, "cpu": [], "gpu": [[8, 146]]}], 7)
        self.assertEqual(got, {"samples": 1, "cpuPct": 0, "gpuPct": 100, "heavy": 1})

    def test_the_line_says_quiet_busy_or_not_recorded(self):
        quiet = {"samples": 3, "cpuPct": 21, "gpuPct": 95, "heavy": 0}
        self.assertEqual(pc("pcLine", {"pc": quiet}), "PC QUIET: 0 other heavy programs, total CPU 21%, GPU 95% (3 samples)")
        self.assertIn("PC BUSY: 2 other heavy programs", pc("pcLine", {"pc": {**quiet, "heavy": 2}}))
        self.assertEqual(pc("pcLine", report()), "PC load: not recorded")
        self.assertNotIn("pc", pc("addPcLoad", report(), [], 7), "nothing sampled")


class MarkTests(unittest.TestCase):
    MARKS = {"frames": 300, "over33": 1, "worstMs": 61.2, "ranMeasured": True,
             "slow": [{"atS": 1.25, "ms": 61.2, "ranMs": 7.5, "parts": [{"part": "PostLateUpdate.FinishFrameRendering", "ms": 55, "ranMs": 1.5, "usualMs": 2}]}],
             "parts": [{"part": "shrubs", "medianMs": 0.1, "p99Ms": 0.2, "maxMs": 0.6}]}

    def test_a_slow_frame_prints_what_ran_in_it(self):
        text = "\n".join(call("markLines", row(marks=self.MARKS)))
        self.assertIn("worst 61.2 ms, over 33 ms 1", text)
        self.assertIn("61.2 ms, ran 7.5 at 1.25 s: PostLateUpdate.FinishFrameRendering 55.0, ran 1.5 (usual 2.0)", text)
        self.assertIn("shrubs 0.6/0.2/0.1", text)
        self.assertNotIn("ran", "\n".join(call("markLines", row(marks={**self.MARKS, "ranMeasured": False}))).replace("main thread", ""))

    def test_a_row_without_marks_prints_none(self):
        self.assertEqual(call("markLines", row()), [])
        self.assertEqual(call("markLines", row(marks={"frames": 0, "slow": [], "parts": []})), [])

    def test_marks_asks_the_player_for_them(self):
        base = {"pack": "vail", "packs": "P", "out": "o.json", "spotFiles": [], "size": "1920x1080", "hold": 3, "ride": 3, "log": "l.log"}
        self.assertIn("-perfMarks", call("playerArgs", {**base, "marks": True}))
        self.assertNotIn("-perfMarks", call("playerArgs", base))

    def test_ao_goes_on_to_the_player(self):
        base = {"pack": "vail", "packs": "P", "out": "o.json", "spotFiles": [], "size": "1920x1080", "hold": 3, "ride": 3, "log": "l.log"}
        with_ao = call("playerArgs", {**base, "ao": "off"})
        self.assertEqual(with_ao[with_ao.index("-ao") + 1], "off")
        self.assertNotIn("-ao", call("playerArgs", base))

    def test_a_weather_replaces_the_clear_sky(self):
        base = {"pack": "vail", "packs": "P", "out": "o.json", "spotFiles": [], "size": "1920x1080", "hold": 3, "ride": 3, "log": "l.log"}
        args = call("playerArgs", {**base, "weather": "sunnysnow"})
        self.assertEqual((args.count("-weather"), args[args.index("-weather") + 1]), (1, "sunnysnow"))


if __name__ == "__main__":
    unittest.main()
