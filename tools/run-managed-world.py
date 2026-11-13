#!/usr/bin/env python3
"""Launch a dashboard-selected prepared pair through the existing strict preflight."""
import argparse,json,os,pathlib,re,socket,sys
repo=pathlib.Path(__file__).resolve().parent.parent
sys.path.insert(0,str(repo/'InfiniteWorld.Admin.Server'))
from core import config_load
p=argparse.ArgumentParser();p.add_argument('role',choices=('server','client','check'));p.add_argument('world_id',nargs='?');p.add_argument('renderer',nargs='?',choices=('opengl','vulkan'),default='opengl');args=p.parse_args()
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
root=pathlib.Path(world['root']);client=pathlib.Path(world['clientRoot']);source=root.parents[2]
for prepared in (root,client):
 if not (prepared/'.iwe-test-environment').is_file() or not (prepared/'.iwe-world').is_file():p.error('Prepared pair is incomplete; no marker is created by this launcher')
if args.role=='server':
 with socket.socket() as test:
  if test.connect_ex(('127.0.0.1',26910))==0:p.error('Server port 26910 is occupied; stop the running server explicitly')
features='1' if any(line.startswith('features=') for line in (root/'.iwe-advanced-profile').read_text().splitlines()) else '0'
env=os.environ.copy();env.update(IWE_WORLD_SERVER=str(root),IWE_WORLD_CLIENT=str(client),IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',IWE_WORLD_FEATURES=features,IWE_PROCEDURAL_LOD='1')
os.chdir(source);os.execvpe('bash',['bash',str(source/'tools/run-iwe-world.sh'),args.role,'live',args.renderer],env)
