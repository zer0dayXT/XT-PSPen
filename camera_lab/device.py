"""SM-X930 camera-only controls. No game images are written to disk."""
import os
import shutil
import subprocess as sp
import threading
import time
from collections import deque

import av
import cv2 as cv
import numpy as np

ADB = [os.getenv("ADB") or shutil.which("adb") or "adb"]
if os.getenv("ANDROID_SERIAL"):
    ADB += ["-s", os.environ["ANDROID_SERIAL"]]
W, H = 2960, 1848
PTR = np.array([1480., 924.])
REMOTE = "psplay.grill.com/com.grill.psplay.RemoteActivity"
CONTROLS = dict(left=(682, 1620), right=(2277, 1620), L2=(153, 153), R2=(2807, 153))
clock = time.perf_counter


def shell(cmd):
    return sp.check_output(ADB + ["shell", cmd], timeout=8).decode(errors="replace").strip()


def focused():
    if REMOTE not in shell("dumpsys activity activities | grep topResumedActivity"):
        raise RuntimeError("PXPlay stream no longer focused")


def neutral():
    return "<no displays touched>" in shell("dumpsys input | grep TouchStatesByDisplay")


def inspect():
    focused()
    if shell("getprop ro.product.model")!="SM-X930":
        raise RuntimeError("Unexpected device")
    views = shell("dumpsys activity " + REMOTE)
    if not all(token in views for token in ("0,91-2960,1756", "0,0-2960,1848",
               "455,1393-910,1848", "2050,1393-2505,1848", "40,40-267,267", "188,40-415,267")):
        raise RuntimeError("Unexpected video or controller geometry")
    if not neutral():
        raise RuntimeError("Touch already active")
    if "PSPen hover pointer" in shell("dumpsys window windows | grep 'Window #'"):
        raise RuntimeError("Pause PSPen mapping before using the lab")


def scaled(frame, xy):
    return np.asarray(xy) * np.array([frame.shape[1] / W, frame.shape[0] / H])


def crop(frame, x, y, w, h):
    (x1, y1), (x2, y2) = np.rint(scaled(frame, [[x, y], [x+w, y+h]])).astype(int)
    return frame[y1:y2, x1:x2]


def paused(frame):
    # Two orange vertical bars at the left of the date. Require dark gap.
    region = cv.resize(crop(frame, 36, 1690, 46, 50), (46, 50))
    b, g, r = region[9:39].astype(float).mean(axis=0).T
    orange = (r > 170) & (r - b > 65)
    return bool(orange[7:18].sum() >= 5 and orange[26:39].sum() >= 5 and
                min(r[9:17].mean(), r[28:36].mean()) - r[19:24].mean() > 25)


def reticle(frame):
    patch = cv.cvtColor(cv.resize(crop(frame, 1432, 876, 96, 96), (96, 96)), cv.COLOR_BGR2GRAY)
    # Four thin radial arms, either polarity, with tolerance for compression.
    best = (0., 0, 0)
    for polarity in (1, -1):
        a = patch.astype(float) * polarity
        for dy in range(-3, 4):
            for dx in range(-3, 4):
                y, x = 48 + dy, 48 + dx
                arms = []
                for plane, i, j in ((a, y, x), (a.T, x, y)):
                    line = plane[i, :] - (plane[i-5, :] + plane[i+5, :]) / 2
                    arms.extend([line[j-22:j-7].mean(), line[j+8:j+23].mean()])
                score = np.mean(np.clip(arms, -20, 90))
                if score > best[0]:
                    best = (float(score), dx, dy)
    return best


class Video:
    """Decode raw AVC over USB. Timestamp arrival before decoding each chunk."""
    def __init__(self, full_rate=False):
        self.full_rate = full_rate
        self.frames = deque(maxlen=360 if full_rate else 82)
        self.proc = None
        self.closed = False

    def __enter__(self):
        inspect()
        threading.Thread(target=self.read, daemon=True).start()
        for _ in range(100):
            if len(self.frames) >= 4:
                return self
            time.sleep(.05)
        self.close()
        raise RuntimeError("No live video")

    def read(self):
        while not self.closed:
            p = self.proc = sp.Popen(ADB + ["exec-out", "screenrecord", "--output-format=h264",
                "--size", "1280x800" if self.full_rate else "1920x1200",
                "--bit-rate", "20M", "--time-limit", "0", "-"],
                stdout=sp.PIPE, bufsize=0)
            decoder = av.CodecContext.create("h264", "r")
            decoder.thread_count = 1
            try:
                while not self.closed and (chunk := p.stdout.read(65536)):
                    now = clock()
                    for packet in decoder.parse(chunk):
                        for frame in decoder.decode(packet):
                            bgr = frame.to_ndarray(format="bgr24")
                            if self.full_rate or not self.frames or now-self.frames[-1][0] >= .035:
                                self.frames.append((now, bgr))
            finally:
                if p.poll() is None:
                    p.terminate()
                p.wait()
                p.stdout.close()
            if not self.frames:
                return

    def latest(self):
        if not self.frames or clock() - self.frames[-1][0] > .45:
            raise RuntimeError("Stale capture")
        return self.frames[-1]

    def close(self):
        self.closed = True
        if self.proc and self.proc.poll() is None:
            self.proc.terminate()

    def __exit__(self, *exc):
        self.close()


def guard(video):
    inspect()
    return map_frame(video)


def map_frame(video):
    # A pulsing gold cursor over a bright star can fade for several frames.
    for _ in range(35):
        _,frame=video.latest()
        if not paused(frame):
            break
        if reticle(frame)[0]>=12:
            return frame
        time.sleep(.045)
    raise RuntimeError("Paused HUD or map cursor not confirmed")


if __name__ == "__main__":
    with Video() as video:
        time.sleep(1.5)
        t, f = video.latest()
        print("frames", len(video.frames), "age", clock()-t, "pause", paused(f), "cursor", reticle(f))
        print("interarrival ms", np.percentile(np.diff([r[0] for r in list(video.frames)])*1000,[10,50,90,99]))
        print("pause red", cv.resize(crop(f,36,1690,46,50),(46,50))[9:39,:,2].mean(0).astype(int))
