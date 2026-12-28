"""Cross-view measurement on paused Sol. No game input without --pan or --adjust."""
import argparse
import csv
import time
import cv2 as cv
import numpy as np
from ai_replay import check, prepare
from device import Video, guard, clock, W, H, PTR
from preflight import timed, vec, record, DATA
from orbits import flattening
from key_trials import compare


def planet(frame):
    # Isolate the same resolved blue planet on the left across magnifications.
    # Return two thresholds to audit centroid sensitivity to the illuminated rim.
    b,g,r = cv.split(frame[290:1360,125:1380].astype(np.int16))
    def centroid(min_blue, rg, bg):
        mask = ((b>min_blue)&(b-r>rg)&(b-g>bg)).astype('uint8')
        _,_,stats,centers = cv.connectedComponentsWithStats(mask)
        ids = [i for i,(_,_,w,h,n) in enumerate(stats) if 9<=w<=116 and 10<=h<=120
               and n>85 and .52*w*h<n<.94*w*h and .57<w/h<1.38]
        if len(ids)!=1:
            raise RuntimeError(f"Expected one blue reference, found {len(ids)}")
        i = ids[0]
        x,y,w,h,n = stats[i]
        if x<12 or y<12 or x+w>mask.shape[1]-12 or y+h>mask.shape[0]-12:
            raise RuntimeError("Reference clipped")
        return centers[i]+[125,290],np.sqrt(n/np.pi)
    xy,radius = centroid(91,45,28)
    alt,other = centroid(80,38,24)
    if np.linalg.norm(xy-alt)>max(3,radius*.15) or abs(other-radius)>max(3,radius*.2):
        raise RuntimeError("Inconsistent reference")
    return xy,radius,alt


def pose(frame):
    # Use the solar disc for orbit scoring only. The game can overlay the rim.
    b,g,r = cv.split(frame.astype(np.int16))
    mask = ((r>228)&(g>175)&(r-b>60)).astype("uint8")
    _,labels,stats,_ = cv.connectedComponentsWithStats(mask)
    hits = [i for i,(x,y,w,h,n) in enumerate(stats) if 400<x<2280 and 280<y<1380
            and 34<w<320 and .63<h/w<1.42 and .43*w*h<n<.95*w*h]
    if len(hits)!=1:
        raise RuntimeError(f"Cannot identify Sol for orbit fit, candidates {len(hits)}")
    # A fleet banner sometimes splits the bright disk into separate components.
    # Retain fragments within its width and use the outer limb rather than
    # shifting the center down to the middle of the unobscured bounding box.
    x,y,w,h,_ = stats[hits[0]]
    indices = [i for i,(l,t,d,e,n) in enumerate(stats) if n>=100 and
               abs(l+d/2-x-w/2)<.47*w and abs(t+e/2-y-h/2)<.84*w]
    center,r = cv.minEnclosingCircle(cv.findNonZero(np.isin(labels,indices).astype("uint8")))
    center = np.array(center)
    if not .48*w<r<.61*w:
        raise RuntimeError("Solar limb obscured")
    ranked = flattening(frame,center)
    quality,p,_,_ = ranked[0]
    rival = max(v[0] for v in ranked if abs(v[1]-p)>.045)
    blue,radius,_ = planet(frame)
    k = .00031+(.76-p)*.00135
    def flat(q):
        return (q-PTR)/[1,p]/(1+k*(q-PTR)[1])
    scale = np.linalg.norm(flat(blue)-flat(center))
    result = dict(pitch=p,quality=quality,contrast_ratio=round(quality/max(rival,.001),3),
                  sun_x=round(center[0],2),sun_y=round(center[1],2),sun_r=round(r,2),
                  planet_x=round(blue[0],2),planet_y=round(blue[1],2),planet_r=round(radius,2),
                  separation=round(scale,2))
    print("pose", " ".join(f"{key}={value}" for key,value in result.items()),flush=True)
    return result


def require_pose(info):
    if info["quality"]<.65 or info["contrast_ratio"]<1.2:
        raise RuntimeError("Ambiguous ring geometry")


def sweep(label,angles):
    if not label.isalnum():
        raise ValueError("Provide a distinct view label")
    if (DATA/"views.csv").exists():
        with (DATA/"views.csv").open() as fp:
            if any(row["view"]==label for row in csv.DictReader(fp)):
                raise ValueError("Use a new label for a new view or repeat")
    info = pose(check())
    require_pose(info)
    record("views.csv",view=label,**info)
    pending = []
    # Keep one AVC stream for the group. Replay only after the camera is at rest.
    try:
        with Video(True) as video:
            time.sleep(.65)
            start,radius,alt = planet(check())
            for angle in angles:
                case = f"{label}_{angle}"
                duration = 320 if angle%180==90 else 210 if angle%180==0 else 265
                guard(video)
                if abs(radius/info["planet_r"]-1)>.32:
                    raise RuntimeError("Unexpected change in reference size")
                t0 = clock()
                held = timed("left",vec(angle,.16),duration)
                time.sleep(.55)
                guard(video)
                frames = [prepare(f) for t,f in list(video.frames) if .04<t-t0<duration/1000+.53]
                end,r2,alt2 = planet(check())
                move = end-start
                sensitivity = np.linalg.norm((alt2-alt)-move)
                print(case,len(frames),held,start.round(1),end.round(1),round(sensitivity,2),flush=True)
                if (abs(held-duration)>30 or not 8<=len(frames)<=100 or
                    not 6<np.linalg.norm(move)<250 or move@vec(angle,1)>=0 or
                    abs(r2/radius-1)>.3 or sensitivity>2.5):
                    raise RuntimeError("Invalid reference or pulse")
                pad = max(80,2*max(radius,r2)+30)
                lo,hi = np.rint(np.array([np.minimum(start,end)-pad,np.maximum(start,end)+pad])
                                *[960/W,600/H]).astype(int)
                lo = np.maximum(0,lo)
                for f in frames:
                    f[lo[1]:hi[1],lo[0]:hi[0]] = [0,190,120,255]
                record("reference.csv",case=case,view=label,angle=angle,requested_ms=duration,
                       held_ms=held,start_x=round(start[0],4),start_y=round(start[1],4),
                       end_x=round(end[0],4),end_y=round(end[1],4),r_start=round(radius,3),
                       r_end=round(r2,3),sensitivity=round(sensitivity,4))
                pending.append((case,frames,start-PTR,end-PTR))
                start,radius,alt = end,r2,alt2
    finally:
        for i,(case,frames,a,b) in enumerate(pending):
            compare(case,frames,a,info["pitch"],b,i+sum(map(ord,label)),compressed=True)


if __name__=="__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--view",default="")
    mode = cli.add_mutually_exclusive_group()
    mode.add_argument("--pan",nargs="+",type=int,choices=range(0,360,45))
    mode.add_argument("--adjust",choices=["up","down","L2","R2"])
    cli.add_argument("--ms",type=int,metavar="60-320",choices=range(60,321))
    args = cli.parse_args()
    if args.pan:
        if len(set(args.pan))!=len(args.pan):
            cli.error("Duplicate directions")
        sweep(args.view,args.pan)
    else:
        f = check()
        if args.adjust:
            planet(f)
            ctrl = args.adjust
            key,xy = {"up":("right",vec(270)), "down":("right",vec(90))}.get(ctrl,(ctrl,np.zeros(2)))
            if args.ms is None:
                cli.error("Specify duration")
            held = timed(key,xy,args.ms)
            record("setup.csv",ctrl=ctrl,requested=args.ms,held=held)
            time.sleep(.8)
            f = check()
        pose(f)
