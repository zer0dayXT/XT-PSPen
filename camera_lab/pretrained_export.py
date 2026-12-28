"""Pack pinned upstream weights into the lab-only NHWC wire format. No training."""
import hashlib
from pathlib import Path
import struct
import torch

FILES = {
    "xfeat.pt": "0f5187fd7bedd26c7fe6acc9685444493a165a35ecc087b33c2db3627f3ea10b",
    "alike-t.pth": "c0840329a6b88518d914b03af2be956f5607055a389ba17441db02bb94f7d12e",
    "model.py": "d9a665f18fcea5eaf3e278925e1a92103afcba9051e05b2334f3daa29f411964",
    "alnet.py": "e04f2fee119f4d585293c133f45eaa86b4475ed4fa318e37af23e7032cb9771c",
}
ROOT = Path("artifacts/keysbench")


def checked(name):
    path = ROOT / name
    if hashlib.sha256(path.read_bytes()).hexdigest() != FILES[name]:
        raise ValueError(f"Unexpected digest for {name}")
    return path


def weights(name):
    return torch.load(checked(name), map_location="cpu", weights_only=True)


def pack(name):
    xfeat = name == "xfeat"
    state = weights("xfeat.pt" if xfeat else "alike-t.pth")
    buf = bytearray()

    def layer(key, bn=None, unfold=False):
        w = state[key + ".weight"]
        b = state.get(key + ".bias", torch.zeros(w.shape[0]))
        if bn:
            scale = state.get(bn + ".weight", 1) / (state[bn + ".running_var"] + 1.e-5).sqrt()
            b = (b - state[bn + ".running_mean"]) * scale + state.get(bn + ".bias", 0)
            w = w * scale[:, None, None, None]
        if unfold:
            # One learned 1x1 over each unfolded 8x8 window.
            w = w.reshape(-1, 1, 8, 8)
        buf.extend(struct.pack("<4i", *w.shape))
        buf.extend(w.permute(0, 2, 3, 1).numpy().tobytes())
        buf.extend(b.numpy().tobytes())

    if xfeat:
        layer("skip1.1")
        for group, n in zip(("block1", "block2", "block3", "block4", "block5",
                             "block_fusion", "heatmap_head", "keypoint_head"), (4, 2, 3, 3, 4, 2, 2, 3)):
            for i in range(n):
                base = f"{group}.{i}.layer."
                layer(base+"0", base+"1", group == "keypoint_head" and i == 0)
            if group.endswith(("fusion", "head")):
                layer(f"{group}.{n}")
    else:
        for i in range(1, 5):
            prefix = f"block{i}."
            if i != 1:
                layer(prefix+"downsample")
            for j in ("1", "2"):
                layer(prefix+"conv"+j, prefix+"bn"+j)
            layer(f"conv{i}")
        buf.extend(state["convhead2.weight"].numpy().tobytes())
    (ROOT / (name+".bin")).write_bytes(buf)
    print(name, len(buf), hashlib.sha256(buf).hexdigest())


if __name__ == "__main__":
    for model in ("xfeat", "alike"):
        pack(model)
