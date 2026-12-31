"""Paused Sol, PS5 Pro. Run from repo root. Only numeric results leave RAM."""
import sys, json, re, contextlib
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from device import *
cv.setNumThreads(1)

@contextlib.contextmanager
def gamepad():
    text=Path("PSPen.Android/ZoomPad.cs").read_text()
    reg=next(l.strip() for l in text.splitlines() if '"command":"register"' in l)
    p=sp.Popen(ADB+['shell','-T','uinput','-'],stdin=sp.PIPE)
    try:
        p.stdin.write((reg+'\n').encode());p.stdin.flush()
        time.sleep(.8)
        devices=shell("getevent -pl")
        name=json.loads(reg)['name']
        paths=re.findall(r'add device \d+: (/dev/input/event\d+)\s+name:\s+"'+name+'"',devices)
        if len(paths)!=1: raise ValueError("Unexpected device registration")
        info=shell('getevent -pl '+paths[0])
        for a in ('ABS_X ','ABS_Y ','ABS_Z ','ABS_RZ '):
            if a not in info: raise ValueError(info[:800])
        yield p,paths[0]
    finally:
        p.stdin.close(); p.wait(timeout=4)

def pulse(p,path,xy,ms,right=False):
    a,b=(2,5) if right else (0,1)
    x,y=np.rint(xy*32767).astype(int).tolist()
    def report(u,v):
        events=[3,a,u,3,b,v,0,0,0]
        return [dict(id=1,command='updateTimeBase'),dict(id=1,command='inject',events=events)]
    n=2*(1+int(x!=0)+int(y!=0))
    log=sp.Popen(ADB+['shell','getevent','-t','-c',str(n),path],stdout=sp.PIPE)
    try:
        time.sleep(.15)
        t=clock()
        def send(rows):
            p.stdin.write(('\n'.join(map(json.dumps,rows))+'\n').encode());p.stdin.flush()
        try:
            send(report(x,y))
            time.sleep(ms/1000)
        finally:
            send(report(0,0))
        s=log.communicate(timeout=2)[0].decode()
    finally:
        if log.poll() is None: log.kill()
    edges=re.findall(r'\[\s*([0-9.]+)\]\s+0003 (\w+) (\w+)',s)
    actual=[(int(k,16),int(v,16)) for _,k,v in edges]
    wanted=[(k,v&0xffffffff) for z in (1,0) for k,v,w in [(a,x*z,x),(b,y*z,y)] if w]
    if actual!=wanted: raise ValueError((actual,wanted,s))
    return t,1000*(float(edges[-1][0])-float(edges[0][0]))

def touch(xy,ms):
    c='682 1620'
    x,y=CONTROLS['left']+xy*188
    cmd='cmd input touchscreen -d 0 motionevent'
    t=clock()
    log=shell(f"""set -e; trap '{cmd} UP {c}' EXIT; {cmd} DOWN {c}; sleep .040; {cmd} MOVE {x:.3f} {y:.3f}
        sleep {(ms-32)/1000:.3f}; {cmd} MOVE {c}; {cmd} UP {c}; trap - EXIT
        dumpsys input | grep -A10 RecentQueue""")
    ages=[int(s) for s in re.findall(r"MotionEvent, age=(\d+)ms",log)]
    if not neutral() or len(ages)<4 or ages[-1]>250: raise ValueError(log[:400])
    return t,ages[-3]-ages[-2]

def rocks(frame):
    a=frame[97:685,202:958]
    b,g,r=cv.split(a)
    mask=cv.bitwise_and(cv.inRange(a,(0,76,106),(255,255,255)),cv.compare(r,cv.convertScaleAbs(b,alpha=1.22),cv.CMP_GT))
    n,_,stats,points=cv.connectedComponentsWithStats(mask)
    return points[(stats[:,4]>=6)&(stats[:,4]<550)]

def belt(frames,t):
    prior=None
    travel=np.zeros(2)
    tail=[]
    for at,f in frames:
        if at<t-.1: continue
        pts=rocks(f)
        if len(pts)<8: raise ValueError(('too few rocks',len(pts)))
        if prior is not None:
            relative=prior[:,None,:]-pts
            current=relative[np.arange(len(prior)),(relative**2).sum(2).argmin(1)]
            center=np.median(current,0)
            valid=current[np.linalg.norm(current-center,axis=1)<4]
            if len(valid)<6: raise ValueError(('ambiguous shift',center,len(valid)))
            travel+=np.mean(valid,0)
        prior=pts
        tail.append([round((at-t)*1000,1),*np.round(travel*2960/1280,2),len(pts)])
    return tail

def run(v,device,method,deg,power,ms):
    if method not in ('left','right','touch') or not (0<power<=.4 and 80<=ms<=850): raise ValueError()
    frame=guard(v)
    if REMOTE not in shell("dumpsys window|grep mCurrentFocus"): raise RuntimeError("Paused stream not focused")
    start=np.array([len(rocks(frame))])
    if start[0]<14: raise ValueError(start)
    a=np.deg2rad(deg)
    xy=power*np.array([np.cos(a),np.sin(a)])
    t,d=touch(xy,ms) if method=='touch' else pulse(*device,xy,ms,method=='right')
    time.sleep(.48)
    s=belt(list(v.frames),t)
    delta=np.median(s[-6:],axis=0)[1:]
    print(method,deg,power,ms,round(d,1),np.round(start,1),delta.round(1),flush=True)
    print(json.dumps(dict(method=method,deg=deg,power=power,ms=ms,actual=round(d,2),start=start.tolist(),
                          delta=delta.tolist(),trace=s)),file=sys.stderr,flush=True)
    if abs(d-ms)>40 or np.linalg.norm(delta[:2])>650: raise ValueError("Check timing or displacement")

if __name__=='__main__':
    with Video(True) as v,gamepad() as pad:
        print(len(rocks(guard(v))),pad[1],flush=True)
        for arg in sys.argv[1:]:
            m,a,w,t=arg.split(',')
            run(v,pad,m,float(a),float(w),int(t))
