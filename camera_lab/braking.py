"""Use the rendered stick and the independently detected blue planet on the same frames."""
from precision import *

def metrics():
    trials=list(csv.DictReader(open(DATA/"motion.csv")))
    for edge in csv.DictReader(open(DATA/"edges.csv")):
        i=int(edge["trial"])
        record=trials[i-1]
        a=np.array(json.loads(edge["samples"]))
        b=np.array(json.loads(record["samples"]))
        t=b[:,0]
        u=b[-1,1:]-b[0,1:]
        s=(b[:,1:]-b[0,1:])@(u/np.linalg.norm(u))
        active=a[:,1]>.6*a[:,1].max()
        start,end=a[active,0][[0,-1]]
        released=a[np.where(active)[0][-1]+1,0]
        on=t[s>1][0]
        rest=t[s<s[-1]-1][-1]
        mid=(t>on+40)&(t<rest-35)
        speed=np.polyfit(t[mid]/1000,s[mid],1)[0]
        tail=s[-1]-np.interp(released,t,s)
        # 50 ms averages reduce the jitter of a one-frame derivative.
        def v(x): return (np.interp(x+50,t,s)-np.interp(x,t,s))*20
        print(i,record["percent"],record["angle"],*[round(x,1) for x in
            (on-start,rest-end,speed,tail,tail/speed*1000,v(on-25),v(rest-25))])

if __name__=="__main__": metrics()
