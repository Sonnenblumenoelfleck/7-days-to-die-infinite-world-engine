#!/usr/bin/env python3
"""Read-only, bounded device-total GPU sampling (not game-exclusive VRAM)."""
import argparse,datetime,json,pathlib,time
p=argparse.ArgumentParser();p.add_argument('output',type=pathlib.Path);p.add_argument('--pci',default='0000:2d:00.0');p.add_argument('--seconds',type=int,default=300);a=p.parse_args()
if not 1<=a.seconds<=900 or '/' in a.pci:raise SystemExit('Invalid bounded GPU sampler arguments')
root=pathlib.Path('/sys/bus/pci/devices')/a.pci
with a.output.open('x') as out:
 for _ in range(a.seconds):
  row={'utc':datetime.datetime.now(datetime.timezone.utc).isoformat(),'pci':a.pci}
  for name in ('gpu_busy_percent','mem_info_vram_used','mem_info_vram_total'):
   try:row[name]=int((root/name).read_text())
   except (OSError,ValueError):row[name]=None
  out.write(json.dumps(row)+'\n');out.flush();time.sleep(1)
