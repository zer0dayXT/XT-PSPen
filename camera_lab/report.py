"""Regenerate summaries only from recorded observations, without a tablet."""
import csv
import json
from pathlib import Path
import numpy as np
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt

ROOT=Path(__file__).parent

def read(name):
    with (ROOT/"data"/(name+".csv")).open() as f:
        return list(csv.DictReader(f))

def stats(x):
    return dict(n=len(x),median=round(float(np.median(x)),2),mean=round(float(np.mean(x)),2),
                p95=round(float(np.percentile(x,95)),2),max=round(float(np.max(x)),2))

def plane(row,suffix,p):
    x,y=float(row["x"+suffix])-1480,float(row["y"+suffix])-924
    return np.array([x,y/p])/(1+(.00031+(.76-p)*.00135)*y)

def report():
    inputs=read("inputs")
    land={r["id"]:r for r in read("landings")}
    poses={"A":.76,"B":.49,"C":.49,"E-refine":.64,"G-angle":.72,"H-short":.72}
    v={r["state"]:r for r in read("validation")}
    result=dict(inputs=len(inputs),released=sum(r["released"]=="True" for r in inputs),
                missing_landings=[r["id"] for r in inputs if r["id"] not in land],
                hold_abs_error_ms=stats([abs(float(r["held"])-float(r["requested"])) for r in inputs]))
    fig,ax=plt.subplots(2,2,figsize=(11,8),layout="constrained")
    fig.suptitle("PSPen   /   Arrakis system   /   40% stick",fontsize=17)
    for state,p in poses.items():
        subset=[r for r in land.values() if r["state"]==state and r["control"]=="left"]
        if not subset: continue
        t=np.array([float(r["held"]) for r in subset])
        d=np.array([plane(r,"",p)-plane(r,"1",p) for r in subset])
        a=np.array([float(r["angle"]) for r in subset])
        ax[0,0].scatter(t,np.linalg.norm(d,axis=1),alpha=.7,label=state)
        ax[0,1].scatter(a,np.degrees(np.arctan2(d[:,1],d[:,0]))-((a+180)%360-180),alpha=.75)
    ax[0,0].legend(fontsize=8,ncols=2)
    ax[0,0].set(xlabel="Measured hold (ms)",ylabel="Travel in projected plane units",title="Measured response")
    ax[0,1].set(xlabel="Stick angle (degrees)",ylabel="Angular error (degrees)",title="Direction before compensation")
    # Use a wrapped angle for the direction plot.
    for obj in ax[0,1].collections:
        points=obj.get_offsets()
        points[:,1]=(points[:,1]+180)%360-180
        obj.set_offsets(points)
    ax[0,1].set_ylim(-18,18)
    onset=[]
    for r in read("timelines"):
        if r["id"] not in land: continue
        pulse=land[r["id"]]
        samples=np.array(json.loads(r["samples"]))
        if len(samples)<8 or samples[0,0]>0: continue
        travel=np.linalg.norm(samples[:,1:3]-samples[0,1:3],axis=1)
        moving=np.where(travel>3)[0]
        if len(moving): onset.append(samples[moving[0],0])
        if pulse["angle"]=="0" and pulse["state"] in ("A","E-refine"):
            ax[1,0].plot(samples[:,0],travel,label=pulse["held"]+" ms")
    result["first_visible_ms_from_host_call"]=stats(onset)
    ax[1,0].legend(fontsize=8)
    ax[1,0].set(title="Horizontal motion including streaming delay",xlabel="From ADB call (ms)",ylabel="Observed travel (px)")
    for name,prefix in [("initial",("E","G")),("refined",("H","J")),("reserved_J",("J",))]:
        ids=[i for i in v if i.startswith(prefix) and not i.endswith("-correction")]
        if not ids: continue
        first=[float(v[i]["error"]) for i in ids]
        last=[float(v.get(i+"-correction",v[i])["error"]) for i in ids]
        result[name]=dict(first=stats(first),final=stats(last),trims=sum(i+"-correction" in v for i in ids),
                          start_range=[min(float(v[i]["initial"]) for i in ids),max(float(v[i]["initial"]) for i in ids)])
        if name!="reserved_J":
            x=[float(v[i]["initial"]) for i in ids]
            ax[1,1].scatter(x,first,marker="x",label=name+" first")
            ax[1,1].scatter(x,last,facecolors="none",edgecolors="k" if name=="initial" else "tab:green",label=name+" final")
    ax[1,1].set(title="Independent star alignment",xlabel="Initial distance (px)",ylabel="Residual (px)")
    ax[1,1].legend(fontsize=8)
    fig.savefig(ROOT/"response.png",dpi=140)
    (ROOT/"results.json").write_text(json.dumps(result,indent=2))
    print(json.dumps(result))

if __name__=="__main__": report()
