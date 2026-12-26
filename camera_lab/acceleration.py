"""Reproduce the acceleration comparison offline using numeric traces only."""
import csv
import json
from pathlib import Path
import numpy as np
from scipy.optimize import least_squares
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt

ROOT = Path(__file__).parent
OUT = ROOT / "test4"
POSES = {"A": .76, "B": .49, "E-refine": .64, "K3": .57, "Sol": .76, "SolNear": .76, "SolTilt": .90}


def rows(folder, name):
    with (ROOT / folder / (name + ".csv")).open() as f:
        return {r["id"]: r for r in csv.DictReader(f)}


def travel(t, a, speed):
    rise = np.clip(t, 0, speed / a)
    return .5 * a * rise**2 + speed * np.maximum(0, t - speed / a)


def analyse():
    data = []
    fig, axes = plt.subplots(1, 2, figsize=(11,4.6), layout="constrained")
    for folder in ("data", "test3", "test4"):
        inputs = rows(folder, "inputs")
        land = rows(folder, "landings")
        for key, record in rows(folder, "timelines").items():
            cmd = inputs[key]
            state = cmd["state"]
            held = int(cmd["held"])
            angle = float(cmd["angle"])
            sol = state.startswith("Sol")
            axis = angle % 90 == 0
            if cmd["control"] != "left" or key not in land: continue
            if folder != "test4" and (state not in POSES or not axis or held < 400): continue
            if held < (110 if sol else 400): continue
            pitch = POSES.get(state, .36)
            a = np.array(json.loads(record["samples"]))
            t = a[:,0] / 1000
            q = a[:,1:3] - [1480,924]
            xy = (q/[1,pitch])/(1+(.00031+(.76-pitch)*.00135)*q[:,1:])
            d = np.linalg.norm(np.median(xy[t<.1],axis=0)-xy,axis=1)
            if d[-1]<10: continue
            if folder == "test4":
                # First visible change in the thumb rim versus the original frame.
                contrast = a[:,5]-a[:,6]
                change = abs(contrast-np.median(contrast[:8]))
                edges = np.flatnonzero((change>np.percentile(change,95)*.5)&(t>.1)&(t<held/1000+.38))
                if not len(edges): continue
                start = t[edges[0]]
            else:
                start = .21
            valid = (t<start+held/1000+(.065 if sol else .076)) & (d>1)
            if valid.sum()<5: continue
            # Fit only the moving part. Do not infer a maximum from short holds.
            guess = [start+.08,27500,3800] if sol else [start+.09,820,570]
            fit = least_squares(lambda x: travel(t[valid]-x[0],x[1],x[2])-d[valid],
                                guess,bounds=([start-.05,100,120],[start+.19,90000,6000]),
                                loss="soft_l1",f_scale=6 if sol else 2,x_scale="jac")
            onset,acc,speed=fit.x
            ramp=speed/acc
            plateau=t[valid].max()-onset-ramp>.06
            fps=1/np.median(np.diff(t))
            data.append(dict(id=key,console="PS5 Pro" if sol else "PS5",system="Sol" if sol else "Arrakis",
                             pose=state,angle=angle,held=held,pitch=pitch,
                             cadence=round(fps,1),delay_ms=round(1000*(onset-start)) if folder=="test4" else "",
                             acceleration=round(acc),speed=round(speed) if plateau else "",
                             rise_ms=round(1000*ramp) if plateau else "",settled=round(d[-1],1)))
            if folder != "test4" or not axis: continue
            ax=axes[int(sol)]
            if held<(195 if sol else 900): continue
            time=t-onset
            use=(time>-.02)&(time<held/1000)
            label = f"{int(angle)}°  {held} ms"
            if sol: label = ("near " if state=="SolNear" else "wide ") + label
            ax.scatter(time[use]*1000,d[use],s=11,alpha=.6,label=label)
    with (OUT/"fits.csv").open("w", newline="") as f:
        writer=csv.DictWriter(f, fieldnames=data[0].keys())
        writer.writeheader()
        writer.writerows(data)
    for ax,title,limit,acc,speed in zip(axes,["Arrakis on PS5","Sol on PS5 Pro"],[1.15,.42],[820,27500],[570,3800]):
        t=np.linspace(0,limit,200)
        ax.plot(1000*t,travel(t,acc,speed),c="#172436",lw=1.6,label="Model")
        ax.axvline(1000*speed/acc,color="#a84618",ls="--",lw=1.3,label="Steady speed")
        ax.set(title=title,xlabel="Time since estimated motion onset (ms)",ylabel="Displacement in system plane (px)")
        ax.grid(alpha=.18)
        ax.legend(fontsize=8,frameon=False)
    fig.suptitle("PSPen    /    40% stick    /    axial travel during a hold")
    fig.savefig(OUT/"ramp.png",dpi=150)
    for state in dict.fromkeys(r['pose'] for r in data):
        vals=[r['acceleration'] for r in data if r['pose']==state and r['angle']%90==0]
        if vals: print(state,len(vals),np.median(vals),vals)


if __name__=="__main__":
    analyse()
