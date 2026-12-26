"""Record paused Sol motion or check a single tap on the resolved Sun."""
import arrakis
from arrakis import *


def sun(frame):
    # The four blue fleet emblems above Sol stay 74 display pixels apart.
    # Measure their translation only. The stack is offset from the stellar disc.
    h,w=frame.shape[:2]
    s=w/W
    x0,y0=int(.12*w),int(.11*h)
    b,g,r=cv.split(frame[y0:int(.82*h),x0:int(.79*w)].astype(np.float32))
    blue=(b>65)&(b-r>35)&(b-g>15)
    size=int(s*3)*2+1
    mask=cv.blur(blue.astype(np.float32),(size,size))>.52
    _,_,stat,_=cv.connectedComponentsWithStats(mask.astype(np.uint8))
    parts=stat[1:]
    parts=parts[(parts[:,4]>220*s*s)&(parts[:,4]<1600*s*s)]
    pos=(parts[:,:2]+[x0,y0]+parts[:,2:4]/2)/[s,h/H]
    for x,y in pos:
        group=pos[(abs(pos[:,0]-x)<10)&(pos[:,1]>=y-3)&(pos[:,1]<y+234)]
        if 3<=len(group)<=4 and abs(np.ptp(group[:,1])-222)<7:
            if np.all(abs((group[:,1]-y+37)%74-37)<7):
                return np.r_[x+72,y+111,0,len(group)]
    raise ValueError("No complete stack of four emblems")


def validate_disc(state, label):
    from validate import predict
    f=snapshot()
    z=check(f)
    plan=predict(f,z,pro=True)
    print(z,plan,flush=True)
    if not plan or plan["camera"]!="Sol" or not 60<=(plan["ms"] or 0)<=330:
        raise RuntimeError("No supported Pro plan")
    angle=np.rad2deg(np.arctan2(plan["sy"],plan["sx"]))%360
    s,e,t=measure("left",angle,plan["ms"],state,label,expected=z)
    record("validation.csv",label=label,x=s[0],y=s[1],pitch=plan["Pitch"],scale=plan["Radius"],
           angle=angle,requested=plan["ms"],held=t,initial=np.linalg.norm(s[:2]-PTR),
           err_x=e[0]-PTR[0],err_y=e[1]-PTR[1],error=np.linalg.norm(e[:2]-PTR))


if __name__=="__main__":
    import argparse
    parser=argparse.ArgumentParser()
    parser.add_argument("state",choices=["Sol","SolNear","SolTilt"])
    action=parser.add_mutually_exclusive_group(required=True)
    action.add_argument("--probe",type=json.loads,help="Real camera holds as [[milliseconds, degrees], ...]")
    action.add_argument("--validate",help="Label for a real tap toward the visible solar disc")
    args=parser.parse_args()
    arrakis.star=sun if args.state=="Sol" else lambda f: star(f,solar=True)
    if args.validate:
        if args.state=="Sol": parser.error("Use a resolved disc for validation")
        validate_disc(args.state,args.validate)
    else:
        with Video(True) as video:
            time.sleep(.65)
            for ms,angle in args.probe:
                a,b,_=measure("left",angle,ms,args.state,"ramp",video)
                if np.linalg.norm(a[:2]-b[:2])<4: raise RuntimeError("No motion")
