"""Count kernel APU interrupts on one stationary frame and two batch sizes."""
import functools
from key_replay import run, check, prepare, np
from trace_accelerator import measure
from preflight import record


def inference(frame, model, driver, n):
    rows, _ = run(model, driver, [frame], repeat=n)
    timing = rows[1:,1:4]
    record("stationary.csv",model=model,driver=driver,frames=n,
           total_ms=round(np.median(timing[:,0]),3),network_ms=round(np.median(timing[:,1]),3),
           hw_ms=round(np.median(timing[:,2]),3),points=int(rows[-1,8]))
    return (len(rows) if model!="sharp" else 0), round(rows[:,3].sum(),3)


if __name__=="__main__":
    frame = prepare(check())
    measure("idle",duration_ms=5200)
    for model in ["sharp","xfeat","alike"]:
        for driver,n in ([("reference",24)] if model=="sharp" else
                         [("reference",8),("mdla",8),("mdla",24)]):
            measure(f"{model}-{driver}",workload=functools.partial(inference,frame,model,driver,n),
                    duration_ms=5200)
