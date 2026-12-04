"""Compare host coin snapshots with each client's received and rendered positions.

Usage: python Tools/CheckCoinMotionTrace.py Temp/AiOnlineTests/<run>
Requires a NICO_DRAW_AI_TEST build; never changes gameplay or test results.
"""
import base64
import json
from pathlib import Path
import re
import struct
import sys


def check(folder):
    folder = Path(folder)
    packet_pattern = re.compile(r"\[PICO COIN MOTION (SEND|RECEIVE)\] sequence=(\d+) data=(\S+)")
    render_pattern = re.compile(r"\[PICO COIN MOTION RENDER\] sequence=(\d+) key=(\d+) x=([\d.-]+) y=([\d.-]+)")
    host = (folder / "client-1-unity.log").read_text(encoding="utf-8-sig", errors="replace")
    packets = set()
    positions = {}
    for direction, sequence, encoded in packet_pattern.findall(host):
        if direction != "SEND":
            continue
        sequence = int(sequence)
        packets.add((sequence, encoded))
        data = base64.b64decode(encoded, validate=True)
        assert len(data) <= 400 and len(data) % 10 == 0
        for key, x, y, rotation in struct.iter_unpack("<Ihhh", data):
            positions[sequence, key] = (x / 100, y / 100)
    assert packets, "Host did not record any coin positions"
    summary = {"hostSampledPackets": len(packets), "clients": []}
    for client in range(2, 5):
        log = (folder / f"client-{client}-unity.log").read_text(encoding="utf-8-sig", errors="replace")
        received = {(int(seq), data) for kind, seq, data in packet_pattern.findall(log) if kind == "RECEIVE"}
        assert received and received <= packets, f"Client {client} received unexpected/missing host snapshots"
        errors = []
        for sequence, key, x, y in render_pattern.findall(log):
            expected = positions[int(sequence), int(key)]
            errors.append(max(abs(float(x) - expected[0]), abs(float(y) - expected[1])))
        assert errors, f"Client {client} has no rendered-position samples"
        assert max(errors) <= 0.021, f"Client {client} rendered a different coin position: {max(errors)}"
        checks = re.findall(r"\[PICO COIN MOTION CHECK\] received=(\d+) renderChecks=(\d+) overrides=(\d+)", log)
        assert checks and int(checks[-1][1]) > 100 and int(checks[-1][2]) == 0, f"Client {client} render was overwritten"
        summary["clients"].append({"slot": client - 1, "sampledPacketsReceived": len(received),
            "renderPositionSamples": len(errors), "maxPositionError": round(max(errors), 5),
            "localPositionOverrides": int(checks[-1][2])})
    (folder / "coin-motion-review.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(summary, separators=(",", ":")))


if __name__ == "__main__":
    for path in sys.argv[1:]:
        check(path)
