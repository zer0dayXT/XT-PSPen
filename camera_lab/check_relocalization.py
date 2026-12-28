"""Only the explicit --pan flag drives the tablet. Otherwise use synthetic cases."""
from geometry_check import synthetic
from ai_replay import *

def run(tag,frames,tap,pitch,expected):
    anchors=[]
    _,rows=send([frames[0],frames[-1]],tap,pitch,"mdla","artifacts/patches.bin",anchors)
    if len(anchors)!=12: raise RuntimeError("Probe needs two-frame matching")
    matches=np.array(anchors[2:]).reshape(2,5)
    for i,name in enumerate(("gray","learned")):
        x,y,c,n,_=matches[i]
        miss=round(float(np.linalg.norm(expected-[x,y])),2) if c>=.75 and n>=14 else ''
        record('relocalization.csv',trial=tag,method=name,x=x,y=y,confidence=c,support=n,
               error=miss,matching_ms=anchors[i],preprocessing_ms=rows[:,3].sum().round(3) if i else 0)
        print(tag,name,miss or 'abstain',n,flush=True)

if __name__=="__main__":
    cli=argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--pan",nargs="+",type=int,choices=range(0,360,45))
    args=cli.parse_args()
    if args.pan:
        for a in args.pan:
            frames,start,end,held=capture(a,230,distant)
            tap=np.round(vec(a,1)*[460,380])
            expected=infer(start,end,tap,.000393)
            run(str(a)+'deg_'+str(held)+'ms',frames,tap,.766,expected)
    else:
        for p,r,c in [(.36,105,14),(.62,74,10),(.76,90,8),(.88,125,14)]:
            frames,tap,end=synthetic(p,r,c)
            run('pitch'+str(p),frames,tap,p,end)
        run('no_motion',frames[:2],tap,p,tap)
        run('blackout',frames[:13],tap,p,tap)
        run('scene_cut',[frames[0],np.rot90(frames[0],2).copy()],tap,p,tap)
