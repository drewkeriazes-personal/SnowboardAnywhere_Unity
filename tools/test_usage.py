"""Tests for tools/office/usage.mjs: the cost of a hand-written transcript, read through readTranscript."""
import json
import os
import subprocess
import tempfile
import unittest

USAGE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "office", "usage.mjs")


def call(mid, at, read=0, write5m=0, output=0, tool=None):
    """One assistant record on Opus 5.5 with the given token counts and an optional tool_use block."""
    content = [{"type": "tool_use", "id": "t" + mid, "name": tool[0], "input": tool[1]}] if tool else []
    usage = {"input_tokens": 0, "cache_read_input_tokens": read, "cache_creation_input_tokens": write5m, "output_tokens": output,
             "cache_creation": {"ephemeral_5m_input_tokens": write5m, "ephemeral_1h_input_tokens": 0}}
    return {"type": "assistant", "timestamp": at, "message": {"id": mid, "model": "claude-opus-5-5", "content": content, "usage": usage}}


def read(records, counted_first=None):
    """readTranscript over the records, after another transcript (counted_first) took its API calls"""
    with tempfile.TemporaryDirectory() as d:
        files = []
        for i, recs in enumerate([counted_first, records]):
            if recs is None:
                continue
            f = os.path.join(d, f"{i}.jsonl")
            with open(f, "w", encoding="utf8") as out:
                out.write("\n".join(json.dumps(r) for r in recs))
            files.append(f.replace("\\", "/"))
        script = (f"import {{ readTranscript }} from 'file:///{USAGE.replace(os.sep, '/').lstrip('/')}';"
                  "const seen = new Set(); let t; for (const f of process.argv.slice(1)) t = readTranscript(f, seen);"
                  "console.log(JSON.stringify(t));")
        out = subprocess.run(["node", "--input-type=module", "-e", script, *files], capture_output=True, text=True, check=True)
        return json.loads(out.stdout)


class UsageTests(unittest.TestCase):
    def test_prices_match_opus(self):
        # 1M cache reads $0.20, 1M 5-minute cache writes $5 (1.25 x $4), 1M output $20
        t = read([call("a", "2026-12-15T00:00:00Z", read=1_000_000, write5m=1_000_000, output=1_000_000)])
        self.assertAlmostEqual(t["total"], 25.2)

    def test_streamed_blocks_of_one_message_count_once(self):
        recs = [call("a", "2026-12-15T00:00:00Z", output=1_000_000), call("a", "2026-12-15T00:00:01Z", output=1_000_000)]
        self.assertEqual(read(recs)["calls"], 1)
        self.assertAlmostEqual(read(recs)["total"], 20)

    def test_a_forked_session_does_not_count_its_parents_calls(self):
        parent = [call("a", "2026-12-15T00:00:00Z", output=1_000_000)]
        child = parent + [call("b", "2026-12-15T00:01:00Z", output=1_000_000)]
        self.assertEqual(read(child, counted_first=parent)["calls"], 1)

    def test_orientation_ends_at_the_first_repo_edit(self):
        recs = [call("a", "2026-12-15T00:00:00Z", output=100_000, tool=("Write", {"file_path": "C:/Users/x/AppData/Local/Temp/pr.md"})),
                call("b", "2026-12-15T00:01:00Z", output=100_000, tool=("Edit", {"file_path": "C:/Users/x/wt5/unity/X.cs"})),
                call("c", "2026-12-15T00:02:00Z", output=100_000)]
        self.assertAlmostEqual(read(recs)["orientation"], 4)  # a and b, $2 each

    def test_an_expired_cache_is_a_rebuild(self):
        recs = [call("a", "2026-12-15T00:00:00Z", write5m=100_000),
                call("b", "2026-12-15T00:01:00Z", read=100_000, write5m=1_000),
                call("c", "2026-12-15T00:20:00Z", write5m=101_000)]  # 19 minutes idle: written again
        t = read(recs)
        self.assertEqual(t["rebuilds"], 1)
        self.assertAlmostEqual(t["rebuildCost"], 101_000 * 5 / 1e6)


if __name__ == "__main__":
    unittest.main()
