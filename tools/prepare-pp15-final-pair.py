#!/usr/bin/env python3
"""Fresh compatible runtime copy of this task's new hydrology bootstrap only."""
import pathlib,json,subprocess,shutil,xml.etree.ElementTree as ET
repo=pathlib.Path(__file__).resolve().parents[1];old=repo/'artifacts/releases/client/20261118T205225Z-40bdb09c/source';meta=json.loads((repo/'artifacts/releases/client/latest.json').read_text());new=(repo/'artifacts/releases/client'/meta['zip']).parent/'source';prefix='pp15-native-square-03'
schema=json.loads(subprocess.check_output(['mono',str(new/'artifacts/IWE.WorldManager.exe')],input=b'{"op":"schema"}'))
for role in ('server','client'):
 src=old/'artifacts/integration'/('pp15-native-square-01-'+role);dst=new/'artifacts/integration'/(prefix+'-'+role)
 if dst.exists() or not all((src/n).is_file() for n in ('.iwe-world','.iwe-coherent-profile','.iwe-advanced-profile','.iwe-test-environment')):raise SystemExit('Ready marked fixture and unused destination required')
 fields=lambda p:dict(line.split('=',1) for line in p.read_text().splitlines() if '=' in line)
 if fields(src/'.iwe-advanced-profile')['implementation']!=schema['generation'] or fields(src/'.iwe-world')['implementation']!=schema['terrain']:raise SystemExit('Generation incompatibility; no migration')
 for proc in pathlib.Path('/proc').glob('[0-9]*/cmdline'):
  try:
   if ('-UserDataFolder='+str(src/'userdata')).encode() in proc.read_bytes().split(b'\0'):raise SystemExit('Fixture process still active')
  except (FileNotFoundError,PermissionError):pass
 def ignore(path,names):
  p=pathlib.Path(path)
  if p==src:return [n for n in ('logs','test-components') if n in names]
  if p==src/'runtime/Mods' or p==src/'userdata/Mods':return [n for n in names if n in ('InfiniteWorldEngine','ZZ_InfiniteWorldTerrain') or n.startswith('ZZZ_')]
  return []
 shutil.copytree(src,dst,symlinks=True,ignore=ignore);(dst/'logs').mkdir()
 if role=='server':shutil.copy2(src/'logs/bootstrap-first-result.json',dst/'logs/bootstrap-first-result.json')
 for origin,name in ((new/'artifacts/mods'/role/'InfiniteWorldEngine','InfiniteWorldEngine'),(new/'artifacts/mods'/('experiment' if role=='server' else 'experiment-client')/'ZZ_InfiniteWorldTerrain','ZZ_InfiniteWorldTerrain')):
  package=json.loads((origin/'IWE.Package.json').read_text());assert package['modBuild']==schema['build'] and package['buildFlavor']=='release';subprocess.run(['python3',str(new/'tools/package_manifest.py'),'check',str(origin)],check=True);shutil.copytree(origin,dst/'runtime/Mods'/name)
 if role=='server':
  cfg=dst/'runtime/serverconfig.xml';tree=ET.parse(cfg)
  for p in tree.getroot():
   if p.get('name')=='UserDataFolder':p.set('value',str(dst/'userdata'))
   if p.get('name')=='ServerMaxAllowedViewDistance':p.set('value','64')
  tree.write(cfg,encoding='utf-8',xml_declaration=True)
 print('PREPARED',dst)
print('BUILD',schema['build'])
