"""Replay static pose acquisition without sending any game inputs."""
import csv
from pathlib import Path
import subprocess as sp
import sys
import av

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from geometry_clips import prepare

clips = {
    "104609": [0, 3, 5, 7, 9, 12, 14, 16],
    "104811": [0, 2, 5, 9, 13, 16, 23, 30, 36, 41],
    "104919": [0, 1, 2, 3, 4, 5, 7, 9, 12, 14, 16, 19, 20, 23, 25],
    "105953": list(range(0, 67, 3)),
    "085437": [0, 1.87, 2, 2.2, 2.6, 3, 5, 5.2, 5.54, 7.74, 11.81, 16.55, 17, 18],
    "085227": [17, 33, 45, 56, 66],
    "085605": [0, 6, 11, 13],
}

mode = "--radii" if "--radii" in sys.argv else "--poses"
with sp.Popen(["dotnet", sys.argv[1], mode], stdin=sp.PIPE, stdout=sp.PIPE) as runner:
    print("clip,time,core,arcs,elapsed_ms" + (",radii" if mode == "--radii" else ""), flush=True)
    for clip, times in clips.items():
        path, = Path("PS5a" if clip.startswith("10") else "PS5").rglob("*" + clip + ".webm")
        with av.open(str(path)) as video:
            s = video.streams.video[0]
            s.codec_context.thread_type = 'AUTO'
            s.codec_context.thread_count = 6
            for t in times:
                video.seek(int(t / float(s.time_base)), stream=s)
                f = next((f for f in video.decode(s) if f.time + .008 >= t), None)
                if f is None:
                    break
                runner.stdin.write(b"\1" + prepare(f).tobytes())
                runner.stdin.flush()
                line = runner.stdout.readline().decode().strip()
                if not line:
                    raise RuntimeError("Missing pose")
                print(f"{clip},{f.time:.2f},{line}", flush=True)
    runner.stdin.close()
