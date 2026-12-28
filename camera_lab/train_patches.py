"""Learn dense map detail and orbit likelihood on synthetic 8x8 patches.
No captured gameplay, actor IDs, or pixels are part of the training set.
"""
import argparse
from pathlib import Path
import numpy as np
from sklearn.neural_network import MLPRegressor
from threadpoolctl import threadpool_limits

def patches(n,seed):
    rng=np.random.default_rng(seed)
    y,x=(np.indices((8,8),dtype=np.float32)-3.5).reshape(2,1,-1)
    def rand(lo=0.,hi=1.):
        return rng.uniform(lo,hi,(n,1)).astype('f')
    def arc(active):
        a=rand(0,np.pi)
        t=np.cos(a)*x+np.sin(a)*y
        d=np.cos(a)*y-np.sin(a)*x+rand(-4.5,4.5)+rand(-.03,.03)*t*t
        ridge=np.exp(-.5*(d/rand(.38,.95))**2)*active
        gap=(abs(t-rand(-3,3))<rand(.5,1.8)) & (rand()<.42)
        return ridge,ridge*rand(4,26)*np.where(gap,.08,1).astype('f')
    first,seen=arc(rand()<.60)
    second,other=arc((rand()<.24)&(first.max(1,keepdims=True)>.1))
    orbit=np.maximum(first,second)
    observed=seen+other
    points=np.zeros_like(orbit)
    for i in range(3):
        dx=x-rand(-4,4)
        dy=y-rand(-4,4)
        points+=rand(5,88)*np.exp(-.5*(dx**2+dy**2)/rand(.42,1.45)**2)*(rand()<(.52 if i==0 else .18))
    clean=np.maximum(orbit*18,points)
    noise=rng.normal(size=clean.shape).astype('f')*rand(.25,2.4)
    raw=np.clip(np.round(rand(2,38)+rand(-.6,.6)*x+rand(-.6,.6)*y+observed+points+noise),1,255)
    mid=np.arange(64).reshape(8,8)[2:6,2:6].flatten()
    features=np.clip((raw-raw.mean(axis=1,keepdims=True))/24,-2,3)
    targets=np.hstack((np.minimum(1,clean[:,mid]/48),orbit[:,mid]*.5))
    return features,targets,(observed[:,mid]<2)&(orbit[:,mid]>.65)

def train(path):
    x,y,_=patches(64000,13)
    # A three-layer patch network, equivalent to overlapping stride-four
    # convolutions with two 4x4 output maps per patch.
    model=MLPRegressor(hidden_layer_sizes=(64,48),random_state=204,batch_size=256,max_iter=90,
                       early_stopping=True,n_iter_no_change=7,tol=.00005)
    with threadpool_limits(limits=1):
        model.fit(x,y)
        x,y,missing=patches(6000,51)
        prediction=model.predict(x)[:,16:]>.17
    line=y[:,16:]>.25
    print("synthetic orbit precision %.3f recall %.3f gap recall %.3f" %
          ((line&prediction).sum()/prediction.sum(),(line&prediction).sum()/line.sum(),
           prediction[missing].mean()))
    path.parent.mkdir(exist_ok=True,parents=True)
    with path.open('wb') as out:
        for weights,bias in zip(model.coefs_,model.intercepts_):
            out.write(weights.T.astype('<f4').tobytes())
            out.write(bias.astype('<f4').tobytes())

if __name__=="__main__":
    cli=argparse.ArgumentParser(description=__doc__)
    cli.add_argument('output',type=Path)
    train(cli.parse_args().output)
