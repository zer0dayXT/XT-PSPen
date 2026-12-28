"""Replay paired controller-free Geometry 2/3 measurements on the SM-X930."""
import argparse
import csv
from pathlib import Path
import socket
import struct
import subprocess as sp
import sys
import zlib

import cv2 as cv
import numpy as np
from device import ADB, focused
from geometry_clips import read, uranus


def clips():
    # Use all 13 reference windows, including tracker rejections.
    with Path("camera_lab/geometry2/equal-pitch.csv").open() as f:
        rows = [r for r in csv.DictReader(f) if r["clip"] == "085437" and r["tracker"] == "g2"]
    windows = [(float(r["start_s"]), float(r["start_s"]) + (int(r["frames"])-1)/59.94)
               for r in rows]
    for r, raw in zip(rows, read("085437", windows)):
        assert len(raw) == int(r["frames"]), r
        a, b = [uranus(f.to_ndarray(format="bgr24")) for f in (raw[0], raw[-1])]
        assert a is not None and b is not None
        a, b = ((p[:2]-[1919.5, 1079.5])*2960/3840 for p in (a, b))
        box = np.array([a, b])*[960/2960, 600/1848]+[480, 300]
        left, top = np.maximum(0, np.floor(box.min(0)-15).astype(int))
        right, bottom = np.ceil(box.max(0)+15).astype(int)
        frames = []
        for f in raw:
            hi = np.zeros((1200, 1920, 4), np.uint8)
            hi[:, :, 3] = 255
            hi[60:1140] = cv.resize(f.to_ndarray(format="rgba"), (1920, 1080), interpolation=cv.INTER_AREA)
            hi[top*2:bottom*2, left*2:right*2] = [0, 190, 120, 255]
            frames.append(hi)
        yield r["start_s"], frames, a, b, .35


def send(listener, name, frames, tap, expected, pitch):
    payload = bytearray()
    z = zlib.compressobj(1)
    payload.extend(z.compress(struct.pack("<ifff", len(frames), *tap, pitch)))
    for hi in frames:
        payload.extend(z.compress(cv.resize(hi, (960, 600), interpolation=cv.INTER_AREA)))
        payload.extend(z.compress(hi))
    payload.extend(z.flush())
    cmd = ADB + ["shell", "am", "broadcast", "-f", "0x20", "-a", "pspen.REPLAY", "-n",
                 "com.zer0dayxt.pspen.geometrybench/.Runner"]
    with sp.Popen(cmd, stdout=sp.DEVNULL) as proc, listener.accept()[0] as s:
        s.settimeout(30)
        s.sendall(payload)
        with s.makefile("r") as f:
            for line in f:
                if line.strip() == "end":
                    return
                fields = line.strip().split(",")
                error = ""
                if (expected is not None and int(fields[2]) == len(frames)-1 and
                        float(fields[7]) >= .48 and int(fields[8]) >= 7):
                    error = f"{np.linalg.norm(np.array(fields[5:7], float)-expected):.2f}"
                yield [name, *fields, error]
        raise RuntimeError("Missing replay footer")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--hud", action="store_true", help="Check the current visible PXPlay panel only")
    args = parser.parse_args()
    w = csv.writer(sys.stdout, lineterminator="\n")
    w.writerow(["start_s", "pass", "build", "frame", "conversion_ms", "total_ms", "x", "y",
                "confidence", "support", "fine_matches", "fleet", "error_px"])
    name = "localabstract:pspen.geometry3.replay"
    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0))
        listener.listen()
        listener.settimeout(15)
        sp.run(ADB + ["reverse", name, f"tcp:{listener.getsockname()[1]}"], check=True, stdout=sp.DEVNULL)
        try:
            if args.hud:
                focused()
                png = sp.check_output(ADB + ["exec-out", "screencap", "-p"])
                raw = cv.imdecode(np.frombuffer(png, np.uint8), 1)
                hi = cv.cvtColor(cv.resize(raw, (1920, 1200), interpolation=cv.INTER_AREA), cv.COLOR_BGR2RGBA)
                w.writerows(send(listener, "panel", [hi], (0, 0), None, .76))
            else:
                for clip in clips():
                    w.writerows(send(listener, *clip))
                    sys.stdout.flush()
        finally:
            sp.run(ADB + ["reverse", "--remove", name], check=True)


if __name__ == "__main__":
    main()
