#!/usr/bin/env python3
"""Launch a dashboard-selected prepared pair through the existing strict preflight."""
import xml.etree.ElementTree as ET
import argparse,json,os,pathlib,re,socket,sys,subprocess
repo=pathlib.Path(__file__).resolve().parent.parent
sys.path.insert(0,str(repo/'InfiniteWorld.Admin.Server'))
from core import config_load
from managed_runtime import runtime_source
from equipment import start_problem
from client_graphics import isolate_test_components
p=argparse.ArgumentParser();p.add_argument('role',choices=('server','client','dashboard','check'));p.add_argument('world_id',nargs='?');p.add_argument('renderer',nargs='?',choices=('opengl','vulkan'),default='opengl');args=p.parse_args()
cfg=config_load(repo/'config/dashboard.json');state=pathlib.Path(cfg.get('WorldStateDirectory',repo/'artifacts/dashboard/worlds'))
if not state.is_absolute():state=repo/state
selection=state/'selected.json'
if args.world_id:
 if not re.fullmatch(r'[a-f0-9]{32}',args.world_id):p.error('Expected a dashboard world ID')
 metadata=state/('world-'+args.world_id+'.json')
 if metadata.is_file():world=json.loads(metadata.read_text());selection=None
 elif selection.is_file() and json.loads(selection.read_text()).get('id')==args.world_id:world=json.loads(selection.read_text());selection=None
 else:p.error('Select this world in the dashboard first')
if selection is not None:
 if not selection.is_file():p.error('Select a world in the dashboard first')
 world=json.loads(selection.read_text())
root=pathlib.Path(world['root']);client=pathlib.Path(world['clientRoot']);source=runtime_source(root)
for prepared in (root,client):
 if not (prepared/'.iwe-test-environment').is_file() or not (prepared/'.iwe-world').is_file():p.error('Prepared pair is incomplete; no marker is created by this launcher')
if args.role in ('server','check'):
 problem=start_problem(root,dict(l.split('=',1) for l in (root/'.iwe-world').read_text().splitlines() if '=' in l).get('id',world.get('id','')))
 if problem:p.error(problem)
if args.role in ('server','dashboard'):
 with socket.socket() as test:
  if test.connect_ex(('127.0.0.1',(int(next(n.get('value') for n in ET.parse(root/'runtime/serverconfig.xml').getroot() if n.get('name')=='ServerPort')) if args.role=='server' else int(cfg.get('Port',8081)))))==0:p.error('Server/dashboard port is occupied; no running process was stopped')
features='1' if any(line.startswith('features=') for line in (root/'.iwe-advanced-profile').read_text().splitlines()) else '0'
env=os.environ.copy();env.update(IWE_WORLD_SERVER=str(root),IWE_WORLD_CLIENT=str(client),IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',IWE_WORLD_FEATURES=features,IWE_PROCEDURAL_LOD='1')
if args.role=='server':env=isolate_test_components(root,env)
print('Selected world: '+world.get('name',world.get('id','unknown'))+'; server='+str(root)+'; client='+str(client),flush=True)
if args.role=='dashboard':
 os.chdir(repo);os.execvpe('bash',['bash','tools/start-dashboard.sh','--bridge-directory',str(root/'userdata/IWE/Admin')],env)
if args.role=='client':
 # Retain the prepared runtime's strict identity/generator preflight. Only the
 # host-side launch policy changes; no prepared DLL or save is updated.
 subprocess.run(['bash',str(source/'tools/run-iwe-world.sh'),'check'],cwd=source,env=env,check=True)
 subprocess.run(['bash',str(source/'tools/run-coherent-test.sh'),'client',str(client),'prepare-live'],cwd=source,env=env,check=True)
 env['IWE_NATIVE_TERRAIN']='coherent-v2'
 os.execvpe(sys.executable,[sys.executable,str(repo/'tools/client_graphics.py'),'launch',str(client),args.renderer],env)
os.chdir(source);command=['bash',str(source/'tools/run-iwe-world.sh'),args.role,'live',args.renderer]
if args.role=='server':
 # Records exit code and crash data. Restarts stay off unless IWE_SUPERVISOR_RESTARTS=1..5 is set.
 command=[sys.executable,str(repo/'tools/server_supervisor.py'),'--root',str(root),'--restarts',os.environ.get('IWE_SUPERVISOR_RESTARTS','0'),'--']+command
os.execvpe(command[0],command,env)
