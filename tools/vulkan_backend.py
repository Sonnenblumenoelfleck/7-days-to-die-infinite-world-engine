#!/usr/bin/env python3
"""Process-local Vulkan selection. No graphics preferences or system driver edits."""
import hashlib,json,os,platform,struct,subprocess,sys
from pathlib import Path
TAG='amdvlk-2024.Q4.2-linux-x86_64'
LIB_SHA256='c721dc45c218d3e7f38163698adeff4b2456c4ce3e7b1743fd3a7bdce31e51e6'
BASE=Path(__file__).resolve().parent.parent

def validate_runtime(folder):
 folder=Path(folder).resolve();manifest=folder/'amd_icd.json';lib=folder/'amdvlk64.so'
 if not lib.is_file() or not manifest.is_file():raise ValueError('Private AMDVLK runtime incomplete: '+str(folder))
 raw=lib.read_bytes()
 if hashlib.sha256(raw).hexdigest()!=LIB_SHA256:raise ValueError('Private AMDVLK library checksum mismatch: '+str(lib))
 if raw[:6]!=b'\x7fELF\x02\x01' or struct.unpack_from('<H',raw,18)[0]!=62:raise ValueError('AMDVLK requires ELF64 x86_64')
 try:data=json.loads(manifest.read_text())
 except (ValueError,OSError) as error:raise ValueError('Invalid private AMDVLK ICD manifest: '+str(error))
 if not isinstance(data,dict) or not isinstance(data.get('ICD'),dict):raise ValueError('Invalid private AMDVLK ICD manifest structure')
 if data.get('ICD',{}).get('library_path')!='./amdvlk64.so' or data['ICD'].get('api_version')!='1.3.301':raise ValueError('Invalid private AMDVLK ICD manifest')
 if not (folder/'LICENSE.txt').is_file():raise ValueError('AMDVLK license missing')
 return manifest,lib

def select(root,env,probe=True):
 child=env.copy();choice=child.get('IWE_VULKAN_BACKEND','amdvlk')
 if choice not in ('amdvlk','radv'):raise ValueError('IWE_VULKAN_BACKEND must be amdvlk or explicit diagnostic radv')
 if platform.system()!='Linux' or platform.machine() not in ('x86_64','AMD64'):raise ValueError('Private Vulkan runtime currently supports Linux x86_64 only; choose opengl')
 if choice=='amdvlk':
  candidates=[Path(root)/'runtime/IWE.Vulkan'/TAG,BASE/'Runtime/Vulkan'/TAG,BASE/'artifacts/runtime-backends'/TAG]
  folder=next((p for p in candidates if p.exists()),None)
  if folder is None:raise ValueError('AMDVLK '+TAG+' is required; no RADV fallback. Run install-private-amdvlk.py DESTINATION --archive PACKAGE (see INSTALLATION.md), or explicitly start client opengl.')
  icd,library=validate_runtime(folder)
 else:
  icd=Path('/usr/share/vulkan/icd.d/radeon_icd.json');library=None
  if not icd.is_file():raise ValueError('Explicit RADV diagnostic ICD is unavailable; choose opengl')
 for key in ('VK_DRIVER_FILES','VK_ICD_FILENAMES','VK_ADD_DRIVER_FILES'):child.pop(key,None)
 # Same manifest for modern loaders and loaders predating VK_DRIVER_FILES.
 child.update(VK_DRIVER_FILES=str(icd.resolve()),VK_ICD_FILENAMES=str(icd.resolve()),IWE_VULKAN_BACKEND=choice)
 report={'backend':choice,'version':'2024.Q4.2' if choice=='amdvlk' else 'system','icd':str(icd.resolve()),'library':str(library) if library else None,'devices':[]}
 if probe:
  try:run=subprocess.run([sys.executable,str(Path(__file__).with_name('vulkan_probe.py'))],env=child,capture_output=True,text=True,timeout=20)
  except subprocess.SubprocessError as error:raise ValueError('Vulkan backend check did not complete; no fallback: '+str(error)+'; explicitly choose opengl')
  try:observed=json.loads(run.stdout)
  except ValueError:raise ValueError('Vulkan backend probe returned no valid result: '+run.stderr[-1200:])
  if run.returncode or observed.get('error'):raise ValueError('Vulkan backend initialization failed; no fallback: '+str(observed.get('error',run.stderr[-1200:]))+'; explicitly choose opengl')
  devices=observed.get('devices',[]);expected=2 if choice=='amdvlk' else 3
  if not devices or any(d['driverID']!=expected for d in devices):raise ValueError('Actual Vulkan driver does not match '+choice+'; refusing startup without fallback')
  index=int(child.get('IWE_VULKAN_DEVICE_INDEX','0'))
  if index<0 or index>=len(devices):raise ValueError('Selected Vulkan GPU index is unavailable')
  report.update(devices=devices,requestedDevice=devices[index] if 'IWE_VULKAN_DEVICE_INDEX' in child else None,deviceSelection='explicit' if 'IWE_VULKAN_DEVICE_INDEX' in child else 'Unity automatic')
 return child,report

if __name__=='__main__':
 import argparse
 parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('root',type=Path);args=parser.parse_args()
 try:
  _,report=select(args.root,os.environ);print(json.dumps(report,indent=2))
 except (ValueError,OSError,subprocess.SubprocessError) as error:parser.exit(1,str(error)+'\n')
