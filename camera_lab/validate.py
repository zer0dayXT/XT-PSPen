"""Independent, repeatable targeting of the Sun from a verified Sol-C pose."""
import argparse
import json
import numpy as np
from device import Video,guard, PTR
from model import center_spen,identify_camera_state,rows
from pilot import ROOT,setup,restore
from target import disk
from trial import Trial,append


def validate(video,anchors,lab,locate,number,region):
    ok,rms,_=anchors.check(guard(video))
    if not ok:
        raise RuntimeError(f"Unverified pose {rms}")
    q=locate(video)
    print("Target",q,"initial distance",np.linalg.norm(q-PTR),flush=True)
    history=center_spen(video,*q,anchors,lab,locate=locate,verified_session=True,corrections=1)
    if not history:
        raise RuntimeError("No supported command")
    result=dict(id=history[0]["id"],trial=number,view=lab.view,
                zoom=lab.state[0],tilt=lab.state[1],rotation=lab.state[2],
                region=region,x=q[0],y=q[1],start_rms=rms,
                verified=all("residual" in step for step in history),commands=history)
    for name,e in (("first",history[0]),("corrected",history[-1])):
        result[name]=e.get("error")
        result[name+"_x"],result[name+"_y"]=e.get("residual",(None,None))
    append(lab.path/"validation.csv",result)
    print("Independent residual",history,flush=True)
    for e in reversed(history):
        if anchors.check(guard(video))[0]:
            break
        lab.run(video,tuple(-np.array(e["command"])),e["ms"],number=number,role="return",anchors=anchors)
    restore(video,anchors,lab,(0,0),0,number,history[0]["id"])
    if not result["verified"]:
        raise RuntimeError("Lost target during validation")


if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("--repeats",type=int,default=5)
    p.add_argument("--resume-offset",action="store_true")
    p.add_argument("--out",type=type(ROOT),default=ROOT/"data")
    args=p.parse_args()
    cfg=json.loads((ROOT/"sol_c.json").read_text())
    lab=Trial(args.out,cfg["view"],cfg["state"])
    with Video() as video:
        anchors=setup(video,cfg,args.out,args.resume_offset)
        if not args.resume_offset and identify_camera_state(guard(video),lab.view,lab.path)!=tuple(lab.state):
            raise RuntimeError("Ambiguous pose")
        for i in range(args.repeats):
            validate(video,anchors,lab,disk,i+1,"Sun")
