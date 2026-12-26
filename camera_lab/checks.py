"""Move to a fresh starting point, then let the C# core predict from the image alone."""
from validate import *
import sys
state=sys.argv[1]
for i,(angle,ms) in enumerate(json.loads(sys.argv[2])):
    measure("left",angle,ms,state,"position")
    label=state+"-"+str(i)
    validate(label,True)
    with (DATA/"validation.csv").open() as f:
        last=list(csv.DictReader(f))[-1]
    if last["state"]!=label:
        raise RuntimeError("No matching projection")
    if 11<float(last["error"])<65:
        validate(label+"-correction",True)
