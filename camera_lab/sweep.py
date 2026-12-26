"""Pair opposite probes and record the actual starting pose of each leg."""
from arrakis import *
import argparse


def sweep(state,plan,temporal=False,full_rate=False):
    from contextlib import nullcontext
    with Video(full_rate) if temporal or full_rate else nullcontext() as v:
        time.sleep(.8)
        first=None
        for ms,angle in plan:
            for a in (angle,(angle+180)%360):
                x,y,t=measure("left",a,ms,state,"train",v)
                if first is None: first=x
                if np.linalg.norm(y[:2]-x[:2])<2:
                    raise RuntimeError("No motion")
                if np.linalg.norm(y[:2]-first[:2])>340:
                    raise RuntimeError("Excessive travel")
            if np.linalg.norm(y[:2]-first[:2])>80:
                raise RuntimeError("Drift beyond local neighborhood")


if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("state")
    p.add_argument("plan",type=json.loads)
    p.add_argument("--temporal",action="store_true")
    p.add_argument("--full-rate",action="store_true")
    args=p.parse_args()
    sweep(args.state,args.plan,args.temporal,args.full_rate)
