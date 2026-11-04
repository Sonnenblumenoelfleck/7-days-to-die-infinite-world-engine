#!/usr/bin/env python3
"""Validate explicit first/restart native feature evidence, never graphical acceptance."""
import argparse,json,pathlib,sys
from native_log_validation import iwe_errors
p=argparse.ArgumentParser();p.add_argument('root',type=pathlib.Path);p.add_argument('first');p.add_argument('restart');a=p.parse_args()
results=[]
for label,restart in ((a.first,False),(a.restart,True)):
 text=(a.root/'logs'/(label+'.log')).read_text(errors='replace')
 errors=iwe_errors(text)
 required=['IWE_PREVIEW_NATIVE_COMPLETE sites=6 nativeColumns=1536','IWE_PREVIEW_NATIVE_SITE index=5','result=hut-floor-roof','SHUTDOWN_COMPLETE sessionClosed=True']
 required+=['result=felled-restored','M6_NATIVE_COMPLETE sites=4','M8_NATIVE_COMPLETE biomes=4 sites=5','IWE_CHILD_PERSISTENCE_AUDIT sites=4 allNativeChildrenAir=true'] if restart else ['IWE_FEATURE_DECORATOR_READY','result=native-root-children-removed']
 missing=[v for v in required if v not in text]
 sites=[line for line in text.splitlines() if 'IWE_PREVIEW_NATIVE_SITE' in line]
 trees=sum(('result=felled-restored' if restart else 'result=native-root-children-removed') in line for line in sites)
 m6=[line for line in text.splitlines() if 'M6_NATIVE_PROBE site=' in line]
 if restart and (len(m6)!=4 or any('marker=restored' not in line or 'tileEntity=restored' not in line for line in m6)):missing.append('four restored M6 block/container sites')
 if errors or missing or len(sites)!=6 or trees!=4:sys.exit(json.dumps(dict(label=label,missing=missing,errors=errors,sites=len(sites),trees=trees),indent=2))
 results.append(dict(label=label,sites=6,native_columns=1536,tree_sites=trees))
print(json.dumps(dict(passed=True,runs=results,graphics_tested=False,multiplayer_tested=False),indent=2))
