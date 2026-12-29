"""Estimate full-stick render response from the existing numeric Sol flow."""
import csv
import json
from pathlib import Path
import numpy as np
from measure import D, WINDOWS

# px per distinct rendered step at center, from passes.csv
VIEWS = {"104609": (.0000664, 86.37), "104811": (.000065, 197.09),
         "104919": (.0010464, 29.18), "105953": (.001035, 28.61)}


def response(key):
    k, step = VIEWS[key]
    a = np.load(D / (key + ".npy"), mmap_mode="r")
    times = np.r_[0, np.loadtxt(D / (key + ".csv"), delimiter=",", skiprows=1)[:, 1]]
    for j, (start, _) in enumerate(WINDOWS[key]):
        if not start:
            continue  # clip begins inside an existing pass
        values = []
        first = np.searchsorted(times, start - .05)
        for frame in range(first, first + 36):
            lo, hi = np.searchsorted(a[:, 0], [frame, frame + 1])
            _, x, y, dx, dy, _, _ = a[lo:hi].T
            v = (1 - 2 * (j % 2)) * dy / ((1+k*y)*(1+k*(y+dy))) / step
            # Expected lateral expansion of a plane translating vertically.
            ok = (v > .012) & (v < 1.3) & (abs(dx-k*x*dy/(1+k*y)) < 1.6)
            values.append(np.median(v[ok]) if ok.sum() >= 4 else 0)
        values = np.array(values)
        moving = np.flatnonzero(values > .04)
        if not moving.size:
            continue
        i = moving[0]
        if i < 1 or i > 18 or np.count_nonzero(values[i:i+14]) < 11:
            continue
        # Align just before sustained motion. Preserve repeated frames in time.
        i -= 1
        tail = values[i:i+18]
        if np.median(tail[-5:]) < .8:
            continue
        t = 1000*(times[first+i:first+i+18] - times[first+i-1])
        high = np.flatnonzero(tail >= .9)
        if high.size:
            yield j+1, t[high[0]], np.interp(np.arange(0, 281, 20), np.r_[0,t],
                                            np.r_[0, np.cumsum(tail)] * (1000/59.94))


def partial():
    root = Path("camera_lab/test5")
    def rows(name):
        with (root / name).open() as source:
            return list(csv.DictReader(source))
    runs = rows("motion.csv")
    for edge, fit in zip(rows("edges.csv"), rows("braking.csv"), strict=True):
        assert edge["trial"] == fit["trial"]
        stick = np.array(json.loads(edge["samples"]))
        start = stick[stick[:, 1] > .6 * stick[:, 1].max(), 0][0]
        planet = np.array(json.loads(runs[int(edge["trial"])-1]["samples"]))
        d = planet[:, 1:] - planet[0, 1:]
        along = d @ (d[-1] / np.linalg.norm(d[-1]))
        yield np.interp(start + np.arange(0, 221, 20), planet[:, 0], along) * 1000 / float(fit["cruise_px_s"])


if __name__ == "__main__":
    print("8-20% stick", np.median(list(partial()), axis=0).round(1))
    with open("camera_lab/sweeps/onset.csv", "w", newline="") as out:
        writer = csv.writer(out, lineterminator="\n")
        writer.writerow(["clip", "pass", "to90_ms", *range(0, 281, 20)])
        for key in VIEWS:
            rows = list(response(key))
            for j, rise, curve in rows:
                writer.writerow([key, j, round(rise), *curve.round(2)])
            if rows:
                print(key, len(rows), np.median([r[1] for r in rows]),
                      np.median([r[2] for r in rows], axis=0).round(1))
            else:
                print(key, "No supported start")
