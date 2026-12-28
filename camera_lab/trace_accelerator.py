"""Count generic Perfetto events around a single isolated NNAPI run in RAM."""
import sys
import subprocess as sp
from collections import Counter
import time
from perfetto.protos.perfetto.trace.perfetto_trace_pb2 import Trace
from device import ADB, shell

EVENTS = ("mdw_ap_events/mdw_ap_cmd", "mdw_rv_events/mdw_rv_cmd",
          "mdw_rv_events/mdw_rv_subcmd", "met_mdlasys_events/mdla_cmd_enter",
          "met_mdlasys_events/mdla_cmd_leave", "apupwr_events/apupwr_dvfs",
          "apusys_rv_events/apusys_rv_ipi_send","vpu_events/vpu_cmd",
          "power/clock_enable","power/clock_set_rate","power/wakeup_source_activate",
          "power/power_domain_target","irq/irq_handler_entry")
def measure(mode,frame=None,workload=None,duration_ms=None):
    mode,_,n=mode.partition("/")
    count=int(n or 36)
    if not 3<=count<=96:raise ValueError("Frame count must be 3 to 96")
    vision = mode in ("sparse-mdla","sparse-neuron","sparse-reference")
    if not vision and workload is None and mode not in ("mdla","neuron","dsp","reference","idle"):
        raise ValueError(mode)
    if vision:
        from ai_replay import check, prepare, send
        if frame is None: frame=prepare(check())
    duration=duration_ms or (8500 if vision and count>48 else 4200)
    cfg = """buffers: { size_kb: 16384 }
duration_ms: %d
data_sources: { config: { name: "linux.ftrace" ftrace_config: {
""" % duration + ''.join(' ftrace_events: "' + name + '"\n' for name in EVENTS) + '} } }'
    proc = sp.Popen(ADB+["shell","-T","perfetto","--txt","-c","-","-o","-"],
                    stdin=sp.PIPE,stdout=sp.PIPE,stderr=sp.PIPE)
    proc.stdin.write(cfg.encode())
    proc.stdin.close()
    proc.stdin=None
    time.sleep(.65)
    calls=0
    hardware=''
    if workload is not None:
        calls,hardware=workload()
    elif vision:
        _,rows=send([frame]*count,(0,-380),.766,mode,"artifacts/patches.bin")
        calls=int(rows[:,5].sum())
        hardware=round(sum(rows[:,4]),3)
    elif mode!="idle":
        print(shell("am broadcast --include-stopped-packages -n com.zer0dayxt.pspen.lab/.Runner --es mode "+mode))
    data,err=proc.communicate(timeout=10)
    if proc.returncode:
        raise RuntimeError(err.decode())
    if data.startswith(b"\r\n"): data=data.replace(b"\r\n",b"\n")
    events=Counter()
    signals=Counter()
    for packet in Trace.FromString(data).packet:
        for ev in packet.ftrace_events.event:
            events[ev.generic.event_name or ev.WhichOneof("event")] += 1
            kind=ev.WhichOneof("event")
            name=getattr(getattr(ev,kind),"name","") if kind else ""
            if any(k in name.lower() for k in ("apu","mdla","npu","vpu","neuron","mdw")):
                signals[name]+=1
        if packet.HasField("ftrace_stats"):
            s=packet.ftrace_stats
            if s.unknown_ftrace_events or s.failed_ftrace_events:
                print("Unavailable",list(s.unknown_ftrace_events),list(s.failed_ftrace_events))
    print(mode,dict(events),dict(signals))
    if not events["irq_handler_entry"]:
        raise RuntimeError("Kernel interrupts unavailable")
    if vision or mode=="idle" or workload is not None:
        from preflight import record
        record("interrupts.csv",duration_ms=duration,mode=mode,calls=calls,hardware_ms=hardware,
               irq_count=events["irq_handler_entry"],apu_ipi=signals["apu_ipi"])
        print("verified trace",mode,calls,hardware,signals["apu_ipi"],flush=True)
    if mode!="idle" and not vision and workload is None:
        print(shell("logcat -d -t 8000 -s PSPenLab:I | grep 'median=' | tail -1"))

if __name__=="__main__":
    frame=None
    if any(m.startswith("sparse-") for m in sys.argv[1:]):
        from ai_replay import check, prepare
        frame=prepare(check())
    for mode in sys.argv[1:]:
        measure(mode,frame)
