"""Reproduce the two-axis fit and paired scores offline. No device access."""
from pathlib import Path
import csv
import numpy as np

def rows(name):
    with Path(__file__).with_name(name+'.csv').open() as f:
        return list(csv.DictReader(f))

samples = {'touch': [], 'X': [], 'Y': []}
for q in rows('calibration')[:63]:  # exclude rotation/tilt and return checks
    angle = np.deg2rad(float(q['angle_deg']))
    axis = float(q['deflection']) * np.array([np.cos(angle), np.sin(angle)])
    rate = np.array([float(q['dx_px']),float(q['dy_px'])]) * 1000 / float(q['actual_ms'])
    for k,u,v in zip('XY', axis, rate):
        if abs(v)>36:
            samples['touch' if q['path']=='touch' else k].append((u,np.sign(v)*np.sqrt(abs(v))))
for key, data in samples.items():
    u,v = np.array(data).T
    m,b = np.polyfit(u,v,1)
    print(key,len(u),'coefficient',round(m*m,1),'offset',round(-b/m,5))

for name in ['fixed','live']:
    paired = []
    data = rows(name)
    for mode in ('0','1'):
        group = [r for r in data if r['native']==mode]
        error = {}
        for r in group:
            key = int(r['target_x']), int(r['target_y'])
            miss = np.hypot(float(r['motion_x'])-key[0], float(r['motion_y'])-key[1])
            assert abs(float(r['miss_px'])-miss)<.02
            error[key] = float(r['miss_px'])
        assert len(error)==len(group)==12
        paired.append(error)
        values = list(error.values())
        print(name,mode,'mean, median, p90, max',np.round([np.mean(values),*np.percentile(values,[50,90,100])],2))
        if name=='live':
            print('arrivals',sum(q['outcome']=='Map arrived' for q in group),
                  'median ms',np.median([float(q['time_ms']) for q in group]))
    print('native closer',sum(paired[1][k]<e for k,e in paired[0].items()))
