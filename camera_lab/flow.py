from precision import *


def observation(angle,ms,strength=.16,pitch=.36):
    with Video(True) as video:
        time.sleep(.65)
        f=guard(video)
        mark=planet(f)
        if overlay() or mark is None or not 750<mark[0]<2140: raise RuntimeError("Reference unavailable")
        t0=clock()
        held=timed("left",vec(angle,strength),ms)
        time.sleep(.48)
        frames=[(t,img) for t,img in list(video.frames) if t>=t0+.12]
        end=planet(guard(video))
    print("mark",mark,end,held,flush=True)
    return frames,t0,mark,end,held


def run(frames,t0,tap,pitch=.36,app=None):
    if app is None:
        app=ROOT/"SpatialReplay/bin/Release/net11.0/SpatialReplay.dll"
    with sp.Popen(["dotnet",str(app),str(tap[0]),str(tap[1]),str(pitch)],stdin=sp.PIPE,stdout=sp.PIPE) as p:
        result=[]
        for t,img in frames:
            f=cv.cvtColor(cv.resize(img,(960,600),interpolation=cv.INTER_AREA),cv.COLOR_BGR2RGBA)
            p.stdin.write(b'\x01'+f.tobytes())
            p.stdin.flush()
            v=np.fromstring(p.stdout.readline().decode(),sep=",")
            result.append(np.r_[round((t-t0)*1000),v])
        p.stdin.close()
    return np.array(result)


if __name__=="__main__":
    frames,t0,mark,end,held=observation(int(sys.argv[1]),int(sys.argv[2]))
    values=run(frames,t0,mark-PTR)
    for row in values[::5]:print(row.round(2).tolist())
    print("est",values[-1], "actual",end-PTR)
