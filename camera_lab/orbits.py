"""Estimate projected orbit flattening using thin, concentric orbit lines."""
from arrakis import *
def flattening(f,z):
    g=cv.resize(cv.cvtColor(f,cv.COLOR_BGR2GRAY),(960,600),interpolation=cv.INTER_AREA).astype(np.float32)
    # Isolate low contrast rings. A large brightness jump is probably text.
    b=cv.GaussianBlur(g,(0,0),2)
    a=np.where((g<130)&(abs(b-g)<12),np.clip(g-b,0,6),0)
    theta=np.arange(360)*np.pi/180
    d=np.arange(130,1000,3)[:,None]
    X=d*np.cos(theta)
    Y=d*np.sin(theta)
    sx,sy=z[:2]-PTR
    scores=[]
    for p in np.arange(.34,.94,.01):
        k=.00031+(.76-p)*.00135
        u=X+sx/(1+k*sy)
        v=Y*p+sy/(1+k*sy)
        mx=(480+u/(1-k*v)*960/2960).astype(np.float32)
        my=(300+v/(1-k*v)*600/1848).astype(np.float32)
        arc=cv.remap(a,mx,my,cv.INTER_LINEAR)
        mask=(mx>140)&(mx<740)&(my>78)&(my<450)
        profile=(arc*mask).sum(axis=1)/np.maximum(mask.sum(axis=1),120)
        contrast=profile[4:-4]-(profile[:-8]+profile[8:])/2
        scores.append((round(float(contrast.max()),3),round(p,3),round(float(np.sort(contrast)[-10:].mean()),3),int(d[contrast.argmax()+4,0])))
    return sorted(scores,reverse=True)


if __name__=="__main__":
    f=shot()
    z=check(f)
    print(z,flattening(f,z)[:8])
