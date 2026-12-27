"""Run one guarded camera pan and feed the same RAM frames to both builds."""
from flow import *
from endpoint import infer
import argparse

def mars(f):
    # The fleet banners split the Sun. Instead isolate the small orange
    # disc away from the Sun and reject any ambiguous measurement.
    h,w=f.shape[:2]
    b,g,r=cv.split(f.astype(np.int16))
    mask=((r>70)&(r>g+18)&(g>b+10)&(g<150)&(r<230)).astype(np.uint8)
    _,_,stat,c=cv.connectedComponentsWithStats(mask)
    hits=[a for box,a in zip(stat,c) if .32*h<a[1]<.465*h and .30*w<a[0]<.495*w
          and 26<box[4]*(1280/w)**2<95 and 12<=box[2]<=25 and 17<=box[3]<=27 and box[4]>.4*box[2]*box[3]]
    if len(hits)!=1: raise RuntimeError("Mars obscured or ambiguous")
    return hits[0]*[W/w,H/h]

def compare(args):
    with Video(True) as video:
        time.sleep(.65)
        f=guard(video)
        if overlay():raise RuntimeError("Check layout panel visible")
        start=mars(shot())
        guard(video)
        t0=clock()
        held=timed('left',vec(args.angle,.16),args.ms)
        time.sleep(.52)
        guard(video)
        frames=[(t,img) for t,img in list(video.frames) if t>=t0+.1]
    inspect()
    end=mars(shot())
    if abs(held-args.ms)>35 or np.linalg.norm(end-start)<4:
        raise RuntimeError(f"No valid move, pulse {held}, planet change {end-start}")
    for tap in [np.array([0,-550]),np.array([-425,-440]),np.array([175,0])]:
        target=infer(start,end,tap,args.gradient)
        row=dict(angle=args.angle,ms=held,pitch=args.pitch,gradient=args.gradient,
                 dx=round(end[0]-start[0],1),dy=round(end[1]-start[1],1),
                 tap_x=tap[0],tap_y=tap[1],frames=len(frames))
        for test,app in [('v5',args.baseline),('v6',None)]:
            v=run(frames,t0,tap,args.pitch,app)
            row[test+'_error']=round(np.linalg.norm(v[-1,1:3]-target),1)
            row[test+'_weak']=sum((v[:,3]<.48)|(v[:,4]<7))
        print(row,flush=True)
        record("mars.csv",**row)

if __name__=="__main__":
    cli=argparse.ArgumentParser(description=__doc__)
    cli.add_argument('baseline',type=Path)
    cli.add_argument('angle',type=int,choices=range(0,360,45))
    cli.add_argument('ms',type=int,choices=range(120,501))
    cli.add_argument('--pitch',type=float,default=.35)
    cli.add_argument('--gradient',type=float,default=.001)
    args=cli.parse_args()
    if not args.baseline.is_file():raise RuntimeError("Build Test 5 replay before testing")
    compare(args)
