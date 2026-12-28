"""Validate and summarize paired numeric results. No device or model files needed."""
from collections import Counter
import csv
from pathlib import Path
import sys
import numpy as np

MODELS = ("sharp", "xfeat", "alike")


def read(path):
    with path.open(newline="") as fp:
        return list(csv.DictReader(fp))


def quantiles(rows, col):
    values = np.array([float(r[col]) for r in rows])
    assert np.isfinite(values).all()
    return np.percentile(values, [50,95]).round(3)


def report(root):
    parity = read(root / "parity.csv")
    interrupts = read(root / "interrupts.csv")
    samples = read(root / "samples.csv")
    trials = read(root / "trials.csv")
    refs = {r["case"]:r for r in read(root / "references.csv")}
    assert {r["mode"] for r in interrupts} == {
        "idle","sharp-reference","xfeat-reference","alike-reference","xfeat-mdla","alike-mdla"}
    for row in interrupts:
        assert int(row["irq_count"])>0
        if not row["mode"].endswith("-mdla"):
            assert int(row["apu_ipi"])==0
    for model in MODELS[1:]:
        for driver in ("mdla","reference","neuron"):
            outputs = [r for r in parity if r["model"]==model and r["driver"]==driver]
            assert sorted(int(r["output"]) for r in outputs)==list(range(3 if model=="xfeat" else 4))
            assert all(float(r["relative_l2"])<(.0001 if driver=="reference" else .01) for r in outputs)
        device = [r for r in parity if r["model"]==model and r["driver"]=="mdla"]
        rel = max(float(r["relative_l2"]) for r in device)
        assert rel<.01
        irqs = sorted((int(r["calls"]),int(r["apu_ipi"])) for r in interrupts if r["mode"]==model+"-mdla")
        assert len(irqs)==2 and irqs[1][1]>irqs[0][1]>0
        print(model,"max relative L2",rel,"calls and interrupts",irqs)

    assert len(samples)==sum(int(r["frames"]) for r in trials)
    assert set(refs)=={r["case"] for r in trials if not r["case"].startswith("rings")}
    for case in sorted({r["case"] for r in trials}):
        rows = [r for r in trials if r["case"]==case]
        assert Counter(r["model"] for r in rows)==Counter(MODELS)
        if case in refs:
            ref = refs[case]
            direct = case.startswith("direct")
            angle = int(case[6:] if direct else case[3:])
            duration = 320 if angle%180==90 else 210 if angle%180==0 else 265
            assert abs(float(ref["hold_ms"])-duration)<=30
            start,end = [np.array([float(ref[key+"_"+axis]) for axis in "xy"])-[1480,924]
                         for key in ("start","end")]
            assert (end-start) @ np.array([np.cos(np.deg2rad(angle)),np.sin(np.deg2rad(angle))])<0
            tap = np.array([float(rows[0]["tap_"+axis]) for axis in "xy"])
            if direct:
                assert np.linalg.norm(tap-start)<.002
                expected = end
            else:
                def flatten(p):
                    return p/(1+.000393*p[1])
                q = flatten(tap)+flatten(end)-flatten(start)
                expected = q/(1-.000393*q[1])
            assert np.linalg.norm(expected-[float(rows[0]["expected_"+axis]) for axis in "xy"])<.005
        for key in ["tap_x","tap_y","expected_x","expected_y","frames","pitch"]:
            assert len({r[key] for r in rows})==1
        for row in rows:
            clip = [r for r in samples if r["case"]==case and r["model"]==row["model"]]
            assert [int(r["frame"]) for r in clip]==list(range(int(row["frames"])))
            assert sum(int(r["valid"]) for r in clip)==int(row["valid"])
            assert clip[-1]["valid"]==row["endpoint"]
            assert bool(row["error"])==bool(int(row["endpoint"]))
            if row["error"]:
                e = np.hypot(*[float(row[k])-float(row["expected_"+k]) for k in ("x","y")])
                assert abs(e-float(row["error"]))<.002
            if row["model"]!="sharp":
                assert all(0<float(r["hardware_ms"])<=float(r["network_ms"])+.1 for r in clip)
    for group in ("sol","direct","rings"):
        rows = [r for r in trials if r["case"].startswith(group)]
        if not rows:
            continue
        base = {r["case"]:float(r["error"]) for r in rows if r["model"]=="sharp" and r["error"]}
        print(group, "trials per method",len(rows)//3)
        for model in MODELS:
            selected = [r for r in rows if r["model"]==model]
            errors = {r["case"]:float(r["error"]) for r in selected if r["error"]}
            pairs = set(base)&set(errors)
            wins = sum(errors[key]<base[key] for key in pairs)
            vals = list(errors.values())
            stats = np.round([np.median(vals),np.mean(vals),max(vals)],3) if vals else "no endpoints"
            print(model,len(errors),"median/mean/worst",stats,
                  f"wins {wins} of {len(pairs)}" if model!="sharp" else "baseline")
    for model in MODELS:
        real = [r for r in samples if r["model"]==model and not r["case"].startswith("rings")]
        steady = [r for r in real if int(r["frame"])>0]
        if steady:
            print(model,"valid",sum(int(r["valid"]) for r in real),"/",len(real),
                  "over 16.67 ms",sum(float(r["total_ms"])>1000/60 for r in steady),
                  "steady frames",len(steady),"ms p50/p95",
                  {c:quantiles(steady,c).tolist() for c in ("total_ms","network_ms","hardware_ms")})
        blank = [r for r in samples if r["case"].startswith("rings") and r["model"]==model
                 and int(r["frame"]) in (12,13)]
        if blank:
            print(model,"false support on blank frames",sum(int(r["valid"]) for r in blank))


if __name__=="__main__":
    report(Path(sys.argv[1]) if len(sys.argv)>1 else Path(__file__).parent / "pretrained")
