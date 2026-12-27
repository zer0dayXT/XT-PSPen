"""Paused Sol, wide zoom. Track the blue planet independently of PSPen."""
from preflight import *
import json,sys


def planet(frame):
    h,w=frame.shape[:2]
    region=frame[int(.19*h):int(.44*h),int(.15*w):int(.76*w)]
    b,g,r=cv.split(region.astype(np.int16))
    m=(b>91)&(b-r>45)&(b-g>28)
    _,_,stat,c=cv.connectedComponentsWithStats(m.astype(np.uint8))
    found=[j for j in range(1,len(stat)) if stat[j,4]>.52*stat[j,2]*stat[j,3] and 60<stat[j,4]*(1280/w)**2<270]
    if len(found)!=1: return None
    return (c[found[0]]+[int(.15*w),int(.19*h)])*[W/w,H/h]


def sweep(plan):
    with Video(True) as video:
        time.sleep(.65)
        for percent,angle,duration in plan:
            f=guard(video)
            start=planet(f)
            if overlay() or start is None or not 750<start[0]<2140: raise RuntimeError("Reference unavailable")
            t0=clock()
            held=timed('left',vec(angle,percent/100),duration)
            time.sleep(.65)
            frames=[(t,img) for t,img in list(video.frames) if t>=t0-.1]
            trace=[]
            baseline=crop(f,543,1481,278,278)
            edges=[]
            for t,img in frames:
                delta=cv.absdiff(crop(img,543,1481,278,278),baseline)
                edges.append([round((t-t0)*1000,1),round(float(delta.mean()),2)])
                mark=planet(img)
                if mark is not None:
                    trace.append([round((t-t0)*1000,1),*mark.round(2)])
            end=planet(guard(video))
            record('motion.csv',percent=percent,angle=angle,requested=duration,held=held,
                   samples=json.dumps(trace))
            record('edges.csv',trial=sum(1 for _ in open(DATA/"motion.csv"))-1,samples=json.dumps(edges))
            print(percent,angle,held,start.round(1),None if end is None else (end-start).round(2),flush=True)
            if end is None or abs(held-duration)>35 or np.linalg.norm(end-start)>480: break


if __name__=="__main__":
    sweep(json.loads(sys.argv[1]))
