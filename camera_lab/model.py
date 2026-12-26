"""Local empirical forward/inverse model. No predictions for unmeasured poses."""
from collections import defaultdict
import csv
import json
from pathlib import Path

import numpy as np
from device import PTR, guard
from pilot import ROOT, fingerprint


def identify_camera_state(frame, view, data=ROOT/"data"):
    """Reacquire a measured pose from landmark centroids. Reject ambiguity."""
    candidates=[]
    for path in Path(data).glob(f"{view}_*.json"):
        state=json.loads(path.read_text())
        try:
            fp=fingerprint(frame,state["anchors"])
        except ValueError:
            continue
        except RuntimeError:
            continue
        errors=np.linalg.norm(fp-np.array(state["centroids"]),axis=1)
        if np.median(errors)<3 and (errors<5).sum()>=5 and errors[0]<=5:
            candidates.append((float(np.median(errors)),path.stem.split("_")[1:]))
    if not candidates:
        raise ValueError("No matching measured camera pose")
    candidates.sort()
    if len(candidates)>1 and candidates[1][0]-candidates[0][0]<.75:
        raise ValueError("Ambiguous camera pose")
    return tuple(candidates[0][1])


def rows(path):
    with Path(path).open(encoding="utf-8") as f:
        yield from csv.DictReader(f)


def observations(data=ROOT/"data"):
    verified={r["id"] for r in rows(data/"restore.csv") if r["verified"]=="True"}
    frames=defaultdict(list)
    for f in rows(data/"frames.csv"):
        if f["geometry"]=="local" and f["transform"]:
            frames[f["id"]].append(json.loads(f["transform"]))
    for r in rows(data/"trials.csv"):
        if (r["id"] not in verified or r["status"] not in ("stable","stationary") or
            r["role"]!="train" or float(r["confidence"] or 0)<.35 or len(frames[r["id"]])<4):
            continue
        yield r,np.median(frames[r["id"]][-4:],axis=0)


def lookup_table(data=ROOT/"data",minimum=5):
    groups=defaultdict(list)
    for r,j in observations(data):
        key=tuple(r[k] for k in ("view","zoom","tilt","rotation"))+tuple(float(r[k]) for k in
              ("stick_x","stick_y","requested_ms"))
        groups[key].append((r,j))
    for key,group in groups.items():
        if len(group)<minimum:
            continue
        d=np.array([[float(r["dx"]),float(r["dy"])] for r,j in group])
        center=np.median(d,axis=0)
        yield dict(view=key[0],zoom=key[1],tilt=key[2],rotation=key[3],
                   stick_x=key[4],stick_y=key[5],duration_ms=int(key[6]),
                   n=len(group),shift=center.tolist(),jacobian=np.median([j for _,j in group],axis=0).tolist(),
                   dispersion=float(np.sqrt(np.mean(np.sum((d-center)**2,axis=1)))),
                   tracking=float(np.median([float(r["confidence"]) for r,j in group])))


def forward(command,target):
    # d(q) = d(center) + J * (q - center). Positive d moves objects to the right/down.
    return np.array(command["shift"])+np.array(command["jacobian"])@(np.array(target)-PTR)


def calculate_camera_movement(target_x,target_y,zoom,tilt,rotation,view="system",
                              data=ROOT/"data", strength=.4, allow_partial=False):
    """Display-pixel input. Returns only tested commands. Error is a training estimate."""
    q=np.array([target_x,target_y],float)
    if not (0<=target_x<2960 and 91<=target_y<1756):
        raise ValueError("Outside video viewport")
    if np.linalg.norm(q-PTR)<=1:
        return dict(stick_x=0.,stick_y=0.,duration_ms=0,expected_error_px=float(np.linalg.norm(q-PTR)),confidence=1.)
    choices=[]
    for c in lookup_table(data):
        if (c["view"],c["zoom"],c["tilt"],c["rotation"])!=(view,zoom,tilt,rotation):
            continue
        if strength is not None and abs(np.hypot(c["stick_x"],c["stick_y"])-strength)>.001:
            continue
        shift=forward(c,q)
        residual=np.linalg.norm(q-PTR+shift)
        score=float(np.hypot(residual,c["dispersion"]))
        if score>=np.linalg.norm(q-PTR):
            continue
        if not allow_partial and residual>max(6,.25*np.linalg.norm(q-PTR)):
            continue
        choices.append((score,c))
    if not choices:
        raise ValueError("Insufficient measured coverage for this target and pose")
    error,c=min(choices,key=lambda item:item[0])
    return dict(stick_x=c["stick_x"],stick_y=c["stick_y"],duration_ms=c["duration_ms"],
                expected_error_px=error,confidence=float(c["tracking"]/(1+error/10)))


def center_spen(video,x,y,anchors,lab,*,tolerance=3,corrections=2,strength=.4,
                locate=None,verified_session=False):
    """Center a numerical pen position by measuring displacement after each pulse.

    Requires a measured pose. Only use within the calibrated landmark polygon.
    Never selects the target. Returns an estimate, not an independent validation.
    """
    import cv2 as cv
    frame=guard(video)
    state=tuple(lab.state) if verified_session else identify_camera_state(frame,lab.view,lab.path)
    if state!=tuple(lab.state) or not anchors.check(frame)[0]:
        raise ValueError("Camera pose changed")
    q=np.array([x,y],float)
    hull=cv.convexHull(anchors.xy.astype(np.float32))
    if cv.pointPolygonTest(hull,tuple(q),False)<0:
        raise ValueError("Outside calibrated landmarks")
    history=[]
    for step in range(1+corrections):
        err=np.linalg.norm(q-PTR)
        if err<=tolerance:
            break
        try:
            c=calculate_camera_movement(*q,*state,lab.view,lab.path,strength,allow_partial=True)
        except ValueError:
            if not history:
                raise
            break
        if c["expected_error_px"]>err-.5:
            break
        if history and np.dot([c["stick_x"],c["stick_y"]],history[-1]["command"])<0:
            break
        vec=(c["stick_x"],c["stick_y"])
        r=lab.run(video,vec,c["duration_ms"],number=step+1,role="correction" if step else "first",target=q,anchors=anchors)
        entry=dict(id=r["id"],command=vec,ms=c["duration_ms"],estimate=r["error"],
                   expected=c["expected_error_px"],status=r["status"])
        history.append(entry)
        if locate:
            try:
                q=locate(video)
            except ValueError:
                entry["status"]="lost-target"
                break
        elif r["error"] is not None:
            q=np.array([r["final_x"],r["final_y"]])
        else:
            break
        entry.update(error=float(np.linalg.norm(q-PTR)),residual=(q-PTR).tolist())
        if r["status"]!="stable" or r["confidence"]<.4 or entry["error"]>=err-1:
            break
    return history
