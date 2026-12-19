"""Run real local ASR acceptance against the public fixtures, without remote inference."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import time
import wave

parser = argparse.ArgumentParser()
parser.add_argument("--model", required=True, type=Path)
parser.add_argument("--audio", required=True, type=Path)
parser.add_argument("--output", required=True, type=Path)
args = parser.parse_args()
root = Path(__file__).resolve().parents[1]
args.output.mkdir(parents=True, exist_ok=True)
model, audio = args.model.resolve(), args.audio.resolve()
sdk = root / "samples/Sonatry.SdkExample/bin/Release/net10.0/Sonatry.SdkExample.dll"
cli = root / "apps/Sonatry.Cli/bin/Release/net10.0/Sonatry.Cli.dll"
report = {}

def run(name, command, expected=0):
    start = time.monotonic()
    result = subprocess.run(command, cwd=root, capture_output=True, text=True, timeout=180)
    (args.output / (name + ".stdout")).write_text(result.stdout)
    (args.output / (name + ".stderr")).write_text(result.stderr)
    assert result.returncode == expected, (name, result.returncode, result.stderr[-1500:])
    report[name] = {"wallSeconds": time.monotonic() - start, "exitCode": result.returncode}
    return result

def seconds(value):
    h, m, s = value.split(":")
    return int(h) * 3600 + int(m) * 60 + float(s)

for mode in ["two-sessions-cold", "two-sessions-repeat", "cancel"]:
    command = ["dotnet", str(sdk), str(model), str(audio / "jfk.wav"), str(audio / "ru.wav")]
    if mode == "cancel":
        command.append("cancel")
    result = run(mode, command)
    document = json.loads(result.stdout)
    report[mode].update({k: v for k, v in document.items() if k != "sessions"})
    sessions = document["sessions"]
    assert len({s["session"]["id"] for s in sessions}) == 2
    for index, session in enumerate(sessions):
        expected_state = "canceled" if mode == "cancel" and index == 0 else "completed"
        assert session["session"]["state"] == expected_state, session["session"]
        if expected_state == "canceled":
            continue
        language, filename = [("en", "jfk.wav"), ("ru", "ru.wav")][index]
        with wave.open(str(audio / filename)) as wav:
            duration = wav.getnframes() / wav.getframerate()
        previous = 0
        for segment in session["segments"]:
            assert segment["sessionId"] == session["session"]["id"]
            assert segment["trackId"] == language + "-file"
            assert segment["language"] == language
            start, end = seconds(segment["start"]), seconds(segment["end"])
            assert previous <= start < end <= duration + 0.001
            previous = end
            assert segment["isFinal"] and segment["revision"] == 1 and segment["speakerId"] is None
        text = " ".join(s["text"] for s in session["segments"]).lower()
        phrases = ["fellow americans", "your country", "you can do"] if language == "en" else ["древнем китае", "уникальный способ", "семья", "у власти"]
        assert all(phrase in text for phrase in phrases), (language, text)
        report[mode][language] = {"durationSeconds": duration, "text": text, "segments": len(session["segments"])}
        if language == "ru":
            reference = "в древнем китае использовали уникальный способ обозначения периодов времени каждый этап китая или каждая семья находившаяся у власти были особой династией".split()
            actual = re.findall(r"\w+", text)
            costs = list(range(len(actual) + 1))
            for i, word in enumerate(reference, 1):
                row = [i]
                for j, recognized in enumerate(actual, 1):
                    row.append(min(row[-1] + 1, costs[j] + 1, costs[j - 1] + (word != recognized)))
                costs = row
            wer = costs[-1] / len(reference)
            assert wer <= 0.35, ("Russian WER", wer)
            report[mode][language]["wordErrorRate"] = wer
    if mode == "cancel":
        assert document["cancelMs"] < 3000, document["cancelMs"]

run("cli", ["dotnet", str(cli), "transcribe", str(audio / "jfk.wav"), "--model", str(model), "--language", "en",
            "--output", str(args.output.resolve() / "cli.json")])
run("missing-model", ["dotnet", str(cli), "transcribe", str(audio / "jfk.wav"), "--model", str(model) + ".missing"], expected=1)
if Path("/usr/bin/time").exists():
    result = run("memory", ["/usr/bin/time", "-l", "dotnet", str(sdk), str(model), str(audio / "jfk.wav"), str(audio / "ru.wav")])
    match = re.search(r"(\d+)\s+maximum resident set size", result.stderr)
    if match:
        peak = int(match.group(1))
        report["memory"]["peakRssBytes"] = peak
        assert peak < 2 * 1024**3, peak
(args.output / "report.json").write_text(json.dumps(report, ensure_ascii=False, indent=2))
print(json.dumps(report, ensure_ascii=False, indent=2))
