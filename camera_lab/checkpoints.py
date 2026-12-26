from arrakis import *
import sys

def plan(f,point,n,end=None):
    def pack(frame):
        return cv.cvtColor(cv.resize(frame,(960,600),interpolation=cv.INTER_LINEAR),cv.COLOR_BGR2BGRA).tobytes()
    data=pack(f)
    cmd=["dotnet",str(ROOT/"Replay/bin/Release/net11.0/Replay.dll"),str(point[0]),str(point[1]),str(n)]
    if end is not None:
        cmd.append("read")
        data+=pack(end)
    return json.loads(sp.check_output(cmd,input=data))

def run(label):
    f=snapshot()
    point=star(f)[:2]
    print("Start",point-PTR,flush=True)
    for n in range(1,11):
        step=plan(f,point,n)
        if not step: raise RuntimeError("No current solution")
        angle=np.rad2deg(np.arctan2(step["sy"],step["sx"]))%360
        print("Plan",step,flush=True)
        s,e,t=measure("left",angle,step["ms"],label,"checkpoint",expected=star(f))
        end=snapshot()
        z=star(end)
        if np.linalg.norm(z[:2]-e[:2])>5: raise RuntimeError("Unsettled")
        result=plan(f,point,n,end)
        err=np.linalg.norm(z[:2]-PTR)
        print("After",result,"actual",z[:2]-PTR,err,flush=True)
        record("checkpoints.csv",label=label,leg=n,start_x=point[0],start_y=point[1],**result,
               observed_x=z[0],observed_y=z[1],error=err)
        if not result["more"]: break
        point=PTR+np.array([result["rx"],result["ry"]])
        f=end

if __name__=="__main__":
    run(sys.argv[1])
