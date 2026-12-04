"""Batch-record actual four-client clears; never publish failed runs as clears.

Uses the existing test runner and its AI-build-only in-game frame recorder.
No UI automation, time scaling, save edits, or gameplay state changes.
"""
import argparse
import datetime as dt
import json
from pathlib import Path
import shutil
import subprocess
import time

ROOT = Path(__file__).resolve().parents[1]
STAGES = ["1-1", "1-2", "2-2", "2-3", "3-3", "4-1", "4-2", "4-3", "5-2",
          "6-3", "9-2", "10-2", "10-3", "11-3", "12-1", "12-2", "12-3", "13-1", "14-2"]
TIMEOUTS = {"1-1": 3, "1-2": 5, "4-3": 5, "10-2": 4, "11-3": 5, "12-2": 4}
HIDDEN = 0x08000000
AUDIO_POLICY = "host-se-only"


def read_json(path):
    try:
        return json.loads(path.read_text(encoding="utf-8-sig"))
    except (OSError, ValueError):
        return None


def index_write(output, results):
    index = {"updated": dt.datetime.now().isoformat(timespec="seconds"),
             "scope": "19 previously cleared stages; four separate local Direct TCP clients",
             "capture": "Actual gameplay, original speed, 30 fps H.264; host SE only, BGM muted", "results": results}
    temporary = output / "index.json.tmp"
    temporary.write_text(json.dumps(index, ensure_ascii=False, indent=2), encoding="utf-8")
    temporary.replace(output / "index.json")
    lines = ["# NICO DRAW AI clear recordings", "",
             "Four separate local Direct TCP clients. Actual gameplay at original speed; no gameplay skipped.",
             "30 fps H.264 MP4. BGM muted; sound effects from one host AudioListener only.",
             "Clear arrivals are checked against all four original client logs.",
             "A clear does not imply four survivors or a clean network/physics regression result.", "",
             "| Stage | Clear recorded | Video | Test result |", "|---|---|---|---|"]
    for stage in STAGES:
        row = results.get(stage, {})
        status = 'YES' if row.get('cleared') else ('NOT RECORDED' if row.get('audioPolicy') == AUDIO_POLICY else 'pending')
        lines.append(f"| {stage} | {status} | "
                     f"{row.get('video', '')} | {row.get('testResult', '')} |")
    (output / "README.md").write_text("\n".join(lines) + "\n", encoding="utf-8")


