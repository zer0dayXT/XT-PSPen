"""Incremental, append-only numeric trials. All times are milliseconds."""
import csv
import json
import math
import time
import uuid
from datetime import datetime, timezone
from pathlib import Path

import cv2 as cv
import numpy as np
from device import PTR, clock, guard, pulse, map_frame
from vision import trajectory, points
from landmarks import local_fit


def append(path, row):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    new = not path.exists()
    with path.open("a", encoding="utf-8", newline="") as out:
        writer=csv.DictWriter(out,fieldnames=row.keys())
        if new:
            writer.writeheader()
        writer.writerow({k:json.dumps(v) if isinstance(v,(list,dict)) else v for k,v in row.items()})


class Trial:
    def __init__(self, path, view, state, experiment=None):
        self.path=Path(path)
        self.view=view
        self.state=state
        self.experiment=experiment or uuid.uuid4().hex[:12]

    def run(self, video, xy, ms, control="left", number=1, role="pilot", target=PTR, anchors=None):
        frame=guard(video)
        timestamp=datetime.now(timezone.utc).isoformat()
        uid=uuid.uuid4().hex[:12]
        t0,held,uncertainty=pulse(video,control,xy,ms)
        append(self.path/"inputs.csv",dict(id=uid,timestamp=timestamp,experiment=self.experiment,
            role=role,control=control,x=xy[0],y=xy[1],ms=ms,measured_ms=held,released=True))
        time.sleep(1.05)
        frames=[(t,f) for t,f in list(video.history) if t0-.11 <= t <= clock()]
        try:
            map_frame(video)
            in_map=True
        except RuntimeError:
            in_map=False
        if anchors is None:
            samples,tracks=trajectory(frames,t0,target) if frames else ([],[])
        else:
            samples,tracks=[],[]
            trace=anchors.trace(frames,t0)
            self.trace=trace
            if not trace or trace[0][0]>0:
                raise RuntimeError("Missing pre-contact video. Input release logged.")
            start=trace[0][1]
            for dt,shifts,scores in trace:
                delta=shifts-start
                valid=np.isfinite(delta).all(axis=1)
                pos=anchors.xy+start
                transform=local_fit(pos,delta,target)
                sample=dict(ms=dt,tracked=int(valid.sum()))
                if transform:
                    d,j,err=transform
                    sample.update(dx=d[0],dy=d[1],points=int(valid.sum()),geometry="local",
                        confidence=float(scores[valid].mean()/(1+err/4)),fit_errors=err,
                        scale=float(np.sqrt(abs(np.linalg.det(j+np.eye(2))))),
                        rotation_deg=float(np.degrees(np.arctan2(j[1,0]-j[0,1],2+j.trace()))),
                        transform=j.tolist())
                samples.append(sample)
                append(self.path/"landmarks.csv",dict(id=uid,ms=dt,
                    shifts=[[round(float(x),3) for x in s] if np.isfinite(s).all() else None for s in shifts],
                    confidence=scores.round(3).tolist()))
            if trace:
                tracks.append((pos[valid],(pos+delta)[valid]))
        for sample in samples:
            append(self.path/"frames.csv", dict(id=uid,ms=sample["ms"],tracked=sample["tracked"],
                dx=sample.get("dx"),dy=sample.get("dy"),votes=sample.get("points"),
                confidence=sample.get("confidence"),scale=sample.get("scale"),
                rotation_deg=sample.get("rotation_deg"),geometry=sample.get("geometry"),
                fit_errors=sample.get("fit_errors"),transform=sample.get("transform")))
        if tracks:
            for i,(before,after) in enumerate(zip(*tracks[-1])):
                append(self.path/"tracks.csv",dict(id=uid,index=i,x=before[0],y=before[1],x1=after[0],y1=after[1]))
        valid=[s for s in samples if "dx" in s and s["ms"]>=0]
        tail=valid[-4:]
        onset=settle=coast=error=distance=dx=dy=fx=fy=None
        status="lost"
        def vec(s):
            return np.array([s["dx"],s["dy"]])
        if len(tail)==4 and tail[0]["ms"]>held+250 and tail[-1]["ms"]>=held+700:
            shift=np.median([vec(s) for s in tail],axis=0)
            dx,dy=shift
            distance=np.linalg.norm(shift)
            fx,fy=np.asarray(target)+shift
            error=np.linalg.norm([fx-PTR[0],fy-PTR[1]])
            onset=next((a["ms"] for a,b in zip(valid,valid[1:]) if
                        min(np.linalg.norm(vec(a)),np.linalg.norm(vec(b)))>2),None)
            coast=np.linalg.norm(shift-vec(min(valid,key=lambda s:abs(s["ms"]-held))))
            late=[s["ms"] for s in valid if np.linalg.norm(vec(s)-shift)>max(2,distance*.02)]
            settle=max(0,max(late,default=held)-held)
            status="stable" if settle < tail[0]["ms"]-held else "unsettled"
            if status=="stable" and distance<2:
                status="stationary"
        if not in_map:
            status="guard"
        final=valid[-1] if valid else {}
        row=dict(timestamp=timestamp,experiment=self.experiment,id=uid,view=self.view,
            zoom=self.state[0],tilt=self.state[1],rotation=self.state[2],role=role,trial=number,
            control=control,stick_x=xy[0],stick_y=xy[1],magnitude=math.hypot(*xy),
            requested_ms=ms,measured_ms=round(held,3),sync_halfwidth_ms=round(uncertainty,3),
            target_x=target[0],target_y=target[1],pointer_x=PTR[0],pointer_y=PTR[1],
            onset_ms=onset,dx=dx,dy=dy,distance=distance,post_release_px=coast,settle_ms=settle,
            confidence=final.get("confidence"),final_x=fx,final_y=fy,error=error,
            scale=final.get("scale"),angle_deg=final.get("rotation_deg"),status=status,
            frames=len(frames),frame_ref=f"ram:{uid}:0-{len(frames)-1}",released=True)
        append(self.path/"trials.csv",row)
        print(uid,control,xy,ms,status, "measured",round(held,1),"shift",
              np.round([dx,dy],1) if dx is not None else "-", "points",final.get("points"),
              "scale",final.get("scale"),"angle",final.get("rotation_deg"),flush=True)
        if not in_map:
            raise RuntimeError("Paused HUD or cursor lost after pulse")
        return row
