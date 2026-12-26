"""Independent Sol target detector. Fit the luminous limb, ignoring HUD occlusion."""
import numpy as np
import cv2 as cv
from device import PTR, W,H,guard


def solar_disk(frame):
    scale=np.array([frame.shape[1]/W,frame.shape[0]/H])
    center=np.rint(PTR*scale).astype(int)
    origin=center-[130,130]
    x,y=origin
    b,g,r=cv.split(frame[y:y+261,x:x+261].astype(np.float32))
    light=np.clip((g-158)/60,0,1)*np.clip((r-b-40)/55,0,1)*np.clip((r-208)/35,0,1)
    iy,ix=np.indices((69,69))
    dist=np.hypot(ix-34,iy-34)
    # The Sun's bright limb is near 38 display px in the Sol-C pose.
    # Look for the largest coherent arc, tolerating occultation by fleet labels.
    kernel=np.where((dist<25)&(dist>21),1.,np.where((dist>26)&(dist<30),-1.,0)).astype(np.float32)
    response=cv.matchTemplate(light,kernel,cv.TM_CCORR)
    _,best,_,pos=cv.minMaxLoc(response)
    if best<85:
        raise ValueError(f"No solar disk ({best:.1f})")
    q=np.array(pos)+34
    theta=np.arange(128)*2*np.pi/128
    uv=np.c_[np.cos(theta),np.sin(theta)]
    for _ in range(5):
        radii=np.arange(17,32,.25)
        grid=(q+uv[:,None]*radii[None,:,None]).astype(np.float32)
        # Detect a bright yellow inner surface followed by a darker corona.
        ray=cv.remap(g,grid,None,cv.INTER_LINEAR)
        mask=cv.remap(light,grid,None,cv.INTER_LINEAR)
        fall=(ray[:,:-10]-ray[:,10:])*mask[:,:-10]
        j=fall.argmax(axis=1)
        radius=radii[j+5]
        ok=(fall.max(axis=1)>26)&(np.abs(radius-24)<(5 if _==0 else 3.5))
        if ok.sum()<24 or np.linalg.cond(uv[ok])>3:
            raise ValueError(f"Limb occluded ({ok.sum()}/128 rays)")
        # A partial arc cannot independently constrain all three circle parameters.
        # Weak radius prior applies only to this one registered scale.
        mat=np.vstack([np.c_[uv[ok],np.ones(ok.sum())],[0,0,3]])
        fit=np.linalg.lstsq(mat,np.r_[radius[ok],3*24.5],rcond=None)[0]
        q=q+fit[:2]
    if np.linalg.norm(fit[:2])>.9 or abs(fit[2]-24)>3:
        raise ValueError("No consistent solar limb")
    return (q+origin)/scale,fit[2]/scale.mean(),int(ok.sum())


def disk(video):
    guard(video)
    readings=[]
    for _,frame in list(video.frames)[-10::2]:
        try:
            readings.append(solar_disk(frame)[0])
        except ValueError:
            pass
    if len(readings)<3 or np.max(np.std(readings,axis=0))>1.5:
        raise ValueError("Solar position uncertain")
    return np.median(readings,axis=0)


if __name__=="__main__":
    from device import Video
    import time
    with Video() as video:
        time.sleep(1)
        print(solar_disk(guard(video)))
        print(disk(video))
