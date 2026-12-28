"""Paired endpoint errors and on-device processing times from the numeric results."""
import csv
import numpy as np
from pathlib import Path

def report(path):
    rows=list(csv.DictReader(path.open()))
    print(path.name)
    for driver in dict.fromkeys(r['driver'] for r in rows):
        selected=[r for r in rows if r['driver']==driver]
        ref={r['angle']:float(r['miss']) for r in selected if r['method']=='original' and r['miss']}
        print(driver,sum(int(r['frames']) for r in selected if r['method']=='original'),'frames')
        for mode in ('original','orbit','neural','assisted_orbit','fusion'):
            trials=[r for r in selected if r['method']==mode]
            good=[r for r in trials if r['miss']]
            miss=[float(r['miss']) for r in good]
            improved=sum(v<ref[r['angle']] for r,v in zip(good,miss) if r['angle'] in ref)
            print('%14s %d/%d median %.2f mean %.2f worst %.2f wins %d time %.2f / %.2f ms' %
                (mode,len(good),len(trials),np.median(miss) if miss else np.nan,
                 np.mean(miss) if miss else np.nan,max(miss,default=np.nan),improved,
                 np.median([float(r['median_ms']) for r in trials]),
                 np.median([float(r['p95_ms']) for r in trials])))
if __name__=="__main__":
    for name in ('near','wide','matched'):
        report(Path(__file__).parent/'neural'/(name+'.csv'))
