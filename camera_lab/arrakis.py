"""Arrakis measurement. Full screenshots for geometry, AVC only for motion timelines."""
import json,uuid
from datetime import datetime,timezone
from preflight import *

def star(frame,solar=False):
    # The only large orange disc in the central area of the paused Arrakis system.
    h,w=frame.shape[:2]
    s=w/W
    x0,y0=int(.22*w),int(.20*h)
    b,g,r=cv.split(frame[y0:int(.78*h),x0:int(.76*w)].astype(np.float32))
    light=np.uint8((r>214)&(g>130)&(r-b>104)&(r-g>10))
    if solar:
        light=np.uint8((r>228)&(g>175)&(r-b>60))
    if not light.any(): raise ValueError("No bright objects")
    _,_,stat,centers=cv.connectedComponentsWithStats(light)
    k=1+stat[1:,4].argmax()
    if stat[k,4]<1400*s*s: raise ValueError("No visible star")
    q=centers[k]
    radius=stat[k,2]*.44
    # Fleet banners can split the disc into disjoint arcs.
    parts=stat[(np.linalg.norm(centers-q,axis=1)<radius*2.35)&(stat[:,4]>stat[k,4]*.12)]
    if stat[k,3]<stat[k,2]*.7 and len(parts)>1:
        lo=parts[:,:2].min(axis=0)
        hi=(parts[:,:2]+parts[:,2:4]).max(axis=0)
        q=(lo+hi)/2
        radius=(hi-lo).mean()/2
    theta=np.arange(128)*np.pi/64
    uv=np.c_[np.cos(theta),np.sin(theta)]
    for i in range(5):
        d=np.arange(max(4,radius*(.5 if i==0 else .8)),radius*1.35+4,.25)
        grid=(q+uv[:,None]*d[None,:,None]).astype(np.float32)
        ray=cv.remap(g,grid,None,cv.INTER_LINEAR)
        hot=cv.remap(r-b,grid,None,cv.INTER_LINEAR)
        strength=(ray[:,:-12]-ray[:,12:])*(hot[:,:-12]>75)
        j=strength.argmax(axis=1)
        rad=d[j+6]
        good=strength.max(axis=1)>18
        if good.sum()<42: raise ValueError("Too few rays")
        ok=good&(abs(rad-np.median(rad[good]))<max(2,11*s/(1+i)))
        if ok.sum()<40: raise ValueError(f"Star occluded {ok.sum()}")
        design=np.c_[uv[ok],np.ones(ok.sum())]
        if np.linalg.cond(design)>5: raise ValueError("Ambiguous limb")
        dx,dy,radius=np.linalg.lstsq(design,rad[ok],rcond=None)[0]
        q+=[dx,dy]
    if not 22<radius/s<(225 if solar else 155) or np.hypot(dx,dy)>1: raise ValueError("Star fit failed")
    return np.r_[(q+[x0,y0])/[s,h/H],radius/s,ok.sum()]


def check(f):
    if not paused(f) or reticle(f)[0]<12 or overlay():
        raise RuntimeError("Need paused map with visible reticle")
    return star(f)

def snapshot():
    for i in range(4):
        inspect()
        f=shot()
        if not paused(f) or overlay(): raise RuntimeError("Paused stream not confirmed")
        if reticle(f)[0]>=12:
            try: star(f)
            except ValueError: continue
            return f
    raise RuntimeError("No reliable cursor and star pair")


def measure(control,angle,ms,state,role,video=None,expected=None):
    inspect()
    f=guard(video) if video else snapshot()
    start=check(f)
    if expected is not None and np.linalg.norm(start[:3]-expected[:3])>4:
        raise RuntimeError("Pose changed after prediction")
    xy=vec(angle) if control in ("right","left") else np.zeros(2)
    returning = np.dot(start[:2]-PTR,xy)>0
    low,high=(480,2310) if state=="Sol" and returning else (860 if returning and state=="SolNear" else 950,1910)
    if not (low<start[0]<high and (425 if returning and state=="Sol" else 520)<start[1]<1350):
        raise RuntimeError("Leave room to track")
    for filename,count,key,limit in [("timing.csv",8,"measured",25),("preflight.csv",10,"error",1.5)]:
        with (DATA/filename).open() as file:
            rows=list(csv.DictReader(file))[-count:]
        if len(rows)!=count or any(r["released"]!="True" or
            abs(float(r[key])-float(r.get("requested",0)))>limit for r in rows):
            raise RuntimeError("Repeat preflight on the consuming overlay")
    ident=uuid.uuid4().hex[:10]
    stamp=datetime.now(timezone.utc).isoformat()
    focused()
    t0=clock()
    held=timed(control,xy,ms)
    t1=clock()
    record("inputs.csv",id=ident,utc=stamp,role=role,state=state,control=control,angle=angle,
           x=xy[0],y=xy[1],requested=ms,held=held,released=True)
    time.sleep(1.05)
    trace=[]
    if video:
        for t,img in list(video.frames):
            if t<t0-.15: continue
            try: value=star(img if video.full_rate else cv.resize(img,(960,600),interpolation=cv.INTER_AREA))
            except ValueError: continue
            row=[round(1000*(t-t0),2),*value.round(2)]
            if video.full_rate:
                # Read visible stick displacement from the circular thumb edge.
                zone=crop(img,475,1413,414,414)
                u=np.arange(128)*np.pi/64
                rays=np.c_[np.cos(u),np.sin(u)]
                scores=[]
                for pos in (np.zeros(2),xy):
                    center=scaled(img, np.array([207,207])+188*pos)
                    grid=(center+rays[:,None]*np.arange(19,40)[None,:,None]).astype(np.float32)
                    gray=cv.cvtColor(zone,cv.COLOR_BGR2GRAY)
                    edge=cv.remap(gray,grid,None,cv.INTER_LINEAR).astype(float)
                    scores.append(round(abs(edge[:,:-3]-edge[:,3:]).mean(axis=0).max(),1))
                row.extend(scores)
            trace.append(row)
        record("timelines.csv",id=ident,call_ms=1000*(t1-t0),samples=json.dumps(trace))
    for attempt in range(3):
        try:
            end=check(guard(video) if video else shot())
            break
        except (RuntimeError, ValueError):
            if attempt==2: raise
            time.sleep(.2)
    delta=end-start
    print(ident,role,control,angle,held,start.round(2),end.round(2),"delta",delta[:3].round(2),flush=True)
    record("landings.csv",id=ident,role=role,state=state,control=control,angle=angle,
           requested=ms,held=held,x=start[0],y=start[1],radius=start[2],rays=start[3],
           x1=end[0],y1=end[1],r1=end[2],rays1=end[3],dx=delta[0],dy=delta[1],
           initial=np.linalg.norm(start[:2]-PTR),error=np.linalg.norm(end[:2]-PTR))
    if abs(held-ms)>35: raise RuntimeError("Dispatcher timing out of range")
    return start,end,held


if __name__=="__main__":
    inspect()
    print(check(shot()))
    with Video() as v:
        time.sleep(1)
        print(check(guard(v)))
