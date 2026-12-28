"""Paired on-tablet tracker evaluation. Only the explicit pan command moves the map."""
import argparse
import socket
import struct
from pathlib import Path
from endpoint import infer
from preflight import *

CHANNEL="localabstract:pspen.lab.replay"
PACKAGE="com.zer0dayxt.pspen.lab"
METHODS=("original","orbit","neural","assisted_orbit","fusion")

def neptune(f):
    # The blue planet in the center of the outer Sol view. Get a seed
    # from blue pixels and fit the illuminated limb, ignoring the reticle.
    from scipy.optimize import least_squares
    x0,y0=820,420
    b,g,r=cv.split(f[y0:1400,x0:2130].astype(np.int16))
    mask=((b>68)&(b-r>25)&(b-g>19)).astype(np.uint8)
    group=cv.dilate(mask,cv.getStructuringElement(cv.MORPH_ELLIPSE,(9,9)))
    n,labels,stat,centers=cv.connectedComponentsWithStats(group)
    hit=[j for j in range(1,n) if 1200<stat[j,4]<13500 and 42<stat[j,2]<132 and 42<stat[j,3]<132]
    if len(hit)!=1: raise RuntimeError("Neptune unavailable or ambiguous")
    idx=hit[0]
    c=centers[idx]
    yy,xx=np.where((labels==idx)&(mask>0))
    p=np.stack([xx,yy],1)
    angles=np.arctan2(yy-c[1],xx-c[0])
    slots=np.floor((angles+np.pi)*36/np.pi)
    points=[]
    for slot in np.unique(slots):
        chunk=p[slots==slot]
        points.append(chunk[np.argmax(np.linalg.norm(chunk-c,axis=1))])
    pts=np.array(points)
    def residual(v):
        return np.linalg.norm(pts-v[:2],axis=1)-v[2]
    fit=least_squares(residual,[*c,40],loss='cauchy',f_scale=1.5)
    err=np.abs(fit.fun)
    if sum(err<2.5)<32 or not 27<fit.x[2]<65:
        raise RuntimeError(f"Unreliable rim {fit.x} support={sum(err<2.5)}")
    return fit.x[:2]+[x0,y0],fit.x[2],sum(err<2.5)

def gray(rgba):
    r,g,b=rgba[:,:,:3].astype(np.int32).transpose(2,0,1)
    ui=((g>r+19)&(g>38)&(b>r+9))|((g>104)&(g>r+32))|((b>r+45)&(b>g+24)&(b<119))
    return np.where(ui,0,np.maximum(1,(77*r+150*g+29*b)>>8)).astype('uint8')

def prepare(bgr):
    return cv.cvtColor(cv.resize(bgr,(960,600),interpolation=cv.INTER_AREA),cv.COLOR_BGR2RGBA)

def send(frames,tap,pitch,driver,model,anchors=None):
    weights=Path(model).read_bytes()
    if len(weights)!=35392:raise ValueError("Train 64/64/48/32 model first")
    with socket.socket() as listener:
        listener.bind(("127.0.0.1",0))
        listener.listen(1)
        listener.settimeout(8)
        sp.run(ADB+["reverse","--no-rebind",CHANNEL,"tcp:"+str(listener.getsockname()[1])],check=True)
        try:
            proc=sp.Popen(ADB+["shell","am","broadcast","--include-stopped-packages","-n",PACKAGE+"/.Runner",
                              "--es","mode","frames-"+driver],stdout=sp.DEVNULL)
            with listener.accept()[0] as conn:
                conn.settimeout(12)
                conn.sendall(struct.pack('<I',0x36505350)+weights+struct.pack('<ifff',len(frames),*tap,pitch))
                conn.sendall(frames[0].tobytes())
                with conn.makefile("r") as fp:
                    rows=[]
                    for i,f in enumerate(frames):
                        conn.sendall(gray(f).tobytes())
                        line=fp.readline()
                        if i==0 and line.startswith('pose,'):
                            pose=np.fromstring(line[5:],sep=',')
                            line=fp.readline()
                        if not line.startswith("frame,"): raise RuntimeError(line)
                        rows.append(np.fromstring(line[6:],sep=','))
                    line=fp.readline().strip()
                    if line.startswith("relocalize,"):
                        if anchors is not None: anchors.extend(np.fromstring(line[11:],sep=','))
                        line=fp.readline().strip()
                    if line!='done':raise RuntimeError('Incomplete run')
            if proc.wait(timeout=8):raise RuntimeError("Probe stopped")
        finally:
            sp.run(ADB+["reverse","--remove",CHANNEL],check=True)
    return pose,np.array(rows)

def summarize(rows,pose,tap,end,driver):
    print(driver,len(rows),'frames','pose (pitch, radius)',pose.round(3),flush=True)
    data=rows[:,8:].reshape(len(rows),5,5)
    times=rows[:,1:8]
    wall=[times[:,0],times[:,1],times[:,2]+times[:,5],times[:,2]+times[:,6],
          times[:,[0,1,2,5,6]].sum(axis=1)]
    for i,name in enumerate(METHODS):
        good=(data[:,i,2]>=.48)&(data[:,i,3]>=7)
        err=np.linalg.norm(data[-1,i,:2]-end) if good[-1] else np.nan
        print(name,round(err,2),'px',sum(good),'supported',np.percentile(wall[i][1:],[50,95]).round(2),'ms')
    print("fusion updates",np.sum(np.linalg.norm(data[:,0,:2]-data[:,4,:2],axis=1)>0),
          "calls",round(times[:,4].sum()),"hardware median",np.median(times[:,3]).round(3))
    return data,wall

