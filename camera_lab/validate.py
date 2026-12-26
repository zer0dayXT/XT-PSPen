from arrakis import *
def predict(f,z,pro=False):
    sample=cv.resize(cv.resize(f,(1440,900)),(960,600)) if pro else cv.resize(f,(960,600),interpolation=cv.INTER_AREA)
    image=cv.cvtColor(sample,cv.COLOR_BGR2BGRA)
    app=ROOT/"Replay/bin/Release/net11.0/Replay.dll"
    return json.loads(sp.check_output(["dotnet",str(app),str(z[0]),str(z[1])]+(["--pro"] if pro else []),input=image.tobytes()))

def validate(state,execute):
    f=snapshot()
    z=check(f)
    plan=predict(f,z)
    print(z,plan,flush=True)
    if not execute or not plan or not plan["ms"]: return
    if np.linalg.norm(np.array([plan["x"],plan["y"]])+PTR-z[:2])>6:
        raise RuntimeError("Independent target check failed")
    angle=np.rad2deg(np.arctan2(plan["sy"],plan["sx"]))%360
    start,end,t=measure("left",angle,plan["ms"],state,"validate",expected=z)
    record("validation.csv",state=state,x=start[0],y=start[1],pitch=plan["Pitch"],scale=plan["Radius"],
        score=plan["Confidence"],angle=angle,requested=plan["ms"],held=t,
        initial=np.linalg.norm(start[:2]-PTR),err_x=end[0]-PTR[0],err_y=end[1]-PTR[1],
        error=np.linalg.norm(end[:2]-PTR))

if __name__=="__main__":
    import sys
    validate(sys.argv[1],"--execute" in sys.argv)
