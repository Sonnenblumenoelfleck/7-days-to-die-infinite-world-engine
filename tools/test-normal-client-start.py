#!/usr/bin/env python3
"""Explicit isolated observation of the normal launch path, including stale test markers."""
import argparse,json,os,pathlib,signal,subprocess,time
parser=argparse.ArgumentParser();parser.add_argument('root',type=pathlib.Path);parser.add_argument('renderer',choices=('vulkan','opengl'));options=parser.parse_args()
repo=pathlib.Path(__file__).resolve().parents[1];root=options.root.resolve()
if root.parent!=repo/'artifacts/integration':raise SystemExit('Dedicated isolated integration root required')
assert (root/'.iwe-benchmark-environment').is_file()
for file in pathlib.Path('/proc').glob('[0-9]*/cmdline'):
 try:
  args=file.read_bytes().split(b'\0')
  if args and pathlib.Path(os.fsdecode(args[0])).name=='7DaysToDie.x86_64':raise SystemExit('An existing game client is running; no client stopped')
 except (PermissionError,FileNotFoundError,ProcessLookupError):pass
result=root/'logs/normal-startup-result.json';assert not result.exists()
env=os.environ.copy();env.update(IWE_NATIVE_TERRAIN='coherent-v2',IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',IWE_WORLD_FEATURES='1',IWE_PROCEDURAL_LOD='1',IWE_ISOLATED_TEST_COMPONENTS='1',IWE_AUTOMATION_ROOT=str(root),IWE_TEST_COMPONENTS='ZZZ_Preview14StartupObserver',IWE_STARTUP_OBSERVER='1',IWE_PP5_AUTOJOIN='1')
subprocess.run(['bash','tools/run-coherent-test.sh','client',str(root),'prepare-live'],cwd=repo,env=env,check=True)
with (root/'logs/normal-startup-launcher.log').open('w') as out:process=subprocess.Popen(['bash','tools/run-coherent-test.sh','client',str(root),'live',options.renderer],cwd=repo,env=env,stdout=out,stderr=subprocess.STDOUT,start_new_session=True)
try:
 deadline=time.monotonic()+300
 while process.poll() is None and time.monotonic()<deadline:
  if result.exists() and (root/'logs/normal-startup-main-menu.png').exists():break
  time.sleep(.5)
 if not result.exists():raise RuntimeError('No observed normal main menu result before deadline; logs retained')
 observed=json.loads(result.read_text());assert observed['passed'],observed;assert not (root/'runtime/Mods/ZZZ_Preview5AutoJoin').exists();print('NORMAL_STARTUP_OBSERVATION '+json.dumps(observed),flush=True)
finally:
 if process.poll() is None:
  process.send_signal(signal.SIGINT)
  try:process.wait(timeout=30)
  except subprocess.TimeoutExpired:
   os.killpg(process.pid,signal.SIGTERM)
   try:process.wait(timeout=10)
   except subprocess.TimeoutExpired:os.killpg(process.pid,signal.SIGKILL);process.wait()
