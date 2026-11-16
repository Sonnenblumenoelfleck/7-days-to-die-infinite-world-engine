#!/usr/bin/env python3
"""Read-only, bounded Vulkan inventory. Writes only private diagnostic artifacts."""
import argparse,datetime,json,os,pathlib,subprocess
p=argparse.ArgumentParser(description=__doc__);p.add_argument('output',type=pathlib.Path);a=p.parse_args();out=a.output.resolve()
repo=pathlib.Path(__file__).resolve().parent.parent
if repo/'artifacts/analysis/pp13' not in out.parents:p.error('Use a new artifacts/analysis/pp13 subdirectory')
out.mkdir(exist_ok=False)
base=os.environ.copy();base['VK_LOADER_DEBUG']='error,warn'
records=[]
def run(label,args,env):
 try:
  r=subprocess.run(args,env=env,capture_output=True,text=True,timeout=25);code=r.returncode;stdout=r.stdout;stderr=r.stderr
 except subprocess.TimeoutExpired as error:
  code=None;stdout=(error.stdout or b'').decode(errors='replace') if isinstance(error.stdout,bytes) else error.stdout or '';stderr='TIMEOUT'
 except OSError as error:code=None;stdout='';stderr=str(error)
 (out/(label+'.log')).write_text(stdout+'\n'+stderr)
 records.append({'label':label,'arguments':args,'exitCode':code,'environment':{k:env[k] for k in ('DISPLAY','WAYLAND_DISPLAY','XDG_SESSION_TYPE','VK_ICD_FILENAMES','VK_INSTANCE_LAYERS','VK_LAYER_PATH') if k in env}})
run('gpu-pci',['lspci','-nn'],base)
run('display',['xrandr','--listmonitors'],base)
for name,manifest in [('radv',pathlib.Path('/usr/share/vulkan/icd.d/radeon_icd.json')),('amdvlk',repo/'artifacts/analysis/pp13/native-dependencies/amdvlk/amd_icd64-private.json')]:
 env=base.copy();env['VK_ICD_FILENAMES']=str(manifest);run(name,['vulkaninfo','--summary'],env)
 if name=='radv':
  env['VK_LAYER_PATH']=str(repo/'artifacts/analysis/pp13/native-dependencies/validation');env['VK_INSTANCE_LAYERS']='VK_LAYER_KHRONOS_validation';run('radv-validation',['vulkaninfo','--summary'],env)
(out/'inventory.json').write_text(json.dumps({'utc':datetime.datetime.now(datetime.timezone.utc).isoformat(),'cases':records},indent=2))
print(json.dumps(records,indent=2))