def record_attempt(stage, attempt, args):
    stamp = dt.datetime.now().strftime("%Y%m%d-%H%M%S")
    destination = args.output / "attempts" / f"{stage}_{stamp}_{attempt}"
    destination.mkdir(parents=True)
    video = destination / "gameplay.mp4"
    previous = set((ROOT / "Temp/AiOnlineTests").glob("*"))
    command = ["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File",
               str(ROOT / "Tools/RunAiOnlineTest.ps1"), "-GameExe", str(args.game.resolve()),
               "-Stage", stage, "-Players", "4", "-Transport", "Direct", "-Port", str(args.port),
               "-TimeoutMinutes", str(TIMEOUTS.get(stage, 3)), "-UseStageTimeLimit",
               "-VideoFile", str(video), "-VideoFfmpeg", str(args.ffmpeg.resolve())]
    print(f"RECORDING {stage} attempt={attempt} output={destination.name}", flush=True)
    with (destination / "runner.log").open("wb") as log:
        runner = subprocess.Popen(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, creationflags=HIDDEN)
        try:
            runner.wait(timeout=(TIMEOUTS.get(stage, 3) + 2) * 60)
        except subprocess.TimeoutExpired:
            runner.terminate()
            raise RuntimeError("Test runner exceeded its cleanup deadline.")
    directories = set((ROOT / "Temp/AiOnlineTests").glob("*")) - previous
    if len(directories) != 1:
        raise RuntimeError(f"Expected one test directory, got {len(directories)}.")
    source = next(iter(directories))
    summary = read_json(source / "report.json") or {}
    logs = sorted(source.glob("client-*-unity.log"))
    cleared = len(summary.get("clients", [])) == 4 and len(logs) == 4 and all(
        "observed stage clear." in p.read_text(encoding="utf-8-sig", errors="replace") for p in logs)
    for filename in ["report.json", "report.md"]:
        if (source / filename).is_file():
            shutil.copy2(source / filename, destination / filename)
    valid = False
    audio_valid = False
    recording = read_json(Path(str(video) + ".done")) or {}
    if video.is_file() and Path(str(video) + ".done").is_file():
        validation = subprocess.run([str(args.ffmpeg), "-v", "error", "-i", str(video),
                                    "-vf", "fps=1,scale=160:90", "-f", "framemd5", "-"],
                                    stdout=subprocess.PIPE, stderr=subprocess.PIPE, creationflags=HIDDEN)
        hashes = {line.rsplit(b",", 1)[-1].strip() for line in validation.stdout.splitlines()
                  if line and not line.startswith(b"#")}
        valid = validation.returncode == 0 and not validation.stderr.strip() and len(hashes) >= 3
        (destination / "decode-check.txt").write_bytes(validation.stderr or b"All frames decoded successfully.\n")
        information = subprocess.run([str(args.ffmpeg), "-hide_banner", "-i", str(video)],
                                     capture_output=True, creationflags=HIDDEN)
        audio_valid = (b"Audio: aac" in information.stderr
                       and recording.get("audioNonZeroSamples", 0) > 0
                       and recording.get("bgmMuted") is True
                       and recording.get("audioSource") == "host-audio-listener")
    result = {"cleared": cleared and valid and audio_valid, "testResult": summary.get("result", "NO REPORT"),
              "runId": source.name, "attempt": str(destination.relative_to(args.output)),
              "seconds": summary.get("clearTimeSeconds"), "videoValid": valid,
              "networkDesync": summary.get("networkDesync"), "deaths": summary.get("deaths"),
              "retries": summary.get("retries"), "exceptions": summary.get("exceptions"),
              "audioValid": audio_valid, "audioPolicy": AUDIO_POLICY,
              "audioNonZeroSamples": recording.get("audioNonZeroSamples", 0)}
    if result["cleared"]:
        published = args.output / f"{stage}_4P_CLEAR.mp4"
        shutil.copy2(video, published)
        result["video"] = published.name
        previews = args.output / "previews"
        previews.mkdir(exist_ok=True)
        subprocess.run([str(args.ffmpeg), "-v", "error", "-y", "-sseof", "-1", "-i", str(published),
                        "-vf", "scale=640:-2", "-frames:v", "1", str(previews / f"{stage}.jpg")],
                       stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, creationflags=HIDDEN, check=True)
    (destination / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(f"FINISHED {stage} clear={cleared} test={result['testResult']} validVideo={valid} validAudio={audio_valid}", flush=True)
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=Path(r"D:\04_tiktok_game\NICODROW\AI_CLEAR"))
    parser.add_argument("--game", type=Path, default=ROOT / ".tmp/release-candidate-unity/Builds/NICO DRAW AI Test/NICO DRAW.exe")
    parser.add_argument("--ffmpeg", type=Path, default=ROOT / "Tools/TrailerVideoVendor/imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v9.0.2.exe")
    parser.add_argument("--stages", nargs="+", default=STAGES, choices=STAGES)
    parser.add_argument("--attempts", type=int, default=1)
    parser.add_argument("--port", type=int, default=18961)
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    results = (read_json(args.output / "index.json") or {}).get("results", {})
    for stage in args.stages:
        previous = results.get(stage, {})
        if (previous.get("cleared") and previous.get("audioPolicy") == AUDIO_POLICY
                and (args.output / previous.get("video", "missing")).is_file()):
            print(f"SKIP {stage}: verified recording already exists", flush=True)
            continue
        for attempt in range(1, args.attempts + 1):
            try:
                results[stage] = record_attempt(stage, attempt, args)
            except Exception as error:
                results[stage] = {"cleared": False, "error": str(error)}
                print(f"ERROR {stage}: {error}", flush=True)
            index_write(args.output, results)
            if results[stage].get("cleared"):
                break
            time.sleep(2)
    print(f"TOTAL {sum(bool(r.get('cleared')) for r in results.values())}/{len(STAGES)}", flush=True)


if __name__ == "__main__":
    main()
