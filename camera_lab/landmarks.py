"""Use small object templates held in RAM only. Coordinates in display pixels."""
import cv2 as cv
import numpy as np
from device import W, H, PTR


def gray(frame):
    return cv.cvtColor(frame,cv.COLOR_BGR2GRAY) if frame.ndim==3 else frame


class Anchors:
    def __init__(self,frame,xy):
        self.scale=np.array([frame.shape[1]/W,frame.shape[0]/H])
        self.xy=np.asarray(xy,float)
        self.p=np.rint(self.xy*self.scale).astype(int)
        self.tiles=[]
        self.prior=np.zeros_like(self.xy)
        for i,(x,y) in enumerate(self.p):
            r=23 if i==0 and y>760 else 12
            tile=gray(frame[y-r:y+r+1,x-r:x+r+1]).copy()
            if tile.shape!=(2*r+1,2*r+1) or tile.std()<4:
                raise ValueError(f"Indistinct landmark {i} at {self.xy[i]}")
            self.tiles.append(tile)

    def locate(self,frame,prior=None,radius=85):
        g=gray(frame)
        shifts=np.full(self.p.shape,np.nan)
        scores=np.zeros(len(self.p))
        for i,((x,y),tile) in enumerate(zip(self.p,self.tiles)):
            u,v=x,y
            if prior is not None and np.isfinite(prior[i]).all():
                u,v=self.p[i]+np.rint(prior[i]*self.scale).astype(int)
            r=len(tile)//2
            x0,y0=max(u-radius-r,0),max(v-radius-r,0)
            region=g[y0:v+radius+r+1,x0:u+radius+r+1]
            if min(region.shape)<2*r+1:
                continue
            result=cv.matchTemplate(region,tile,cv.TM_CCOEFF_NORMED)
            _,best,_,(a,b)=cv.minMaxLoc(result)
            if best<.68 or a<=0 or b<=0 or a>=result.shape[1]-1 or b>=result.shape[0]-1:
                continue
            def sub(left,right):
                return .5*(right-left)/max(1e-6,2*best-left-right)
            loc=np.array([a+sub(result[b,a-1],result[b,a+1]),b+sub(result[b-1,a],result[b+1,a])])
            result[max(0,b-6):b+7,max(0,a-6):a+7]=0
            if result.max()>best-.045:
                continue
            shifts[i]=(loc+[x0+r-x,y0+r-y])/self.scale
            scores[i]=best
        return shifts,scores

    def check(self,frame,tolerance=5.5):
        shifts,scores=self.locate(frame,self.prior,radius=100)
        good=scores>.74
        if good.sum()<4:
            raise RuntimeError(f"Reference lost. Scores {scores.round(2)}")
        self.prior[good]=shifts[good]
        rms=np.sqrt(np.mean(np.sum(shifts[good]**2,axis=1)))
        return bool(rms<=tolerance),rms,shifts

    def trace(self,frames,t0):
        prev=self.prior.copy()
        out=[]
        for t,frame in frames:
            shifts,scores=self.locate(frame,prev,55)
            prev[scores>0]=shifts[scores>0]
            out.append((round((t-t0)*1000,2),shifts,scores))
        self.prior=prev
        return out


def local_fit(xy,delta,point=PTR):
    """Interpolate from independently tracked landmarks, refusing unsupported extrapolation."""
    valid=np.isfinite(delta).all(axis=1)
    if valid.sum()<3:
        return None
    src=xy[valid].astype(np.float32)
    if cv.pointPolygonTest(cv.convexHull(src),tuple(map(float,point)),True)<-80:
        return None
    a=np.column_stack(((src-point)/500,np.ones(len(src))))
    if np.linalg.cond(a)>15:
        return None
    coef=np.linalg.lstsq(a,delta[valid],rcond=None)[0]
    resid=np.linalg.norm(a@coef-delta[valid],axis=1)
    if resid.max()>max(4,np.linalg.norm(coef[-1])*.16):
        return None
    return coef[-1],coef[:2].T/500,float(resid.max())
