"""Sample console reference video into numeric, time-stamped flow tracks in RAM."""

import csv
from pathlib import Path

import av
import cv2 as cv
import numpy as np
from scipy import ndimage as ndi

OUT = Path("artifacts/sweeps")
SCALE = 2960 / 960
ORIGIN = np.array([479.5, 269.5], np.float32)


def luma(f):
    y = f.planes[0]
    assert y.width == 3840 and y.height == 2160 and f.format.name == "yuv420p", f.format.name
    return cv.resize(
        np.frombuffer(y, np.uint8).reshape(-1, y.line_size)[:2160, :3840],
        (960, 540),
        interpolation=cv.INTER_AREA,
    )


def points(a, b):
    # Local structure. Ignore the HUD, side column, center pointer and tooltip.
    fast = cv.FastFeatureDetector_create(7, True)
    p = fast.detect(a)
    if not p:
        return np.empty((0, 6))
    p = np.float32([(*k.pt, k.response) for k in sorted(p, key=lambda q: -q.response)[:3000]])
    x, y, _v = p.T
    valid = (
        (x > 38)
        & (x < 755)
        & (y > 41)
        & (y < 505)
        & ((x < 563) | (y < 402))
        & ((abs(x - 480) > 16) | (abs(y - 270) > 16))
    )
    p = p[valid]
    if not len(p):
        return np.empty((0, 6))
    bins = p[:, 0] // 17 + 100 * (p[:, 1] // 17)
    ids = np.sort(np.unique(bins, return_index=True)[1])[:220]
    ps = p[ids, :2].copy()
    opts = {"winSize": (19, 19), "maxLevel": 3, "criteria": (3, 16, 0.025)}
    q, st, e = cv.calcOpticalFlowPyrLK(a, b, ps, None, **opts)
    r, st2, _ = cv.calcOpticalFlowPyrLK(b, a, q, None, **opts)
    good = (
        (st[:, 0] > 0) & (st2[:, 0] > 0) & (np.linalg.norm(r - ps, axis=1) < 0.85) & (e[:, 0] < 10)
    )
    return np.column_stack(((ps - ORIGIN) * SCALE, (q - ps) * SCALE, p[ids, 2], e[:, 0]))[good]


def planet(f):
    def chroma(p):
        return np.frombuffer(p, np.uint8).reshape(-1, p.line_size)[70:1000, 225:855]

    u, v = map(chroma, f.planes[1:3])
    mask = np.uint8((u >= 139) & (v < 132))
    cnt, labels, stat, pts = cv.connectedComponentsWithStats(mask)
    for i in range(1, cnt):
        x, y, w, h, area = stat[i]
        if area < 8 or area > 650 or h < 4 or h > 34 or w < 2 or w > 42:
            continue
        region = labels[y : y + h, x : x + w] == i
        peak = u[y : y + h, x : x + w][region].max()
        if peak < 144:
            continue
        yield [
            (pts[i, 0] + 225 - 959.5) * 2960 / 1920,
            (pts[i, 1] + 70 - 539.5) * 2960 / 1920,
            w,
            h,
            area,
            peak,
            np.median(v[y : y + h, x : x + w][region]),
        ]


# Native columns around the meridian and on both sides. The flanking columns
# give additional views when the reticle occludes a central ridge.
COLUMNS = (-100, 0, 100)


def save_ridges(rows, key):
    # Subtract stationary sky and fixed reticle, then find thin bright
    # crossings. Keep position and strength only, never any video frames.
    a = np.stack(rows)
    a -= np.percentile(a, 10, axis=0).astype(np.float32)
    a = ndi.gaussian_filter1d(a, 1.0, axis=-1)
    peak = a - ndi.uniform_filter1d(a, 31, axis=-1)
    n, x, i = np.where((peak > 1.3) & (peak == ndi.maximum_filter1d(peak, 9, axis=-1)))
    ok = (i >= 3) & (i < peak.shape[-1] - 3)
    n, x, i = n[ok], x[ok], i[ok]
    l, m, r = [peak[n, x, i + d] for d in (-1, 0, 1)]
    delta = (r - l) / np.maximum(0.001, 2 * (2 * m - l - r))
    pos = (i + delta + 170 - 1079.5) * 2960 / 3840
    np.save(
        OUT / f"{key}.lines.npy",
        np.float32(np.column_stack((n, np.array(COLUMNS)[x], pos, m, a[n, x, i]))),
    )


def extract(v):
    key = v.stem[-6:]
    rows, tracks, ridges, detections = [], [], [], []
    with av.open(str(v)) as c:
        s = c.streams.video[0]
        s.codec_context.thread_count = 6
        s.codec_context.thread_type = "AUTO"
        prev = None
        for n, f in enumerate(c.decode(s)):
            cur = luma(f)
            if key in ("104609", "104919"):
                for obs in planet(f):
                    detections.append([n, f.time, *obs])
            else:
                p = f.planes[0]
                y = np.frombuffer(p, np.uint8).reshape(-1, p.line_size)[:2160, :3840]
                ridges.append(
                    np.stack(
                        [
                            cv.reduce(
                                y[170:1980, 1920 + x - 22 : 1920 + x + 22],
                                1,
                                cv.REDUCE_AVG,
                                dtype=cv.CV_32F,
                            ).ravel()
                            for x in COLUMNS
                        ]
                    )
                )
            if prev is not None:
                d = cv.absdiff(prev[44:485, 45:745], cur[44:485, 45:745])
                pairs = points(prev, cur)
                tracks.extend([[n, *p] for p in pairs])
                rows.append([n, f.time, d.mean(), np.count_nonzero(d > 8), len(pairs)])
            prev = cur
    with (OUT / f"{key}.csv").open("w", newline="") as file:
        w = csv.writer(file)
        w.writerow(["frame", "time", "change", "area", "features"])
        w.writerows(rows)
    np.save(OUT / f"{key}.npy", np.float32(tracks))
    if detections:
        np.savetxt(OUT / f"{key}.planet.csv", detections, delimiter=",", fmt="%.5f")
    if ridges:
        save_ridges(ridges, key)
    print(key, len(rows) + 1, len(tracks), flush=True)


if __name__ == "__main__":
    cv.setNumThreads(1)
    OUT.mkdir(exist_ok=True, parents=True)
    for key in ("104609", "104811", "104919", "105953"):
        extract(next(Path("PS5a").rglob("*" + key + ".webm")))
