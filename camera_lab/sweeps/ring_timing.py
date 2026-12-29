"""Link separately visible Sol rings via their reticle-crossing times.
Run from the repo root after extract.py and measure.py. No frame files.
"""
import csv
from pathlib import Path
import numpy as np
from measure import D, WINDOWS, observations

LAB = Path(__file__).parent


def read_rows(path):
    with path.open(encoding="utf-8-sig") as file:
        return list(csv.DictReader(file))


def near_center(key, time, k):
    # A track crosses the reticle row. Collapse nearby estimates from the
    # three scan strips into one event. Require at least two distinct strips.
    events = [[] for _ in WINDOWS[key]]
    for j, p in observations(key, time):
        y = p[:, 2]
        if y.min() > 0 or y.max() < 0:
            continue
        z = y / (1 + k * y)
        t = time[p[:, 0].astype(int)]
        events[j].append((np.polyfit(z, t, 1)[1], p[0, 1]))
    for raw in events:
        a = np.array(sorted(raw))
        groups = np.split(a, np.where(np.diff(a[:, 0]) > .025)[0] + 1)
        yield np.array([np.median(g[:, 0]) for g in groups if len(set(g[:, 1])) >= 2])


def bright_center(lines, time, start, end):
    # The longest bright episode near the middle is a separate, rough
    # timestamp for passing the star. Do not use the line fits to locate it.
    n, _, y, _, intensity = lines.T
    t = time[n.astype(int)]
    times = t[(t >= start) & (t <= end) & (abs(y) < 180) & (intensity >= 185)]
    best = max(np.split(times, np.where(np.diff(times) > .10)[0] + 1), key=np.ptp)
    return (best[0] + best[-1]) / 2


def fit(events, center, rings):
    # Predict both sides jointly. Search one shift near the bright crossing
    # and one scale. Offset tolerance is narrower than half a ring interval.
    offsets = center + np.arange(-.16, .161, .005)
    slopes = np.arange(.001, .01001, .00001)
    pred = offsets[:, None, None] + slopes[None, :, None] * rings
    sep = np.min(np.abs(np.diff(rings))) * slopes
    d = np.searchsorted(events, pred)
    d = np.minimum(abs(events[np.minimum(d, len(events)-1)] - pred),
                   abs(events[np.maximum(d-1, 0)] - pred))
    limit = np.minimum(.10, .45 * sep)
    score = np.minimum(1, (d / limit[None, :, None]) ** 2).sum(axis=2)
    a, b = np.unravel_index(score.argmin(), score.shape)
    keep = d[a, b] < limit[b]
    assert keep.sum() >= 8
    matched = events[np.argmin(abs(pred[a, b, keep, None] - events), axis=1)]
    assert len(set(matched)) == len(matched)
    slope, t0 = np.polyfit(rings[keep], matched, 1)
    return slope, t0, keep.sum(), np.median(abs(t0 + slope * rings[keep] - matched))


def main():
    poses = read_rows(LAB.parent / 'geometry6' / 'radii.csv')
    passes = read_rows(LAB / 'passes.csv')
    with (D / 'ring_timing.csv').open('w', newline='') as f:
        out = csv.writer(f, lineterminator='\n')
        out.writerow(['close', 'pass', 'subset', 'motion', 'bright_s', 'fit_s', 'matched',
                      'ms_per_wide_radius_px', 'median_fit_ms', 'test_within_two_frames',
                      'test_median_ms', 'test_max_ms'])
        for key, wide, stamp in [('104811','104609','5.00'), ('105953','104919','7.01')]:
            # Use the same inner six measured radii in both directions.
            selected = next(r for r in poses if r['clip'] == wide and r['time'] == stamp)
            r = np.fromstring(selected['radii'], sep=' ')[:6]
            rings = np.r_[-r[::-1], r]
            clips = [p for p in passes if p['clip'] == key]
            k = float(clips[0]['k_per_million']) * 1e-6
            time = np.r_[0, np.loadtxt(D / (key + '.csv'), delimiter=',', skiprows=1)[:, 1]]
            lines = np.load(D / (key + '.lines.npy'))
            train = []
            for j, events in enumerate(near_center(key, time, k)):
                bright = bright_center(lines, time, *WINDOWS[key][j])
                motion = clips[j]['image_motion']
                hits, test_ms, worst_ms = '', '', ''
                if clips[j]['split'] == 'fit':
                    slope, t0, count, residual = fit(events, bright, rings)
                    train.append((motion, slope, t0-bright))
                else:
                    # No refitting. Use only a bright crossing from this pass.
                    ref = np.array([(s, dt) for m, s, dt in train if m == motion])
                    slope, offset = np.median(ref, axis=0)
                    t0 = bright + offset
                    pred = t0 + rings * slope
                    distances = abs(pred[:, None] - events)
                    assert len(set(distances.argmin(axis=1))) == len(pred)
                    errors = distances.min(axis=1)
                    hits = int((errors <= 2 / 59.94).sum())
                    test_ms = round(1000 * np.median(errors), 2)
                    worst_ms = round(1000 * np.max(errors), 2)
                    count = residual = None
                out.writerow([key, j+1, clips[j]['split'], motion, round(bright,4), round(t0,4),
                              count, round(1000*slope, 4), round(1000*residual,2) if count else '',
                              hits, test_ms, worst_ms])


if __name__ == '__main__':
    main()
