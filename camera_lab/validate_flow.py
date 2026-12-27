from flow import *

def validate(plan,pitch=.36,tag="wide"):
    for angle,ms in plan:
        frames,t0,mark,end,held=observation(angle,ms)
        if end is None or abs(held-ms)>35:raise RuntimeError("Missing planet or timing")
        values=run(frames,t0,mark-PTR,pitch)
        error=np.linalg.norm(values[-1,1:3]-(end-PTR))
        row=dict(view=tag,angle=angle,ms=held,start_x=round(mark[0],1),start_y=round(mark[1],1),
            dx=round(end[0]-mark[0],1),dy=round(end[1]-mark[1],1),
            tracked_dx=round(values[-1,1]+PTR[0]-mark[0],1),tracked_dy=round(values[-1,2]+PTR[1]-mark[1],1),
            miss=round(error,1),frames=len(values),lost=sum(values[:,3]<.48),median_ms=round(np.median(values[:,7]),2),
            fps=round((len(values)-1)/(frames[-1][0]-frames[0][0]),1),gradient=values[-1,-1])
        print(row,flush=True)
        record("validation.csv",**row)
        if np.linalg.norm(end-mark)>440: break

if __name__=="__main__":
    validate([(270,335),(90,335),(225,420),(45,420),(315,450),(135,450),(180,500),(0,500)])
