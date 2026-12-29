"""RAM-only replay of the four supplied PS5 recordings on the C# Live tracker."""
import argparse
import csv
import io
from pathlib import Path
import subprocess as sp
import sys
import av
import cv2 as cv
import numpy as np


def read(ending, ranges):
    path, = Path("PS5").rglob("*"+ending+".webm")
    with av.open(str(path)) as c:
        s = c.streams.video[0]
        s.codec_context.thread_type = 'AUTO'
        s.codec_context.thread_count = 8
        if (s.codec_context.width,s.codec_context.height)!=(3840,2160):
            raise ValueError("Expected the original UHD recordings")
        for start,end in ranges:
            c.seek(int(start/float(s.time_base)),stream=s)
            frames = []
            for f in c.decode(s):
                if f.time+.008<start:
                    continue
                frames.append(f)
                if f.time+.008>=end:
                    break
            yield frames


def prepare(frame):
    # Match the video rectangle in the 960 x 600 Android projection.
    rgba = np.zeros((600,960,4),np.uint8)
    rgba[30:570,:,:3] = cv.resize(frame.to_ndarray(format="rgb24"),(960,540),interpolation=cv.INTER_AREA)
    rgba[:,:,3] = 255
    return rgba


def uranus(f):
    b,g,r=cv.split(f.astype(np.int16))
    _,_,s,c=cv.connectedComponentsWithStats(((g>120)&(b>110)&(g-r>18)&(b-r>16)&(abs(b-g)<35)).astype('uint8'))
    ids=[i for i,(st,a) in enumerate(zip(s,c)) if 10<=st[2]<80 and 6<=st[3]<80 and st[4]>100 and 105<a[0]<3050 and 200<a[1]<2040 and st[4]/(st[2]*st[3])>.5]
    if len(ids)!=1:return None
    j=ids[0]; a=c[j].copy()
    x,y=a.round().astype(int)
    im=g[y-36:y+36,x-36:x+36].astype(np.float32)
    if im.shape!=(72,72):return None
    ang=np.arange(128)*2*np.pi/128
    uv=np.stack([np.cos(ang),np.sin(ang)],axis=1)
    ctr=np.array([36.,36.]);rad=s[j,3]/2
    for it in range(3):
        rg=np.arange(rad*.6,rad*1.45+3,.2)
        grid=(ctr+uv[:,None]*rg[None,:,None]).astype("float32")
        ray=cv.remap(im,grid,None,cv.INTER_LINEAR)
        grad=ray[:,:-10]-ray[:,10:]
        q=grad.argmax(1)
        dist=rg[q+5]
        good=(grad.max(1)>35)&(abs(dist-rad)<max(3,rad*.34))
        if good.sum()<74:return None
        pts=(ctr+uv[good]*dist[good,None]).astype("float32")
        center,diam,angle=cv.fitEllipse(pts)
        ctr=np.array(center);rad=np.mean(diam)/2
    if max(diam)/min(diam)>1.24 or np.linalg.norm(ctr-[36,36])>4:return None
    dy=np.hypot(diam[0]*np.sin(np.deg2rad(angle)),diam[1]*np.cos(np.deg2rad(angle)))
    return np.r_[ctr-[36,36]+[x,y],dy,good.sum()]


def replay(exe,clip,tap,pitch,prior=None):
    data = io.BytesIO()
    for rgba in clip:
        data.write(b"\1")
        data.write(rgba.tobytes())
    command = ["dotnet",exe,*map(str,tap),str(pitch)]
    if prior is not None:
        command.append(str(prior))
    answer = sp.run(command, input=data.getvalue(),
                    stdout=sp.PIPE,timeout=25,check=True)
    return np.loadtxt(io.BytesIO(answer.stdout),delimiter=",",ndmin=2)


def main(exes,tilt_gap,cold=False):
    results = csv.writer(sys.stdout, lineterminator="\n")
    results.writerow(["clip", "start_s", "tracker", "frames", "usable_frames",
                      "usable_end", "end_features", "end_gradient", "arc_frames", "end_error_px"])

    def compare(name,frames,target,pitch,expected=None):
        for exe in exes:
            # Geometry 1 ignores the optional history argument. Geometry 2
            # can use it when the only fresh pitch available is the default.
            if cold and expected is not None:
                a = replay(exe,frames,target,.76)
            elif tilt_gap and expected is not None:
                a = replay(exe,frames,target,.76,prior=.36)
            else:
                a = replay(exe,frames,target,pitch)
            ok = (a[:,2]>=.48)&(a[:,3]>=7)&np.isfinite(a[:,:2]).all(axis=1)
            error = ""
            if expected is not None and ok[-1]:
                error = f"{np.linalg.norm(a[-1,:2]-expected):.2f}"
            results.writerow([*name.split("/"), Path(exe).parent.name, len(a), ok.sum(),
                              int(ok[-1]), int(a[-1,3]), a[-1,8], int(a[:,9].sum()), error])
            sys.stdout.flush()

    for name,times in [("084422",[0.,7.,24.,90.]),("085227",[17.,33.,45.,56.,66.]),
                       ("085605",[0.,6.,11.,13.])]:
        for raw in read(name,[(t,t) for t in times]):
            f = prepare(raw[0])
            compare(f"{name}/{raw[0].time:.2f}",[f]*3,[270,-145],.76)

    # Real unretimed motion, including rapid pans and label occlusions.
    # Mask one stationary box over the planet's entire short path.
    segments = [(0,8),(120,132),(132,144),(156,168),(180,188),(300,312),
                (312,324),(332,336),(464,472),(708,716),(1000,1008),(1020,1028),
                (112,120),(124,136),(144,152),(150,156),(288,300),(305,317),
                (701,713),(712,724),(981,993),(992,1004),(1120,1132)]
    for raw in read("085437",[(a/59.94,b/59.94) for a,b in segments]):
        a,b = [uranus(f.to_ndarray(format="bgr24")) for f in [raw[0],raw[-1]]]
        if a is None or b is None:
            continue
        a,b = ((p[:2]-[1919.5,1079.5])*2960/3840 for p in (a,b))
        if not 10<np.linalg.norm(a-b)<360:
            continue
        frames = [prepare(f) for f in raw]
        box = np.array([a,b])*[960/2960,600/1848]+[480,300]
        l,t = np.maximum(0,np.floor(box.min(0)-15).astype(int))
        r,d = np.ceil(box.max(0)+15).astype(int)
        for f in frames:
            f[t:d,l:r] = [0,190,120,255]
        compare(f"085437/{raw[0].time:.2f}",frames,a,.35,b)


if __name__=="__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    modes = cli.add_mutually_exclusive_group()
    modes.add_argument("--cold", action="store_true",
                     help="Start each window at the default ratio with no pitch history")
    modes.add_argument("--tilt-gap", action="store_true",
                     help="Simulate a 15 s gap since a supported .36 tilt on the moving views")
    cli.add_argument("exes",nargs="+",help="SpatialReplay.dll builds to compare")
    args = cli.parse_args()
    main(args.exes,args.tilt_gap,args.cold)
