"""Evaluate the empty point independently from the blue planet on paused Sol.
The two inputs are positions of the blue planet in full display pixels. The
horizon gradient is the estimate from held-out pans, not the live servo log.
"""
from precision import *


def infer(start, end, tap, gradient):
    def flat(p):
        return p/(1+gradient*p[1])
    q=flat(np.asarray(tap))+flat(np.asarray(end)-PTR)-flat(np.asarray(start)-PTR)
    return q/(1-gradient*q[1])


def evaluate(start,end,tap,phase,app_error,gradient=.001,view="mid"):
    if start is None or end is None: raise ValueError("No reference")
    q=infer(start,end,tap,gradient)
    spread=max(np.linalg.norm(q-infer(start,end,tap,k)) for k in (gradient-.00005,gradient+.00005))
    row=dict(tap_x=tap[0],tap_y=tap[1],start_x=round(start[0],1),start_y=round(start[1],1),
        end_x=round(end[0],1),end_y=round(end[1],1),phase=phase,reported_px=app_error,
        estimated_x=round(q[0],1),estimated_y=round(q[1],1),
        estimated_px=round(np.linalg.norm(q),1),gradient_sensitivity_px=round(spread,1),gradient=gradient,view=view)
    print(row)
    record('endpoints.csv',**row)


def reference():
    focused()
    f=shot()
    if not neutral() or not paused(f) or reticle(f)[0]<12: raise RuntimeError("Not a paused map")
    return planet(f)


if __name__=="__main__":
    print(reference())
