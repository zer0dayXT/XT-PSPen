"""Fit speed per vertical pass and make numeric inputs for the C# forecast replay."""

import csv
import itertools
from pathlib import Path

import numpy as np

D = Path("artifacts/sweeps")
# Motion envelopes in source seconds checked against change traces.
# Sign follows the map features, opposite to the camera.
WINDOWS = {
    "104609": [
        (1.47, 2.25),
        (2.85, 3.54),
        (4.89, 5.56),
        (6.24, 6.84),
        (8.18, 8.78),
        (9.58, 10.19),
        (11.08, 11.71),
        (12.58, 13.20),
    ],
    "104811": [(0, 6.27), (10.63, 18.79), (23.71, 31.75), (36.17, 44.46)],
    "104919": [
        (0, 0.55),
        (1.08, 1.90),
        (3.19, 4.05),
        (4.52, 5.56),
        (6.49, 7.42),
        (7.91, 8.69),
        (9.53, 10.21),
        (12.40, 13.25),
        (15.21, 16.03),
        (17.28, 18.07),
        (19.54, 20.20),
        (22.05, 22.77),
    ],
    "105953": [
        (2.69, 11.41),
        (13.15, 22.09),
        (23.56, 31.98),
        (34.03, 42.68),
        (45.96, 54.25),
        (58.08, 66.98),
    ],
}


def tracks(key, lines, time, columns=(-100, 100, 0)):
    # Follow bright ridge crossings at a fixed column. Match mutual
    # nearest neighbors in the observed sweep direction, with no plane
    # model or speed prior. Split the track on occlusion or crowding.
    n, x, y, h, _ = lines.T
    stamp = time[n.astype(int)]
    for j, (start, end) in enumerate(WINDOWS[key]):
        direction = 1 - 2 * (j % 2)
        for col in columns:
            use = lines[
                (x == col)
                & (stamp >= start)
                & (stamp <= end)
                & (h < 23)
                & (h >= 1.35)
                & (abs(y) < 650)
            ]
            if not len(use):
                continue
            idx = np.searchsorted(use[:, 0], np.arange(int(use[0, 0]), int(use[-1, 0]) + 2))
            prev = []
            for a, b in itertools.pairwise(idx):
                frame = use[a:b]
                candidates = []
                if len(prev) and len(frame):
                    old = np.array([p[-1] for p in prev])
                    dy = (frame[None, :, 2] - old[:, None, 2]) * direction
                    # Link only with mutual agreement and similar contrast.
                    cost = np.where((dy < -0.7) | (dy > 250), 1000, abs(dy))
                    I = cost.argmin(1)
                    J = cost.argmin(0)
                    for i, k in enumerate(I):
                        if J[k] != i or cost[i, k] > 249:
                            continue
                        if abs(np.log(frame[k, 3] / old[i, 3])) > 0.9:
                            continue
                        candidates.append((i, k))
                links = {k: i for i, k in candidates}
                done = {i for i, k in candidates}
                for i, p in enumerate(prev):
                    if i not in done and len(p) >= 4:
                        yield j, np.array(p)
                prev = [(prev[links[k]] if k in links else []) + [pt] for k, pt in enumerate(frame)]
            for p in prev:
                if len(p) >= 4:
                    yield j, np.array(p)


def fit(p):
    # Minimize capped deviation from the median plane step. Identical
    # successive frames do not measure speed.
    y = p[:, 2].astype(float)
    v = abs(np.diff(y))
    use = v > 1.5
    i, j = y[:-1][use], y[1:][use]
    if len(i) < 4 or np.ptp(i) < 220:
        return None
    k = np.arange(-100, 1351, 5) * 1e-6
    x = v[use] / ((1 + i * k[:, None]) * (1 + j * k[:, None]))
    s = np.median(x, axis=1)
    err = np.abs(x - s[:, None]) / s[:, None]
    cost = np.mean(np.minimum(0.07, err), axis=1)
    idx = cost.argmin()
    return k[idx] * 1e6, s[idx], cost[idx]


def neptune(key):
    a = np.loadtxt(D / (key + ".planet.csv"), delimiter=",")
    _n, _time, x, _y, w, h, area, u, _v = a.T
    valid = (h <= 23) & (w <= 23) & (x < -286) & (area > 35) & (u > 155)
    if key == "104609":
        valid &= (abs(x + 535) < 78) & (h >= 11) & (h <= 19)
    a = a[valid]
    a = a[np.lexsort((a[:, 2], a[:, 0]))]
    return a[np.unique(a[:, 0], return_index=True)[1]]


