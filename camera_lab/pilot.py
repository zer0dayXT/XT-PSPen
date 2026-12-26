"""Guarded repeated camera sweeps. Never launches, pauses or selects anything."""
import argparse
import csv
import json
from pathlib import Path
import time
import numpy as np
from device import Video, PTR, guard, crop, clock
from landmarks import Anchors,local_fit,gray
from trial import Trial,append

ROOT=Path(__file__).parent


def fingerprint(frame, xy):
    # Sparse contrast centroids only, not a reconstruction of the templates.
    result=[]
    for i,(x,y) in enumerate(xy):
        radius=38 if not i and y>1170 else 18
        tile=gray(crop(frame,x-radius,y-radius,2*radius,2*radius)).astype(float)
        iy,ix=np.indices(tile.shape)
        weights=np.maximum(0,tile-np.median(tile)-12)**2
        if weights.sum()<100:
            raise RuntimeError(f"Missing landmark {i}")
        result.append([np.average(u,weights=weights)/n*2*radius-radius for u,n in
                       ((ix,tile.shape[1]),(iy,tile.shape[0]))])
    return np.array(result)


def setup(video, cfg, out, resume=False):
    time.sleep(.6)
    frame=guard(video)
    xy=np.array(cfg["anchors"],float)
    offset=np.zeros_like(xy)
    if isinstance(resume,list):
        offset=np.array(resume,dtype=float)
        if offset.shape!=xy.shape or not np.isfinite(offset).all() or np.max(np.abs(offset))>100:
            raise RuntimeError("Bad recovery coordinates")
    elif resume:
        with (out/"landmarks.csv").open() as f:
            row=list(csv.DictReader(f))[-1]
        offset=np.array(json.loads(row["shifts"]),dtype=float)
        if not np.isfinite(offset).all() or np.max(np.abs(offset))>100:
            raise RuntimeError("Need manual reference reacquisition")
    anchor=Anchors(frame,xy+offset)
    fp=fingerprint(frame,xy+offset)
    ref=out/("_".join([cfg["view"]]+cfg["state"])+".json")
    if ref.exists():
        old=json.loads(ref.read_text())
        if old["anchors"]!=cfg["anchors"]:
            raise RuntimeError("New anchors need a distinct state ID")
        d=np.linalg.norm(np.array(old["centroids"])-fp,axis=1)
        print("Reference centroid differences",d.round(2),flush=True)
        if np.median(d)>(3.75 if resume else 3) or d[0]>5 or (d<5).sum()<5:
            raise RuntimeError("Different camera state. Reacquire landmarks before resuming.")
    else:
        out.mkdir(parents=True,exist_ok=True)
        ref.write_text(json.dumps(dict(anchors=cfg["anchors"],centroids=fp.round(2).tolist())))
    if resume:
        anchor.xy=xy
        anchor.p=np.rint(xy*anchor.scale).astype(int)
        return anchor
    time.sleep(.35)
    ok,err,_=anchor.check(guard(video))
    if not ok:
        raise RuntimeError("Unstable reference")
    return anchor


def run_set(video, anchors, lab, xy, ms, number, role="train",target=PTR):
    ok,err,_=anchors.check(guard(video))
    if not ok:
        raise RuntimeError(f"Starting pose off by {err:.1f}px")
    result=lab.run(video,xy,ms,number=number,role=role,target=target,anchors=anchors)
    if result["status"] in ("lost","unsettled"):
        time.sleep(.55)
    restore(video,anchors,lab,xy,ms,number,result["id"])
    return result


def restore(video,anchors,lab,xy,ms,number,trial_id):
    for attempt in range(5):
        ok,err,shifts=anchors.check(guard(video))
        append(lab.path/"restore.csv",dict(id=trial_id,attempt=attempt,rms=err,verified=ok))
        print("reference RMS",round(err,2),flush=True)
        if ok:
            return
        if attempt==4:
            break
        if attempt==0 and ms:
            vec=-np.array(xy)
            duration=ms
        else:
            # Use a short low-strength trim only along the largest residual.
            shift=np.nanmedian(shifts,axis=0)
            axis=np.argmax(np.abs(shift))
            if abs(shift[axis])<2:
                break
            strength=.25 if abs(shift[axis])>=12 else .10
            vec=np.eye(2)[axis]*np.sign(shift[axis])*strength
            duration=int(np.clip(abs(shift[axis])*(5 if strength==.25 else 12)*(1.7 if axis else 1)-35,25,220))
        lab.run(video,tuple(map(float,vec)),duration,number=number,role="restore",anchors=anchors)
    raise RuntimeError("Cannot reproduce start within 5.5 px. Stopped before another trial.")


def run(cfg,out,plan,repeats,resume=False):
    lab=Trial(out,cfg["view"],cfg["state"])
    done=set()
    if (out/"trials.csv").exists() and (out/"restore.csv").exists():
        with (out/"restore.csv").open() as f:
            verified={r["id"] for r in csv.DictReader(f) if r["verified"]=="True"}
        with (out/"trials.csv").open() as f:
            for r in csv.DictReader(f):
                if (r["id"] in verified and r["view"]==lab.view and
                    [r["zoom"],r["tilt"],r["rotation"]]==lab.state and r["role"]=="train" and
                    r["status"] in ("stable","stationary") and float(r["confidence"] or 0)>.35):
                    done.add((round(float(r["stick_x"]),5),round(float(r["stick_y"]),5),
                              int(r["requested_ms"]),int(r["trial"])))
    with Video() as video:
        anchors=setup(video,cfg,out,resume)
        if resume:
            restore(video,anchors,lab,(0,0),0,0,"resume-"+lab.experiment)
        for deg,strength,ms in plan:
            xy=tuple(round(float(f(np.deg2rad(deg))*strength),5) for f in (np.cos,np.sin))
            for number in range(1,repeats+1):
                if (*xy,ms,number) in done:
                    continue
                for retry in range(3):
                    result=run_set(video,anchors,lab,xy,ms,number)
                    if result["status"] in ("stable","stationary") and (result["confidence"] or 0)>.35:
                        break
                else:
                    raise RuntimeError("Three unreliable samples in one cell")


if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("--config",type=Path,default=ROOT/"sol.json")
    p.add_argument("--out",type=Path,default=ROOT/"data")
    p.add_argument("--plan",type=json.loads,required=True,help="[[angle_deg, strength, ms], ...]")
    p.add_argument("--repeats",type=int,default=5)
    p.add_argument("--resume-offset",action="store_true")
    p.add_argument("--recover",type=json.loads,help="Offsets of visible anchors after interrupted capture")
    args=p.parse_args()
    run(json.loads(args.config.read_text()),args.out,args.plan,args.repeats,args.recover or args.resume_offset)
