"""Paired on-device tests. Only --pan sends real camera input."""
import argparse
import numpy as np
from ai_replay import capture, distant, infer, vec
from geometry_check import synthetic
from key_replay import run
from preflight import PTR, record


def compare(case, frames, tap, pitch, expected, index, compressed=False):
    # Rotate ordering so the same method does not always get a cold or warm device.
    methods = ["sharp","xfeat","alike"]
    offset = index % len(methods)
    for model in methods[offset:]+methods[:offset]:
        driver = "reference" if model=="sharp" else "mdla"
        rows,_ = run(model, driver, frames, tap, pitch, compressed=compressed)
        valid = (rows[:,6]>=.48) & (rows[:,7]>=7) & np.isfinite(rows[:,4:6]).all(axis=1)
        error = np.linalg.norm(rows[-1,4:6]-expected)
        median,p95 = np.percentile(rows[1:,1],[50,95])
        print(case,model,len(rows),valid.sum(),round(error,1) if valid[-1] else "lost",
              "support",int(rows[-1,7]),"features",int(rows[-1,8]),"ms",round(median,2),round(p95,2),flush=True)
        record("trials.csv",case=case,model=model,frames=len(rows),valid=valid.sum(),
               endpoint=int(valid[-1]),pitch=pitch,tap_x=tap[0],tap_y=tap[1],
               expected_x=round(expected[0],3),expected_y=round(expected[1],3),
               x=rows[-1,4],y=rows[-1,5],support=int(rows[-1,7]),confidence=rows[-1,6],
               error=round(error,3) if valid[-1] else "",median_ms=round(median,4),p95_ms=round(p95,4))
        for i,row in enumerate(rows):
            record("samples.csv",case=case,model=model,frame=i,total_ms=row[1],network_ms=row[2],
                   hardware_ms=row[3],valid=int(valid[i]),support=int(row[7]),points=int(row[8]))


def real(angle,index,direct):
    ms = 320 if angle%180==90 else 210 if angle%180==0 else 265
    frames,a,b,held = capture(angle,ms,distant)
    if direct:
        # Compare against a hidden object's independently observed displacement.
        # The reference needs no assumed plane gradient for this coordinate.
        case = "direct"+str(angle)
        tap,expected = a-PTR,b-PTR
        sensitivity = 0.
    else:
        case = "sol"+str(angle)
        tap = np.round(vec(angle,1)*[460,380])
        k = .000393
        expected = infer(a,b,tap,k)
        sensitivity = max(np.linalg.norm(expected-infer(a,b,tap,k+dk)) for dk in (-.00005,.00005))
    print("pan",angle,held,a.round(1),b.round(1),flush=True)
    record("references.csv",case=case,hold_ms=held,start_x=round(a[0],3),start_y=round(a[1],3),
           end_x=round(b[0],3),end_y=round(b[1],3),k_sensitivity=round(sensitivity,3))
    compare(case,frames,tap,.766,expected,index)


if __name__=="__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--pan",nargs="+",type=int,choices=range(0,360,45),
                     help="Authorized camera-only wide Sol sweep, paused with visible reticle")
    cli.add_argument("--direct",action="store_true",help="Track the masked reference coordinate itself")
    args = cli.parse_args()
    if args.pan:
        for i,angle in enumerate(args.pan):
            real(angle,i,args.direct)
    else:
        for i,(p,r,c) in enumerate([(.36,105,14),(.62,74,10),(.76,90,8),(.88,125,14)]):
            frames,tap,end = synthetic(p,r,c)
            compare("rings"+str(i),frames,tap,p,end,i)
