"""Paired tablet-only feature benchmark. Frames never leave RAM."""
import socket
import struct
import zlib
import subprocess as sp
from pathlib import Path
import numpy as np
from ai_replay import ADB, CHANNEL, PACKAGE, check, prepare

WEIGHTS = Path("artifacts/keysbench")


def run(model, driver, frames, tap=(0,-380), pitch=.766, repeat=0, verify=False, compressed=False):
    data = b"" if model == "sharp" else (WEIGHTS / (model+".bin")).read_bytes()
    with socket.socket() as listener:
        listener.bind(("127.0.0.1",0))
        listener.listen(1)
        listener.settimeout(12)
        sp.run(ADB+["reverse","--no-rebind",CHANNEL,"tcp:"+str(listener.getsockname()[1])],check=True)
        try:
            proc = sp.Popen(ADB+["shell","am","broadcast","--include-stopped-packages","-n",PACKAGE+"/.Runner",
                                 "--es","mode",f"keys-{model}-{driver}"],stdout=sp.DEVNULL)
            count = repeat or len(frames)
            with listener.accept()[0] as conn:
                conn.settimeout(22)
                signature = 0x38505350 if compressed else 0x37505350
                conn.sendall(struct.pack('<Iifff??',signature,count,*tap,pitch,bool(repeat),verify)+data)
                rows, outputs = [], []
                with conn.makefile("r") as fp:
                    status = fp.readline().strip()
                    if not status.startswith('ready,') or (model != "sharp" and driver not in status):
                        raise RuntimeError(status or 'No response during compile')
                    for i in range(count):
                        if not repeat or i==0:
                            f = frames[i]
                            assert f.shape == (600,960,4) and f.dtype == np.uint8
                            if compressed:
                                packed = zlib.compress(f.tobytes(),1)
                                conn.sendall(struct.pack('<I',len(packed))+packed)
                            else:
                                conn.sendall(f.tobytes())
                        line = fp.readline()
                        if not line.startswith("frame,"):
                            raise RuntimeError(line or "Probe lost")
                        rows.append(np.fromstring(line[6:],sep=','))
                        if verify and i==0 and model != "sharp":
                            for _ in range(3 if model=="xfeat" else 4):
                                line = fp.readline()
                                if not line.startswith("samples,"):
                                    raise RuntimeError(line)
                                outputs.append(np.fromstring(line[8:],sep=','))
                    if fp.readline().strip() != "done":
                        raise RuntimeError("Incomplete run")
            if proc.wait(timeout=8):
                raise RuntimeError("Probe stopped")
        finally:
            sp.run(ADB+["reverse","--remove",CHANNEL],check=True)
    return np.array(rows),outputs


def reference(model, frame):
    import torch
    import importlib.util
    from pretrained_export import checked, weights

    name = "model.py" if model=="xfeat" else "alnet.py"
    spec = importlib.util.spec_from_file_location("upstream",checked(name))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    rgb = torch.from_numpy(frame[88:472,96:736,:3].copy()).permute(2,0,1)[None].float()/255
    outputs = []
    with torch.inference_mode():
        if model=="xfeat":
            net = module.XFeatModel()
            net.load_state_dict(weights("xfeat.pt"))
            net.eval()
            net.heatmap_head[3] = torch.nn.Identity()  # sigmoid runs on tablet CPU
            desc,keys,heat = net(rgb)
            outputs = [desc,heat,keys]
        else:
            net = module.ALNet(8,16,32,64,64,True)
            net.load_state_dict(weights("alike-t.pth"))
            net.eval()
            def save(layer, args, result):
                outputs.append(result.relu())
            for i in range(1,5):
                getattr(net, "conv"+str(i)).register_forward_hook(save)
            net(rgb)
    flat = [a.permute(0,2,3,1).reshape(-1).numpy() for a in outputs]
    return [a[np.arange(1024)*65537 % a.size].astype(float) for a in flat]


def parity(frame):
    from preflight import record
    failed = []
    for model in ["xfeat","alike"]:
        expected = reference(model,frame)
        for driver in ["reference","mdla","neuron"]:
            try:
                rows, outputs = run(model,driver,[frame],repeat=2,verify=True)
                for i,(ref,device) in enumerate(zip(expected,outputs,strict=True)):
                    err = np.linalg.norm(ref-device)/max(np.linalg.norm(ref),1e-10)
                    diff = np.max(np.abs(ref-device))
                    print(model,driver,i,round(err,6),round(diff,6),rows[-1,1:4],flush=True)
                    record("parity.csv",model=model,driver=driver,output=i,relative_l2=round(err,8),max_abs=round(diff,8))
                    if not err < (1e-4 if driver=="reference" else .01):
                        failed.append((model,driver,i))
            except Exception as e:
                print(model,driver,repr(e),flush=True)
                failed.append((model,driver))
    if failed:
        raise RuntimeError(f"Parity checks failed for {failed}")


if __name__=="__main__":
    parity(prepare(check()))
