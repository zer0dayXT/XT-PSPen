"""Rebuild all numerical summaries from captured trials. No generated training examples."""
import json
from itertools import groupby
from pathlib import Path
import numpy as np
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from sklearn.gaussian_process import GaussianProcessRegressor
from sklearn.gaussian_process.kernels import RBF,WhiteKernel
from sklearn.linear_model import Ridge
from sklearn.pipeline import make_pipeline
from sklearn.preprocessing import StandardScaler,PolynomialFeatures,SplineTransformer,FunctionTransformer
from sklearn.neighbors import KNeighborsRegressor
from model import observations,lookup_table,rows,ROOT


def metrics(x):
    a=np.abs(x)
    return dict(n=len(a),mean=float(a.mean()),median=float(np.median(a)),max=float(a.max()),
                p95=float(np.percentile(a,95)),p99=float(np.percentile(a,99)))


def compare(samples):
    # Block by requested command. Different repeat shots of the same command
    # may never appear on both sides of a fold.
    x=np.array([[float(r["requested_ms"])/200,float(r["magnitude"])] for r in samples])
    y=np.array([float(r["distance"]) for r in samples])
    groups=np.unique(x,axis=0)
    if len(groups)<5:
        return {}
    models={"linear":None,"quadratic":PolynomialFeatures(2,include_bias=False),
            "piecewise":FunctionTransformer(lambda z: np.c_[z,np.maximum(z-.25,0),np.maximum(z-.5,0)]),
            "log":FunctionTransformer(np.log1p),"exponential":FunctionTransformer(lambda z: np.exp(np.minimum(z,4))),
            "power":FunctionTransformer(np.log),"spline":SplineTransformer(n_knots=3,degree=3)}
    fits={k:make_pipeline(v,StandardScaler(),Ridge(alpha=1.)) for k,v in models.items()}
    fits["nearest"]=KNeighborsRegressor(1)
    fits["gaussian_process"]=GaussianProcessRegressor(kernel=RBF([.5,.25])+WhiteKernel(.08),
        normalize_y=True,optimizer=None)
    scores={}
    for name,model in fits.items():
        residual=[]
        for g in groups:
            mask=(x==g).all(axis=1)
            train=np.log(np.maximum(.1,y)) if name=="power" else y
            model.fit(x[~mask],train[~mask])
            prediction=model.predict(x[mask])
            if name=="power":
                prediction=np.exp(prediction)
            residual.extend(prediction-y[mask])
        scores[name]=metrics(np.array(residual))
    return scores


def render(data=ROOT/"data",out=ROOT/"results"):
    out.mkdir(exist_ok=True,parents=True)
    eligible=list(observations(data))
    table=list(lookup_table(data))
    (out/"commands.json").write_text(json.dumps(table,indent=2))
    report={}
    for view,state in sorted({(r["view"],r["zoom"]) for r,j in eligible}):
        subset=[(r,j) for r,j in eligible if (r["view"],r["zoom"])==(view,state)]
        right=[r for r,j in subset if float(r["stick_x"])>0 and abs(float(r["stick_y"]))<.0001]
        stats={}
        for key in ["onset_ms","settle_ms","sync_halfwidth_ms"]:
            values=[float(r[key]) for r,j in subset if r[key] and r["status"]=="stable"]
            if values:
                stats[key]=metrics(np.array(values))
        overhead=[float(r["measured_ms"])-float(r["requested_ms"]) for r,j in subset]
        stats.update(hold_bias_ms=float(np.mean(overhead)),hold_jitter_ms=float(np.std(overhead)),
                     duration_strength_cv=compare(right))
        report[view+"_"+state]=stats
        if not right:
            continue
        x=np.array([float(r["requested_ms"]) for r in right])
        y=np.array([float(r["magnitude"])*100 for r in right])
        z=np.array([float(r["distance"]) for r in right])
        fig=plt.figure(figsize=(12,7),layout="constrained")
        fig.suptitle(f"{view.title()}  /  {state}     Rightward camera probes",fontsize=16)
        ax=fig.add_subplot(221)
        for s in np.unique(y):
            ax.scatter(x[y==s],z[y==s],label=f"{s:g}%",alpha=.6)
        ax.set(xlabel="Requested hold (ms)",ylabel="Center travel (px)")
        ax.legend(ncols=3,fontsize=8)
        ax=fig.add_subplot(223)
        for hold in np.unique(x):
            ax.scatter(y[x==hold],z[x==hold],label=f"{hold:g} ms",alpha=.6)
        ax.set(xlabel="Stick travel (%)",ylabel="Center travel (px)")
        ax.legend(ncols=3,fontsize=8)
        ax=fig.add_subplot(122,projection="3d")
        ax.scatter(x,y,z,c=z,cmap="viridis")
        pts=np.unique(np.c_[x,y],axis=0)
        if np.linalg.matrix_rank(pts-pts.mean(axis=0))==2:
            levels=[np.median(z[(x==i)&(y==j)]) for i,j in pts]
            ax.plot_trisurf(*pts.T,levels,alpha=.35,cmap="viridis")
        ax.set(xlabel="Hold (ms)",ylabel="Stick (%)",zlabel="Travel (px)",title="Points measured · facets interpolated")
        fig.savefig(out/f"{view}_{state}.png",dpi=140)
        plt.close(fig)
    (out/"diagnostics.json").write_text(json.dumps(report,indent=2))
    if (data/"validation.csv").exists():
        trials=list(rows(data/"validation.csv"))
        for stage in ("first","corrected"):
            chosen=[r for r in trials if r[stage] and r["verified"]=="True"]
            if not chosen:
                continue
            errors=np.array([float(r[stage]) for r in chosen])
            summary=metrics(errors)
            summary["x"]=metrics(np.array([float(r[stage+"_x"]) for r in chosen]))
            summary["y"]=metrics(np.array([float(r[stage+"_y"]) for r in chosen]))
            for key in ("zoom","tilt","rotation","view","region"):
                summary[key]={str(k):metrics(np.array([float(r[stage]) for r in grp])) for k,grp in
                              groupby(sorted(chosen,key=lambda r:r[key]),key=lambda r:r[key])}
            (out/f"{stage}.json").write_text(json.dumps(summary,indent=2))
            coords=np.array([[float(r["x"]),float(r["y"])] for r in chosen])
            fig,ax=plt.subplots(layout="constrained")
            mesh=ax.hexbin(*coords.T,C=errors,reduce_C_function=np.mean,gridsize=12,mincnt=1,
                           extent=(0,2960,91,1756),cmap="magma")
            ax.set(xlim=(0,2960),ylim=(1756,91),title=f"{stage.title()} error · {len(chosen)} observed targets")
            fig.colorbar(mesh,label="Mean residual (px)")
            fig.savefig(out/f"{stage}.png")
            plt.close(fig)
    print(len(eligible),"observations,",len(table),"commands with five verified returns")


if __name__=="__main__":
    render()
