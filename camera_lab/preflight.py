"""Physical tablet preflight. Run only on PSPen's consuming Check layout panel."""
import csv
import re
from pathlib import Path
from device import *

ROOT=Path(__file__).parent
DATA=Path(os.environ.get("PSPEN_LAB_DATA", ROOT/"output"))
def record(file,**values):
    DATA.mkdir(exist_ok=True)
    path=DATA/file
    new=not path.exists()
    with path.open('a',newline='') as f:
        writer=csv.DictWriter(f,fieldnames=values)
        if new: writer.writeheader()
        writer.writerow(values)


def overlay():
    return "PSPen controls" in shell("dumpsys input | grep 'PSPen controls' | grep -F 'frame=[0,0][1848,2960]' || true")


def shot(source="screencap"):
    raw=sp.check_output(ADB+["exec-out",source],timeout=9)
    if len(raw)!=16+W*H*4:
        raise RuntimeError("Unexpected capture format")
    frame=np.frombuffer(raw[16:],np.uint8).reshape(H,W,4)
    return cv.cvtColor(frame,cv.COLOR_RGBA2BGR)


def vec(deg,strength=.4):
    a=np.deg2rad(deg)
    return np.round(strength*np.array([np.cos(a),np.sin(a)]),6)


def coords(control,xy):
    center=np.array(CONTROLS[control])
    x,y=center
    u,v=center+188*np.asarray(xy)
    return f"{x} {y}",f"{u:.3f} {v:.3f}"


def timed(control,xy,ms):
    c,d=coords(control,xy)
    cmd="cmd input touchscreen -d 0 motionevent"
    # RecentQueue event ages are from a single Android dispatcher snapshot.
    # Measure MOVE -> neutral MOVE, or DOWN -> UP for a trigger.
    if not 60<=ms<=1250 or control not in CONTROLS:
        raise ValueError("Invalid duration or control")
    analog=control in ("left","right")
    allowed = [.4] if analog else [0]
    if control=="left" and (DATA/"precision.csv").exists():
        with (DATA/"precision.csv").open() as f:
            allowed.extend(float(row["strength"]) for row in csv.DictReader(f)
                           if float(row["error"])<=1.5 and row["released"]=="True")
    if not np.isfinite(xy).all() or not any(abs(np.linalg.norm(xy)-v)<.00001 for v in allowed):
        raise ValueError("Only preflight strength supported")
    start=f"sleep .040; {cmd} MOVE {d};" if analog else ""
    end=f"{cmd} MOVE {c};" if analog else ""
    up=f"{cmd} UP {c}"
    result=shell(f"""set -e; trap '{up}' EXIT; {cmd} DOWN {c}; {start}
        sleep {(ms-32)/1000:.3f}; {end} {up}; trap - EXIT
        dumpsys input | grep -A10 RecentQueue""")
    if not neutral():
        shell(f"{cmd} CANCEL {c}")
        raise RuntimeError("Release failure")
    ages=[int(s) for s in re.findall(r"MotionEvent, age=(\d+)ms",result)]
    if len(ages)<(4 if analog else 2) or ages[-1]>250:
        raise RuntimeError("No current contact timing")
    return ages[-3]-ages[-2] if analog else ages[-2]-ages[-1]


def verify(control,deg,strength=.4):
    if not overlay() or not neutral():
        raise RuntimeError("Missing test surface")
    xy=vec(deg,strength)
    c,d=coords(control,xy)
    cmd="cmd input touchscreen -d 0 motionevent"
    f=shot(f"set -e; trap '{cmd} UP {c}' EXIT; {cmd} DOWN {c}; sleep .04; {cmd} MOVE {d}; sleep .12; screencap")
    assert neutral()
    # Read the full-screen blue guide lines, independently of PXPlay.
    b,g,r=cv.split(f.astype(np.int16))
    lines=np.minimum(b-g,b-r)
    x,y=CONTROLS[control]
    delta=[]
    for z,o in ((lines.mean(axis=0),x),(lines.mean(axis=1),y)):
        i=np.argmax(z[o-100:o+101])-100
        delta.append(int(i))
    off=np.array(delta)-188*xy
    error=np.linalg.norm(off)
    print(control,deg,delta,"error",round(error,3),flush=True)
    record("preflight.csv" if strength==.4 else "precision.csv",**({} if strength==.4 else {"strength":strength}),
           control=control,angle=deg,x=188*xy[0],y=188*xy[1],received_x=delta[0],
           received_y=delta[1],error=error,released=True)
    if error>1.5: raise RuntimeError("Pointer location check failed")


if __name__=="__main__":
    inspect()
    if not overlay(): raise RuntimeError("Open Check layout first")
    old=shell("settings get system pointer_location")
    if old not in ("0","null"): raise RuntimeError("Disable pointer location before test")
    try:
        shell("settings put system pointer_location 1")
        time.sleep(.8)
        for ctrl,angles in (("left",range(0,360,45)),("right",[90,270])):
            for angle in angles: verify(ctrl,angle)
    finally:
        shell("settings delete system pointer_location" if old=="null" else "settings put system pointer_location 0")
        assert shell("settings get system pointer_location")==old
    for i,angle in enumerate(range(0,360,45)):
        if not overlay(): raise RuntimeError("Test panel closed")
        ms=(160,320,480,640)[i%4]
        actual=timed("left",vec(angle),ms)
        print(angle,ms,actual,flush=True)
        record("timing.csv",angle=angle,requested=ms,measured=actual,released=True)
        if abs(actual-ms)>25: raise RuntimeError("Unstable hold time")