def check():
    inspect()
    f=shot()
    if not paused(f) or reticle(f)[0]<12 or overlay():raise RuntimeError("Require paused map and reticle")
    return f

def distant(f):
    b,g,r=cv.split(f.astype(np.int16))
    mask=(b>91)&(b-r>45)&(b-g>28)
    _,_,stat,c=cv.connectedComponentsWithStats(mask.astype(np.uint8))
    candidates=[(a,v) for a,v in zip(c,stat) if 430<a[0]<1300 and 370<a[1]<1230 and
                9<=v[2]<=29 and 10<=v[3]<=30 and v[4]>.58*v[2]*v[3] and v[4]>85]
    if len(candidates)!=1: raise RuntimeError("Ambiguous distant reference")
    xy,box=candidates[0]
    return xy,box[2]/2,box[4]

def capture(angle,ms,reference):
    a,r,visible=reference(check())
    if visible<45 or np.linalg.norm(a-PTR)<110:
        raise RuntimeError("Reference clipped by reticle")
    with Video(True) as video:
        time.sleep(.65)
        guard(video)
        t0=clock()
        held=timed('left',vec(angle,.16),ms)
        time.sleep(.48)
        guard(video)
        frames=[prepare(f) for t,f in list(video.frames) if .04<t-t0<ms/1000+.53]
    b,s,visible=reference(check())
    if abs(held-ms)>30 or visible<45 or np.linalg.norm(b-PTR)<110 or not 6<np.linalg.norm(b-a)<240:
        raise RuntimeError(f"Unusable pulse {held} or reference {b}, support {visible}")
    if (b-a)@vec(angle,1)>=0: raise RuntimeError("Wrong movement direction")
    # One fixed mask across the entire clip. Its edges cannot encode motion.
    lo,hi=np.rint(np.array([np.minimum(a,b)-80,np.maximum(a,b)+80])*[960/W,600/H]).astype(int)
    for f in frames:
        f[lo[1]:hi[1],lo[0]:hi[0]]=[0,190,120,255]
    return frames,a,b,held

def benchmark(frames,a,b,held,angle,model,drivers,wide):
    tap=np.round(vec(angle,1)*[460,380])
    k=.000393 if wide else .001036
    expected=infer(a,b,tap,k)
    sensitivity=max(np.linalg.norm(expected-infer(a,b,tap,k+dk)) for dk in (-.00005,.00005))
    for driver in drivers:
        pose,rows=send(frames,tap,.766 if wide else .35,driver,model)
        data,wall=summarize(rows,pose,tap,expected,driver)
        for i,name in enumerate(METHODS):
            valid=(data[:,i,2]>=.48)&(data[:,i,3]>=7)
            end=data[-1,i,:2]
            ms=wall[i][1:]
            record('runs.csv',angle=angle,ms=held,start_x=round(a[0],2),start_y=round(a[1],2),
                   end_x=round(b[0],2),end_y=round(b[1],2),tap_x=tap[0],tap_y=tap[1],
                   expected_x=round(expected[0],2),expected_y=round(expected[1],2),
                   k_sensitivity=round(sensitivity,2),driver=driver,method=name,
                   frames=len(frames),supported=valid.sum(),arc_frames=int(data[:,i,4].sum()),
                   x=end[0],y=end[1],miss=round(np.linalg.norm(end-expected),3) if valid[-1] else '',
                   median_ms=round(np.median(ms),3),p95_ms=round(np.percentile(ms,95),3),
                   hw_ms=round(np.median(rows[1:,4]),3),calls=int(rows[:,5].sum()),
                   updates=int(np.count_nonzero(np.linalg.norm(data[:,0,:2]-data[:,4,:2],axis=1)>.001)))

if __name__=="__main__":
    cli=argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--model",default="artifacts/patches.bin")
    cli.add_argument("--wide",action='store_true',help="Calibrated wide Sol geometry only")
    cli.add_argument("--pan",nargs="+",type=int,choices=range(0,360,45))
    cli.add_argument("--drivers",nargs="+",choices=("mdla","reference","neuron","sparse-mdla","sparse-reference","sparse-neuron"),default=["mdla","reference"])
    args=cli.parse_args()
    if args.pan:
        if not Path(args.model).is_file():raise RuntimeError("Missing patch weights")
        for angle in args.pan:
            print("angle",angle,flush=True)
            ms=320 if angle%180==90 else 210 if angle%180==0 else 265
            benchmark(*capture(angle,ms,distant if args.wide else neptune),angle,args.model,args.drivers,args.wide)
    else:
        frame=prepare(check())
        tap=np.array([0,-380])
        for driver in args.drivers:
            pose,rows=send([frame]*6,tap,.35,driver,args.model)
            summarize(rows,pose,tap,tap,driver)
