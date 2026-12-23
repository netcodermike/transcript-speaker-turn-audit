"""Verify sample output and malformed inputs with an already built project."""
import json
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parent
COMMAND = ["dotnet", str(ROOT / "bin/Release/net8.0/App.dll")]


def run(path, expected_code=0):
    result = subprocess.run([*COMMAND, str(path)], cwd=ROOT, text=True, capture_output=True, timeout=20)
    assert result.returncode == expected_code, (result.returncode, result.stdout, result.stderr)
    return json.loads(result.stdout) if expected_code == 0 else result.stderr.strip()


def variant(data, expected_code=0):
    with TemporaryDirectory() as directory:
        path = Path(directory) / "input.json"
        path.write_text(json.dumps(data), encoding="utf-8")
        return run(path, expected_code)


sample = json.loads((ROOT / "sample.json").read_text(encoding="utf-8"))
report = run(ROOT / "sample.json")
assert variant({}, 2), "Expected a clear error for missing input fields"

assert report["speechMs"] == 8500
assert report["overlapMs"] == 600
assert report["internalSilenceMs"] == 1000
assert report["handoffGapCount"] == 1
assert report["overlaps"] == [{"startMs": 2800, "endMs": 3400, "speakers": ["Narrator A", "Narrator B"]}]
assert report["handoffGaps"][0]["fromSpeakers"] == ["Narrator B"]
assert report["handoffGaps"][0]["toSpeakers"] == ["Narrator C"]
assert report["handoffGaps"][0]["durationMs"] == 800
assert {row["speaker"]: row["speakingMs"] for row in report["speakers"]} == {
    "Narrator A": 3400, "Narrator B": 2500, "Narrator C": 3200
}
segments = [{"speaker": name, "startMs": start, "endMs": end}
            for name, start, end in [("C", 10, 15), ("A", 0, 10), ("B", 5, 10), ("A", 2, 8)]]
result = variant({"segments": segments})
assert result["speechMs"] == 15 and result["overlapMs"] == 5
assert result["overlaps"] == [{"startMs": 5, "endMs": 10, "speakers": ["A", "B"]}]
assert result["internalSilenceMs"] == 0 and result["handoffGaps"] == []
assert variant({"segments": []})["speechMs"] == 0
assert "startMs" in variant({"segments": [{"speaker": "A", "startMs": 3, "endMs": 3}]}, 2)
print("Sample, edge case and invalid input checks passed.")

root = Path(__file__).resolve().parent
with TemporaryDirectory() as directory:
    path = Path(directory) / "case.json"
    data = json.loads((root / "sample.json").read_text(encoding="utf-8"))
    data.update({'segments': [{'speaker': 'a', 'startMs': 0, 'endMs': 8}, {'speaker': 'b', 'startMs': 4, 'endMs': 8}, {'speaker': 'a', 'startMs': 1, 'endMs': 10}]})
    path.write_text(json.dumps(data), encoding="utf-8")
    args = ['dotnet', 'bin/Release/net8.0/App.dll'] + [str(path)]
    actual = json.loads(subprocess.check_output(args, cwd=root, timeout=30))
    assert actual["peakSpeakers"] == 2, actual
    path.write_text("{" + json.dumps(next(iter(data))) + ":-1," + json.dumps(data)[1:], encoding="utf-8")
    duplicate = subprocess.run(args, cwd=root, capture_output=True, timeout=30)
    assert duplicate.returncode == 2 and b"Duplicate field" in duplicate.stderr, duplicate

    data.update({'segments': None})
    path.write_text(json.dumps(data), encoding="utf-8")
    bad = subprocess.run(args, cwd=root, capture_output=True, timeout=30)
    assert bad.returncode == 2 and bad.stderr and not bad.stdout, bad
print("peakSpeakers and input validation passed.")
