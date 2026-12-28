"""Audit paired tablet results by view, including withheld endpoints."""
from pathlib import Path
import sys
import numpy as np
from key_report import read, MODELS, quantiles


def report(root):
    poses = read(root/"views.csv")
    refs = read(root/"reference.csv")
    trials = read(root/"trials.csv")
    samples = read(root/"samples.csv")
    assert len({p["view"] for p in poses})==len(poses)
    assert {r["view"] for r in refs}=={p["view"] for p in poses}
    assert all(float(p["quality"])>=.65 and float(p["contrast_ratio"])>=1.2 for p in poses)
    assert len({r["case"] for r in refs})==len(refs)
    assert len(trials)==3*len(refs)
    assert len(samples)==sum(int(t["frames"]) for t in trials)
    for r in refs:
        case = r["case"]
        rows = [t for t in trials if t["case"]==case]
        assert len(rows)==3 and {t["model"] for t in rows}==set(MODELS)
        assert len({t["frames"] for t in rows})==1
        start,end = [np.array([float(r[key+"_"+axis]) for axis in "xy"])-[1480,924]
                     for key in ("start","end")]
        theta = np.deg2rad(int(r["angle"]))
        assert 6<np.linalg.norm(end-start)<250
        assert (end-start) @ [np.cos(theta),np.sin(theta)]<0
        assert abs(float(r["held_ms"])-int(r["requested_ms"]))<=30
        assert float(r["sensitivity"])<=2.5
        for t in rows:
            assert np.linalg.norm([float(t["tap_"+k]) for k in "xy"]-start)<.001
            assert np.linalg.norm([float(t["expected_"+k]) for k in "xy"]-end)<.001
            valid = float(t["confidence"])>=.48 and int(t["support"])>=7
            assert valid==bool(t["error"])==bool(int(t["endpoint"]))
            if valid:
                error = np.linalg.norm([float(t[k]) for k in "xy"]-end)
                assert abs(float(t["error"])-error)<.002
            clip = [s for s in samples if s["case"]==case and s["model"]==t["model"]]
            assert [int(s["frame"]) for s in clip]==list(range(int(t["frames"])))
            assert sum(int(s["valid"]) for s in clip)==int(t["valid"])
            assert int(clip[-1]["valid"])==int(t["endpoint"])
            if t["model"]!="sharp":
                assert all(0<float(s["hardware_ms"])<=float(s["network_ms"])+.1 for s in clip)
    print("poses",len(poses),"pans",len(refs),"maximum centroid sensitivity",
          max(float(r["sensitivity"]) for r in refs))
    for p in poses+[{"view":"all"}]:
        label = p["view"]
        cases = {r["case"] for r in refs if label=="all" or r["view"]==label}
        if label!="all":
            assert all(t["pitch"]==p["pitch"] for t in trials if t["case"] in cases)
            moves = {int(r["angle"]):np.array([float(r["end_"+k])-float(r["start_"+k]) for k in "xy"])
                     for r in refs if r["view"]==label}
            print(label,"orbit ratio",p["pitch"],"scale",p["separation"],"planet radius",p["planet_r"])
            if set(moves)==set(range(0,360,45)):
                vertical = [moves[a][1] for a in [90,270]]
                horizontal = [moves[a][0] for a in [0,180]]
                print("mean absolute axial travel x/y",np.round([np.mean(np.abs(horizontal)),
                                                                  np.mean(np.abs(vertical))],2))
        else:
            print(label)
        base = {r["case"]:float(r["error"]) for r in trials
                if r["case"] in cases and r["model"]=="sharp" and r["error"]}
        for model in MODELS:
            selected = [r for r in trials if r["case"] in cases and r["model"]==model]
            errors = {r["case"]:float(r["error"]) for r in selected if r["error"]}
            common = set(errors)&set(base)
            wins = sum(errors[c]<base[c] for c in common)
            vals = list(errors.values())
            stats = np.round([np.mean(vals),np.median(vals),max(vals)],3) if vals else "no endpoints"
            frames = [s for s in samples if s["case"] in cases and s["model"]==model]
            steady = [s for s in frames if int(s["frame"])>0]
            print(model,f"{len(vals)}/{len(cases)}","mean/median/worst",stats,
                  f"wins {wins}/{len(common)}" if model!="sharp" else "baseline",
                  "p50/p95",quantiles(steady,"total_ms"))
            if label=="all":
                print("valid",sum(int(s["valid"]) for s in frames),"/",len(frames),
                      "over 16.67 ms",sum(float(s["total_ms"])>1000/60 for s in steady),"/",len(steady),
                      "network",quantiles(steady,"network_ms"),"hw",quantiles(steady,"hardware_ms"))
                print("lost",[t["case"] for t in selected if not t["error"]])
                if vals:
                    print("worst",max(errors,key=errors.get),max(vals))


if __name__=="__main__":
    report(Path(sys.argv[1]) if len(sys.argv)>1 else Path(__file__).parent/"pretrained"/"views")
