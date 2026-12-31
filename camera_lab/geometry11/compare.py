"""For PSPEN_STICK_TEST only. Verify Compare button coordinates on device first."""
from measure import *
from preflight import shot
import csv

def match(a,b):
    # Vote over all centroid pairs. No target offset goes into this fit.
    delta=(a[:,None,:]-b).reshape(-1,2)
    bins,count=np.unique(np.rint(delta/6),return_counts=True,axis=0)
    center=6*bins[count.argmax()]
    for radius in (6,3,2):
        group=delta[np.linalg.norm(delta-center,axis=1)<radius]
        if len(group)<10: raise ValueError("Too few consistent landmarks")
        center=np.median(group,0)
    return center*2960/1280,len(group),np.median(np.linalg.norm(group-center,axis=1))*2960/1280

def check(bounds):
    if REMOTE not in shell("dumpsys window|grep mCurrentFocus") or not neutral():
        raise ValueError("Not focused or touch active")
    if bounds not in shell("dumpsys input|grep 'PSPen controls'|head -1"):
        raise ValueError("Unexpected toolbar")
    f=shot()
    if not paused(f) or reticle(f)[0]<12: raise ValueError("Check paused map")
    a=rocks(cv.resize(f,(1280,800),interpolation=cv.INTER_AREA))
    if len(a)<15: raise ValueError("Missing asteroid belt")
    return a

def comparison(first,last,x,left,right,path,live=False):
    bounds=f'frame=[1691,{left}][1775,{right}]'
    a=check(bounds)
    for i in range(first,last):
        if not (0<=i<24 and left+500<x<left+740): raise ValueError()
        if REMOTE not in shell("dumpsys window|grep mCurrentFocus") or not neutral(): raise ValueError()
        if bounds not in shell("dumpsys input|grep 'PSPen controls'|head -1"): raise ValueError()
        shell(f'input tap {x} 115')
        time.sleep(2.7 if live else .95)
        logs=shell('logcat -d --pid=$(pidof -s com.zer0dayxt.pspen.geometry) -s PSPen:I |tail -90')
        native=(i//2+i//4)%2==1
        if f'Stick trial {i} native={native}' not in logs: raise ValueError("Trial did not start")
        tail=logs.split(f'Stick trial {i} native={native}')[-1]
        if live and 'Map arrived' not in tail and 'Live stopped' not in tail:
            raise ValueError("Live journey did not finish")
        if not live and f'Stick trial complete {i} elapsed=' not in logs: raise ValueError("No neutral")
        b=check(bounds)
        travel,n,mad=match(a,b)
        target=np.array([[154,0],[0,122],[104,88],[42,-30],[161,-46],[0,54]][i//4])*(-1 if i%2 else 1)
        error=np.linalg.norm(target-travel)
        print(i,native,target,travel.round(2),n,round(mad,2),round(error,1),flush=True)
        with open(path,'a',newline='') as f:
            csv.writer(f).writerow([i,int(native),*target,*travel.round(2),n,round(mad,2),round(error,2)])
        if error>90: raise ValueError('Check landing')
        a=b

if __name__=='__main__':
    comparison(*map(int,sys.argv[1:6]),sys.argv[6],'--live' in sys.argv)
