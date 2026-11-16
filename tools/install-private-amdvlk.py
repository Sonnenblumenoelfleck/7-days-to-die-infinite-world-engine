#!/usr/bin/env python3
"""Install a pinned user-supplied AMDVLK package privately; never invoke pacman/root."""
import argparse,datetime,hashlib,json,os,pathlib,shutil,subprocess,tempfile
from vulkan_backend import TAG,LIB_SHA256,validate_runtime
ARCHIVE='amdvlk-2024.Q4.2-1-x86_64.pkg.tar.zst'
ARCHIVE_SHA='373b7a7100d87b00d1557dc136d4024f020a8ba51aba55ffdaf1d1cb61018c80'
def install(destination,archive,repair=False):
 destination=pathlib.Path(destination).resolve();archive=pathlib.Path(archive).resolve()
 for parent in destination.parents:
  if (parent/'7DaysToDie.x86_64').is_file() and not (parent.parent/'.iwe-test-environment').is_file():raise ValueError('Refusing original game installation; use a private IWE runtime')
 if any(base==destination or base in destination.parents for base in (pathlib.Path('/usr/lib'),pathlib.Path('/usr/share/vulkan'),pathlib.Path('/etc/vulkan'))):raise ValueError('Global driver directories are forbidden')
 if destination.name!=TAG:raise ValueError('Destination must end in '+TAG)
 if destination.exists() and not repair:validate_runtime(destination);return destination
 if hashlib.sha256(archive.read_bytes()).hexdigest()!=ARCHIVE_SHA:raise ValueError('Pinned upstream package checksum mismatch; nothing installed')
 if destination.exists():
  for p in pathlib.Path('/proc').glob('[0-9]*/cmdline'):
   try:
    args=p.read_bytes()
    if b'7DaysToDie.x86_64' in args and str(destination.parent.parent.parent).encode() in args:raise ValueError('Stop the affected client before explicit repair')
   except (FileNotFoundError,PermissionError,ProcessLookupError):pass
 destination.parent.mkdir(parents=True,exist_ok=True)
 with tempfile.TemporaryDirectory(prefix='amdvlk-install-',dir=destination.parent) as temporary:
  stage=pathlib.Path(temporary)
  for member,name in [('usr/lib/amdvlk64.so','amdvlk64.so'),('usr/share/licenses/amdvlk/LICENSE.txt','LICENSE.txt')]:
   with (stage/name).open('wb') as stream:subprocess.run(['tar','-xOf',str(archive),member],stdout=stream,check=True,timeout=30)
  (stage/'amd_icd.json').write_text(json.dumps({'file_format_version':'1.0.0','ICD':{'library_path':'./amdvlk64.so','api_version':'1.3.301'}},indent=2)+'\n')
  (stage/'VERSION.json').write_text(json.dumps({'backend':'amdvlk','version':'2024.Q4.2','architecture':'linux-x86_64','sourcePackage':ARCHIVE,'sourceSha256':ARCHIVE_SHA,'librarySha256':LIB_SHA256,'upstream':'https://github.com/GPUOpen-Drivers/AMDVLK','installation':'private user-supplied package; no global driver changes'},indent=2)+'\n')
  validate_runtime(stage)
  deps=subprocess.run(['ldd',str(stage/'amdvlk64.so')],capture_output=True,text=True,timeout=10)
  if deps.returncode or 'not found' in deps.stdout:raise ValueError('AMDVLK dependencies unavailable: '+deps.stdout+deps.stderr)
  if destination.exists():destination.rename(destination.with_name(destination.name+'.backup-'+datetime.datetime.now(datetime.timezone.utc).strftime('%Y%m%dT%H%M%S%fZ')))
  # Copy to a distinct complete directory, then atomically publish it.
  complete=stage/'complete';complete.mkdir()
  for name in ('amdvlk64.so','LICENSE.txt','amd_icd.json','VERSION.json'):shutil.copy2(stage/name,complete/name)
  complete.rename(destination)
 return destination
if __name__=='__main__':
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('destination',type=pathlib.Path);p.add_argument('--archive',type=pathlib.Path,default=pathlib.Path('/var/cache/pacman/pkg')/ARCHIVE);p.add_argument('--repair',action='store_true');a=p.parse_args()
 try:print('PRIVATE_AMDVLK_READY',install(a.destination,a.archive,a.repair))
 except (ValueError,OSError,subprocess.SubprocessError) as e:p.exit(1,str(e)+'\nUse an explicit OpenGL start if Vulkan is unavailable.\n')
