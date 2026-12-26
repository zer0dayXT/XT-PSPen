"""Reversible zoom, tilt and rotation probes on a visually identified paused view."""
import argparse
import json
import numpy as np
from pilot import ROOT,setup
from device import Video,guard
from trial import Trial,append


def pose(anchors, frame):
    shift,conf=anchors.locate(frame,radius=150)
    good=conf>.72
    if good.sum()<4:
        raise RuntimeError("Too few reference objects to identify pose")
    xy=anchors.xy[good]
    A=np.column_stack(((xy-xy.mean(axis=0))/500,np.ones(len(xy))))
    if np.linalg.cond(A)>16:
        raise RuntimeError("Landmarks nearly collinear")
    coef=np.linalg.lstsq(A,shift[good],rcond=None)[0]
    residual=np.linalg.norm(A@coef-shift[good],axis=1)
    J=np.eye(2)+coef[:2].T/500
    return dict(scale=np.sqrt(abs(np.linalg.det(J))),angle=np.degrees(np.arctan2(J[1,0]-J[0,1],J.trace())),
        aspect=np.linalg.norm(J[:,1])/np.linalg.norm(J[:,0]),
        rms=np.sqrt(np.mean(np.sum(shift[good]**2,axis=1))),
        fit_max=residual.max(),count=int(good.sum()),matrix=J.tolist())


def probe(video,anchors,lab,axis,ms,n=5):
    controls={"zoom":(("R2",(0,0)),("L2",(0,0))),
              "horizontal":(("right",(.4,0)),("right",(-.4,0))),
              "vertical":(("right",(0,.4)),("right",(0,-.4)))}
    for number in range(1,n+1):
        baseline=pose(anchors,guard(video))
        if baseline["rms"]>5.5:
            raise RuntimeError("Probe did not start at reference pose")
        for i,(control,xy) in enumerate(controls[axis]):
            row=lab.run(video,xy,ms,control,number,"probe-"+axis if not i else "undo-"+axis,anchors=anchors)
            end=pose(anchors,guard(video))
            print(axis,"state",end,flush=True)
            append(lab.path/"poses.csv",dict(id=row["id"],axis=axis,leg=i,**end))
            if end["rms"]<5.5:
                break
        if end["rms"]>5.5:
            raise RuntimeError("Opposite input did not restore the landmark constellation")


if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("axis",choices=["zoom","horizontal","vertical"])
    p.add_argument("--config",default=ROOT/"sol_c.json",type=type(ROOT))
    p.add_argument("--out",default=ROOT/"data",type=type(ROOT))
    p.add_argument("--ms",default=60,type=int)
    p.add_argument("--repeats",default=5,type=int)
    p.add_argument("--resume-offset",action="store_true")
    args=p.parse_args()
    cfg=json.loads(args.config.read_text())
    with Video() as video:
        anchor=setup(video,cfg,args.out,args.resume_offset)
        probe(video,anchor,Trial(args.out,cfg["view"],cfg["state"]),args.axis,args.ms,args.repeats)
