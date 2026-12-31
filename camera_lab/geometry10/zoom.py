"""Measure the PS5b Sol clip without writing any frames. Run from repo root."""
import argparse
import csv
from pathlib import Path

import av
import cv2 as cv
import numpy as np


# Wide-view axis ratios from the existing C# orbit fit. Exclude the
# player's tilt changes between groups and separate light-trigger sweeps.
GROUPS = [(0, 18, .97), (60, 76, .34), (203, 217, .76),
          (229, 242, .61), (253, 260, .40)]
SLOW = [(19.25, 25.44), (27.64, 34.26), (37.70, 43), (45.76, 53.35),
        (104.20, 112.13), (119.79, 126.01), (149.82, 164.78), (168.30, 177.44),
        (180.51, 192.04), (262.36, 271.65), (273.51, 282.17),
        (284.55, 292.58), (294.26, 305.45)]


def radial_motion(prev, frame):
    if cv.absdiff(prev, frame).mean() <= .1:
        return 0, 0
    points = cv.goodFeaturesToTrack(prev, 210, .0009, 8, blockSize=5)
    if points is None:
        return 0, 0
    p = points[:, 0, :]
    q, status, err = cv.calcOpticalFlowPyrLK(prev, frame, p, None, winSize=(19, 19), maxLevel=2)
    a, d = p - [314, 191], q - p
    use = ((status[:, 0] > 0) & (err[:, 0] < 19) & (np.sum(a*a, axis=1) > 26**2)
           & (np.sum(d*d, axis=1) > .25**2))
    if use.sum() < 4:
        return 0, 0
    a, d = a[use], d[use]
    return len(a), np.median(np.sum(a*d, axis=1) / np.sum(a*a, axis=1))


def scan(path, output):
    cv.setNumThreads(1)
    with av.open(str(path)) as clip, output.open('w', newline='') as dest:
        video = clip.streams.video[0]
        video.codec_context.thread_type = 'AUTO'
        video.codec_context.thread_count = 8
        writer = csv.writer(dest)
        writer.writerow(['t', 'mad', 'sun', 'n', 'rad'])
        prev, count, radial = None, 0, 0
        for i, frame in enumerate(clip.decode(video)):
            if (frame.width, frame.height, frame.format.name) != (3840, 2160, 'yuv420p'):
                raise ValueError('Expected the original PS5b UHD recording')
            luma = np.frombuffer(frame.planes[0], np.uint8).reshape(2160, -1)[:, :3840]
            roi = cv.resize(luma, (768, 432), interpolation=cv.INTER_AREA)[25:408, 70:600].copy()
            roi[258:, 355:] = 25  # tooltip
            change = 0 if prev is None else cv.absdiff(roi, prev).mean()
            if i % 2 == 0:
                if i:
                    count, radial = radial_motion(reference, roi)
                reference = roi
            writer.writerow([frame.time, round(change, 5), (roi > 164).sum(), count, round(radial, 5)])
            prev = roi


def report(rows, out):
    t, mad, bright, n, radial = (rows[key] for key in ('t', 'mad', 'sun', 'n', 'rad'))
    moving = ((abs(radial) > .002) & (n > 15)) | (mad > 1.3)
    interval = np.median(np.diff(t))
    with out.open('w', newline='') as file:
        w = csv.writer(file)
        w.writerow(['pitch_ratio', 'start_s', 'last_active_s', 'direction', 'visible_ms'])
        for lo, hi, pitch in GROUPS:
            samples = np.flatnonzero(moving & (t > lo) & (t < hi))
            times = {'in': [], 'out': []}
            for g in np.split(samples, np.flatnonzero(np.diff(samples) > 9) + 1):
                if len(g) < 3:
                    continue
                a, b = g[0], g[-1]
                delta = bright[b+4] - bright[a-4]
                if abs(delta) < 60000:
                    continue
                direction = 'in' if delta > 0 else 'out'
                ms = round(1000 * (t[b] - t[a] + interval))
                w.writerow([pitch, t[a], t[b], direction, ms])
                times[direction].append(ms)
            print(pitch, 'visible ms', times, 'medians', *(np.median(v) for v in times.values()))
    # Sum only independent two-frame intervals. This describes apparent
    # radial motion, not world magnification. Fast sweeps exceed LK's range.
    for lo, hi in SLOW:
        use = (t >= lo) & (t <= hi) & (np.arange(len(t)) % 2 == 0) & (n >= 15)
        log_scale = np.log1p(np.clip(radial[use], -.6, 1)).sum()
        print(lo, hi, 'apparent log change', round(log_scale, 3))


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--metrics', type=Path, default=Path('artifacts/ps5b-metrics.csv'))
    parser.add_argument('--reuse', action='store_true')
    parser.add_argument('--output', type=Path, default=Path('artifacts/ps5b-full.csv'))
    args = parser.parse_args()
    if not args.reuse:
        source, = Path('PS5b').rglob('*144439.webm')
        args.metrics.parent.mkdir(exist_ok=True, parents=True)
        scan(source, args.metrics)
    report(np.genfromtxt(args.metrics, delimiter=',', names=True), args.output)
