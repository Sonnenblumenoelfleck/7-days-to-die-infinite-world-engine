#!/usr/bin/env python3
"""Summarize measured read/link diagnostics. Never infer native load latency or a speedup."""
import json,math,pathlib,re,statistics,sys
result=[]
for path in sys.argv[1:]:
 text=pathlib.Path(path).read_text(errors='replace');item={'log':path,'metrics':{}}
 for name in ['captureMs','nativeScanMs','reconcileMs','logicalPrepareMs','logicalReleaseMs']:
  data=[float(x) for x in re.findall(r'\b'+name+r'=([0-9.]+)',text)]
  ordered=sorted(data)
  item['metrics'][name]={'samples':len(data),'mean':statistics.mean(data) if data else None,'p95':ordered[max(0,math.ceil(.95*len(data))-1)] if data else None,'max':max(data) if data else None}
 item['not_measured']=['native load/generation/unload request latency','native terrain throughput','vanilla versus IWE speedup']
 result.append(item)
print(json.dumps(result,indent=2))