def observations(key, time):
    if key in ["104609", "104919"]:
        a = neptune(key)
        for j, (start, end) in enumerate(WINDOWS[key]):
            t = a[(a[:, 1] >= start) & (a[:, 1] <= end)]
            if len(t):
                yield j, t[:, [0, 2, 3]]
    else:
        lines = np.load(D / (key + ".lines.npy"))
        for j, p in tracks(key, lines, time):
            if abs(p[0, 2] - p[-1, 2]) > 460:
                yield j, p[:, :3].astype(float)


def speed(t, y, k, span):
    # Average slope over a center crossing. Include repeats and skipped
    # updates here. Their time is real even when the map did not change.
    ok = abs(y) < span
    if ok.sum() < 3 or min(y[ok]) > -0.45 * span or max(y[ok]) < 0.45 * span:
        return None
    return np.polyfit(t[ok], y[ok] / (1 + k * y[ok]), 1)[0]


def gradient(key, data):
    # Freeze the pitch estimate before the last outward and return passes.
    by_pass = []
    for j in range(len(WINDOWS[key]) - 2):
        values = [fit(p) for index, p in data if index == j]
        reliable = [f[0] for f in values if f is not None and f[2] < 0.032]
        if reliable:
            by_pass.append(np.median(reliable))
    if not by_pass:
        raise ValueError(f"No usable reference in {key}")
    return round(float(np.median(by_pass)) * 1e-6, 9)


def measurements(key, data, time, flow, events, out, k):
    wide = key in ("104609", "104919")
    overhead = key in ("104609", "104811")
    span = 420 if overhead else 140
    for j, (start, end) in enumerate(WINDOWS[key]):
        fits, rates, steps = [], [], []
        direction = 1 - 2 * (j % 2)
        for no, (pass_no, p) in enumerate(data):
            if pass_no != j:
                continue
            n = p[:, 0].astype(int)
            t = time[n]
            y = p[:, 2]
            if wide:
                # A lateral camera drift can bias this independent check.
                # Preserve the measured gradient for every crossing.
                if np.ptp(y) > 450:
                    slope, intercept = np.polyfit(y, p[:, 1], 1)
                    fits.append(slope / intercept * 1e6)
                dy = np.diff(y / (1 + k * y)) * direction
                keep = (abs(y[1:]) < span) & (dy > 1.5) & (np.diff(n) == 1)
                if keep.any():
                    steps.append(np.median(dy[keep]))
            else:
                f = fit(p)
                if f is not None and f[2] < 0.032:
                    fits.append(f[0])
                    steps.append(f[1])
            rate = speed(t, y, k, span)
            if rate is not None and rate * direction > 0:
                rates.append(abs(rate))
            # The forecast comparison includes all long continuous paths.
            # Do not gate these on agreement with a fitted speed.
            for frame, ts, pos in zip(n, t, y):
                events.writerow([key, j + 1, no, frame, ts, round(pos, 4), k])
        crop = flow[(time[flow[:, 0].astype(int)] >= start) & (time[flow[:, 0].astype(int)] <= end)]
        moving = crop[(direction * crop[:, 4] > 4) & (abs(crop[:, 3]) < abs(crop[:, 4]))]
        end_gap = WINDOWS[key][j + 1][0] - end if j + 1 < len(WINDOWS[key]) else None

        def med(z, precision=1):
            return round(float(np.median(z)), precision) if len(z) else ""

        out.writerow(
            [
                key,
                j + 1,
                "check" if j >= len(WINDOWS[key]) - 2 else "fit",
                start,
                end,
                round(end_gap, 2) if end_gap else "",
                "down" if direction > 0 else "up",
                len(moving),
                len(fits),
                med(fits),
                med(steps, 2),
                len(rates),
                med(rates),
            ]
        )


def main():
    times = {
        key: np.r_[0, np.loadtxt(D / (key + ".csv"), delimiter=",", skiprows=1, usecols=1)]
        for key in WINDOWS
    }
    data = {key: list(observations(key, times[key])) for key in WINDOWS}
    overhead = gradient("104811", data["104811"])
    steep = gradient("105953", data["105953"])
    print("Gradients", overhead, steep)
    with (
        (D / "passes.csv").open("w", newline="") as out,
        (D / "observations.csv").open("w", newline="") as events,
    ):
        w = csv.writer(out, lineterminator="\n")
        w.writerow(
            [
                "clip",
                "pass",
                "split",
                "start_s",
                "end_s",
                "gap_s",
                "image_motion",
                "vertical_matches",
                "fits",
                "k_per_million",
                "center_step_px",
                "crossings",
                "center_px_s",
            ]
        )
        e = csv.writer(events, lineterminator="\n")
        e.writerow(["clip", "pass", "track", "frame", "time", "y", "k"])
        for key in WINDOWS:
            k = overhead if key in ("104609", "104811") else steep
            measurements(key, data[key], times[key], np.load(D / (key + ".npy")), e, w, k)
            print(key, len(times[key]))


if __name__ == "__main__":
    main()
