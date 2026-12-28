"""Known-coordinate stress cases. Frames are generated in memory, never logged."""
from ai_replay import *
from scipy.optimize import least_squares

def centered_geometry(f):
    # Independent reference, only when Sol is centered on the crosshair.
    # Do not silently apply this assumption while the camera is moving.
    b,g,r=cv.split(f.astype(np.int16))
    m=(np.minimum(np.minimum(b,g),r)>22)&(abs(b-r)<12)&(abs(g-r)<12)&(r<140)
    _,_,s,c=cv.connectedComponentsWithStats(m.astype(np.uint8))
    length=np.maximum(s[:,2],s[:,3])
    a=c[(s[:,4]>9)&(s[:,4]<100)&(length>=10)&(length<34)]-PTR
    a=a[(abs(a[:,0])<780)&(abs(a[:,1])<640)&(np.linalg.norm(a,axis=1)>360)]
    if len(a)<32: return None
    def residual(v):
        k,p,r=v
        return np.hypot(a[:,0],a[:,1]/p)/(1+k*a[:,1])-r
    v=[.00031,.76,675]
    for width in (15,4):
        v=least_squares(residual,v,loss="cauchy",f_scale=width,
                        bounds=([0,.52,600],[.0006,.91,720])).x
    support=a[abs(residual(v))<4]
    quadrants=np.unique((support[:,0]>0).astype(int)+2*(support[:,1]>0))
    if len(support)<32 or len(quadrants)<3:return None
    return *v,len(support)

def synthetic(pitch,radius,contrast):
    k=.00031+(.76-pitch)*.00135
    rng=np.random.default_rng(744)
    origin=np.array([-170.,35.])
    tap=np.array([307.,-322.])
    travel=np.array([-153.,104.])
    def flat(p): return p/(1+k*p[1])
    def project(p):
        return p/(1-k*p[...,1:2])
    def pixel(p):
        return np.rint((project(p)+PTR)*[960/W,600/H]).astype('int32')
    stars=np.stack([rng.uniform(-1150,770,240),rng.uniform(-560,390,240)],1)
    # Keep the tapped point empty even in the initial feature set.
    stars=stars[np.linalg.norm(project(stars)-tap,axis=1)>90]
    frames=[]
    for i in range(26):
        delta=travel*max(0,min(1,(i-3)/18))
        center=flat(origin)+delta
        canvas=np.full((600,960,4),[4,4,4,255],np.uint8)
        for j,r in enumerate([200,312,346,538,665,692]):
            for h in range(10):
                if (h+j)%4==0: continue
                a=np.linspace(h*.628,h*.628+.54,28)
                arc=center+r*np.stack((np.cos(a),pitch*np.sin(a)),1)
                if np.min(np.linalg.norm(project(arc-delta)-tap,axis=1))<80: continue
                cv.polylines(canvas,[pixel(arc)],False,[contrast]*3+[255],1,cv.LINE_AA)
        for x,y in pixel(stars+delta):
            if 0<x<960 and 0<y<600:
                cv.circle(canvas,(x,y),1,(70,70,70,255),-1,cv.LINE_AA)
        solar_radius=int(round(radius/(1-k*center[1])*960/W))
        cv.circle(canvas,tuple(pixel(center)),solar_radius,(255,213,94,255),-1,cv.LINE_AA)
        if i in (12,13): canvas[:,:,:3]=4
        frames.append(canvas)
    return frames,tap,project(flat(tap)+travel)

if __name__=="__main__":
    cli=argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--centered",action="store_true",help="Measure the current paused, centered Sol view only")
    args=cli.parse_args()
    if args.centered:
        print(centered_geometry(check()))
    else:
        for p,r,c in [(.36,105,14),(.62,74,10),(.76,90,8),(.88,125,14)]:
            frames,tap,target=synthetic(p,r,c)
            pose,rows=send(frames,tap,p,"mdla","artifacts/patches.bin")
            data,wall=summarize(rows,pose,tap,target,'mdla')
            for j in [0,2,4]:
                support=(data[:,j,2]>=.48)&(data[:,j,3]>=7)
                ok=np.flatnonzero(support[14:])
                record('synthetic.csv',pitch=p,radius=r,contrast=c,method=METHODS[j],
                       raw_pitch=pose[0],raw_radius=pose[1],assisted_pitch=pose[2],assisted_radius=pose[3],
                       false_support=int(support[12:14].sum()),recovered=int(ok[0]) if len(ok) else '',
                       error=round(np.linalg.norm(data[-1,j,:2]-target),2) if support[-1] else '')
