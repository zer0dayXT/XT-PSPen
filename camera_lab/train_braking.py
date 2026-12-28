"""Learn the coast after neutral, holding out each pair of opposite pans."""
from pathlib import Path
import csv
import json
import numpy as np

DATA=Path(__file__).parent/"test5"
FEATURES=["deflection","abs_sin","abs_cos","speed_px_s","accel_px_s2","progress_px","active_ms"]

def observations():
    with (DATA/"motion.csv").open() as f:
        trials=list(csv.DictReader(f))
    with (DATA/"edges.csv").open() as f:
        for record in csv.DictReader(f):
            i=int(record["trial"])
            trial=trials[i-1]
            stick=np.array(json.loads(record["samples"]))
            mark=np.array(json.loads(trial["samples"]))
            active=np.where(stick[:,1]>.6*stick[:,1].max())[0]
            start,up=stick[active[0],0],stick[active[-1]+1,0]
            angle=np.deg2rad(float(trial["angle"]))
            # Infer direction from data visible by neutral, never from landing.
            pre=mark[mark[:,0]<=up]
            axis=pre[-1,1:]-pre[0,1:]
            axis/=np.linalg.norm(axis)
            along=(pre[:,1:]-pre[0,1:])@axis
            x0,x1,x2=np.interp(up+np.array([-100,-50,0]),pre[:,0],along)
            v=(x2-x0)*10
            a=(x2-2*x1+x0)*400
            features=[float(trial["percent"])/100,abs(np.sin(angle)),abs(np.cos(angle)),v,a,x2,up-start]
            coast=(mark[-1,1:]-pre[-1,1:])@axis
            yield i,features,coast

def fit(x,y):
    # Regularize toward Sharpshooter's 77 ms prior. The physics-derived
    # input scales stay fixed across folds. No tuning on held-out pans.
    scale=np.array([.16,1,1,250,2500,70,350])
    z=x/scale
    delta=y-.077*x[:,3]
    return np.linalg.solve(z.T@z+4*np.eye(z.shape[1]),z.T@delta)/scale

def main():
    samples=list(observations())
    ids=np.array([i for i,_,_ in samples])
    x=np.array([v for _,v,_ in samples])
    y=np.array([a for _,_,a in samples])
    pair=(ids-11)//2
    baseline=.077*x[:,3]
    pred=baseline.copy()
    for j in np.unique(pair):
        train=pair!=j
        pred[~train]+=x[~train]@fit(x[train],y[train])
    for name,p in [('77ms',baseline),('paired holdout',pred)]:
        err=abs(y-p)
        print(name,'MAE',round(np.mean(err),3),'median',round(np.median(err),3),'max',round(np.max(err),3))
    result=dict(prior_seconds=.077,features=FEATURES,coefficients=fit(x,y).round(9).tolist(),
                trials=[dict(id=int(i),coast=round(c,3),prior=round(b,3),held_out=round(p,3))
                        for i,c,b,p in zip(ids,y,baseline,pred)])
    print(json.dumps(result,indent=2))
if __name__=="__main__":
    main()
