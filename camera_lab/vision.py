"""Screen-space estimates. The sign of a landmark shift is opposite to panning."""
import cv2 as cv
import numpy as np
from device import W, H, PTR, scaled

cv.setNumThreads(3)


def points(gray):
    h, w = gray.shape
    mask = np.zeros_like(gray)
    mask[int(.135*h):int(.73*h), int(.14*w):int(.786*w)] = 255
    mask[:int(.27*h), :int(.18*w)] = 0
    mask[int(.62*h):, int(.64*w):] = 0
    cv.circle(mask, (w//2, h//2), 34, 0, -1)
    # Mask horizontal label borders and connected runs of glyphs.
    edges = cv.Canny(gray, 60, 120)
    bars = cv.morphologyEx(edges, cv.MORPH_OPEN, np.ones((1, 23), np.uint8))
    mask[cv.dilate(bars, np.ones((57, 55), np.uint8)) > 0] = 0
    _, _, stats, _ = cv.connectedComponentsWithStats(cv.dilate(edges, np.ones((5, 9), np.uint8)))
    for x, y, width, height, area in stats[1:]:
        if width >= 24 and (width >= 1.4*height or area > 780):
            mask[max(0,y-10):y+height+14, max(0,x-10):x+width+10] = 0
    seeds = cv.goodFeaturesToTrack(gray, 500, .00018, 10, mask=mask, blockSize=5)
    return seeds.reshape(-1, 2) if seeds is not None else np.empty((0,2),np.float32)


def flow(a, b, p):
    if not len(p):
        return p, np.zeros(0, bool)
    opts = dict(winSize=(21,21), maxLevel=3, minEigThreshold=.000006)
    q, ok, e = cv.calcOpticalFlowPyrLK(a, b, p, None, **opts)
    r, rev, _ = cv.calcOpticalFlowPyrLK(b, a, q, None, **opts)
    keep = (ok.ravel() > 0) & (rev.ravel() > 0) & (e.ravel() < 12)
    return q, keep & (np.linalg.norm(r - p, axis=1) < 1.5)


def estimate(a, b, target=PTR, moving=True):
    """Estimate translation / similarity / affine / projective fits on identical inliers."""
    delta = b-a
    changing = np.linalg.norm(delta,axis=1) > 1.8
    if moving and changing.sum() >= 7:
        a, b = a[changing], b[changing]
    if len(a) < 7:
        return None
    mat, valid = cv.estimateAffinePartial2D(a,b, ransacReprojThreshold=5)
    if mat is None or valid.sum() < max(7, len(a)*.24):
        return None
    mask = valid.ravel().astype(bool)
    # Expand consensus for tilted maps, retaining spread across independent regions.
    pred = a @ mat[:,:2].T + mat[:,2]
    tol = max(6, np.median(np.linalg.norm((b-a)[mask],axis=1))*.22)
    mask |= np.linalg.norm(pred-b,axis=1) <= tol
    a,b = a[mask],b[mask]
    spread = np.ptp(a,axis=0)
    if np.max(spread) < 120:
        return None
    t = np.asarray(target)
    mats = {"translation":np.column_stack((np.eye(2),np.median(b-a,axis=0))), "similarity":mat}
    if np.min(spread)>160 and len(a)>=12:
        mats["affine"] = cv.estimateAffine2D(a,b,ransacReprojThreshold=4)[0]
        if len(a)>=20:
            mats["projective"] = cv.findHomography(a,b,cv.RANSAC,4)[0]
    best = None
    scores = {}
    for kind, m in mats.items():
        if m is None:
            continue
        if len(m)==2:
            m=np.vstack((m,[0,0,1]))
        z=np.column_stack((a,np.ones(len(a)))) @ m.T
        if (z[:,2] <= .1).any():
            continue
        err=np.linalg.norm(z[:,:2]/z[:,2:]-b,axis=1)
        quality=float(np.median(err))
        scores[kind]=quality
        penalty={"translation":0,"similarity":.12,"affine":.26,"projective":.5}[kind]
        if best is None or quality+penalty < best[0]:
            best=(quality+penalty,kind,m,quality)
    _,kind,m,quality=best
    pos=m @ np.r_[t,1]
    if pos[2] <= .1:
        return None
    shift=pos[:2]/pos[2]-t
    return dict(dx=float(shift[0]),dy=float(shift[1]),points=len(a),geometry=kind,
                confidence=round(float(min(1,len(a)/30)/(1+quality/4)),4),
                scale=float(np.sqrt(abs(np.linalg.det(mat[:,:2])))),
                rotation_deg=float(np.degrees(np.arctan2(mat[1,0],mat[0,0]))),
                fit_errors=scores, transform=m.tolist(), span=spread.tolist())


def trajectory(frames, t0, target=PTR):
    t, prev = frames[0]
    p = origin = points(prev)
    scale=np.array([W/prev.shape[1], H/prev.shape[0]])
    rows=[]
    tracks=[]
    for t,gray in frames[1:]:
        q, keep = flow(prev,gray,p)
        p, origin, prev = q[keep], origin[keep], gray
        row=estimate(origin*scale,p*scale,target)
        rows.append(dict(ms=round(1000*(t-t0),2),tracked=len(p),**(row or {})))
        tracks.append((origin*scale,p*scale))
    return rows, tracks
