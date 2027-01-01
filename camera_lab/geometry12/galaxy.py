"""Measure visible full-pressure galaxy zoom from PS5 WebM recordings in RAM."""

import argparse
import csv
from pathlib import Path

import av
import cv2 as cv
import numpy as np


cv.setNumThreads(1)
W, H = 640, 360
y, x = np.indices((H, W))
# Ignore the HUD, the clock and the region around the stationary pointer.
MASK = (
    (x > 60) & (x < 500) & (y > 30) & (y < 330)
    & ((x < 335) | (y < 190))
    & ((x - 320) ** 2 + (y - 180) ** 2 > 45 ** 2)
).astype("uint8") * 255


def radial_motion(previous, current):
    points = cv.goodFeaturesToTrack(previous, 210, .0008, 6, mask=MASK)
    if points is None:
        return np.zeros(1)
    after, valid, error = cv.calcOpticalFlowPyrLK(
        previous, current, points, None, winSize=(19, 19), maxLevel=2
    )
    good = (valid.ravel() > 0) & (error.ravel() < 16)
    if not good.any():
        return np.zeros(1)
    radial = points[good, 0] - [W / 2, H / 2]
    shift = (after - points)[good, 0]
    return (shift * radial).sum(1) / (radial * radial).sum(1)


def analyze(path):
    rows = []
    previous = None
    with av.open(str(path)) as clip:
        stream = clip.streams.video[0]
        stream.thread_type = "AUTO"
        stream.thread_count = 6
        for index, frame in enumerate(clip.decode(stream)):
            if index % 2:
                continue
            plane = frame.planes[0]
            luma = np.frombuffer(plane, np.uint8).reshape(-1, plane.line_size)
            current = cv.resize(luma[:frame.height, :frame.width], (W, H), interpolation=cv.INTER_AREA)
            if previous is not None:
                z = radial_motion(previous, current)
                rows.append([frame.time, np.median(z), np.mean(z > .002), np.mean(z < -.002)])
            previous = current
    return np.array(rows)


def intervals(data):
    t, z, outward, inward = data.T
    dt = np.median(np.diff(t))
    for sign, positive, negative in [(1, outward, inward), (-1, inward, outward)]:
        moving = np.where((z * sign > .0015) | ((positive > .22) & (positive > negative * 2)))[0]
        for run in np.split(moving, np.where(np.diff(moving) > 4)[0] + 1):
            if len(run) < 10 or run[0] == 0 or run[-1] == len(t) - 1:
                continue
            ms = 1000 * (t[run[-1]] - t[run[0]] + dt)
            if ms >= 550:
                yield sign, round(t[run[0]], 3), round(ms)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("clips", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--reuse", action="store_true", help="Reuse numeric flow data for the same clips")
    args = parser.parse_args()
    args.output.mkdir(exist_ok=True, parents=True)
    files = sorted(args.clips.rglob("*.webm"))
    if not files:
        parser.error("No WebM videos found")
    rows = []
    for path in files:
        clip = path.stem[-6:]
        cache = args.output / f"radial-{clip}.csv"
        if args.reuse and cache.exists():
            data = np.loadtxt(cache, delimiter=",")
        else:
            data = analyze(path)
            np.savetxt(cache, data, delimiter=",")
        sweeps = list(intervals(data))
        rows.extend((clip, *row) for row in sweeps)
        for direction, trigger in [(1, "R2"), (-1, "L2")]:
            times = [ms for sign, _, ms in sweeps if sign == direction]
            if times:
                print(clip, trigger, len(times), "runs, median", np.median(times), "ms", flush=True)
    with (args.output / "sweeps.csv").open("w", newline="") as output:
        writer = csv.writer(output)
        writer.writerow(["clip", "direction", "start_seconds", "visible_ms"])
        writer.writerows(rows)


if __name__ == "__main__":
    main()
