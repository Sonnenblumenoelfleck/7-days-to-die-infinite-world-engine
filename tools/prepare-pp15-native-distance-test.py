#!/usr/bin/env python3
"""Install opt-in native-streaming diagnostics only in a NEW marked test pair."""
import argparse,json,pathlib,subprocess,sys,xml.etree.ElementTree as ET
repo=pathlib.Path(__file__).resolve().parents[1];latest=json.loads((repo/'artifacts/releases/client/latest.json').read_text());source=(repo/'artifacts/releases/client'/latest['zip']).parent/'source';parser=argparse.ArgumentParser();parser.add_argument('--prefix',default='pp15-native-square-01',choices=('pp15-native-square-01','pp15-native-square-02','pp15-native-square-03','pp15-native-square-hydro-01'));parser.add_argument('--distance',type=int,default=4,choices=(4,8,12,16,20,32,64));args=parser.parse_args();prefix=args.prefix
for role in ('server','client'):
 root=source/'artifacts/integration'/(prefix+'-'+role)
 if not (root/'.iwe-test-environment').is_file():raise SystemExit('Fresh prepared test pair required')
 (root/'.iwe-benchmark-environment').write_text('Explicit PP15 native distance / square coverage acceptance test.\n')
 folder=root/'logs/native-distance';folder.mkdir(parents=True,exist_ok=True);(folder/'explicit-test').write_text('Explicit native player, God protection, normal simulation and full LOD.\n')
 mods=root/'runtime/Mods/ZZZ_Preview15NativeDistanceProbe';
 if mods.exists() and any(mods.iterdir()):raise SystemExit("Test component already installed; refusing overwrite")
 mods.mkdir(exist_ok=True)
 managed=root/('runtime/7DaysToDieServer_Data/Managed' if role=='server' else 'runtime/7DaysToDie_Data/Managed')
 refs=[managed/n for n in ('mscorlib.dll','System.dll','System.Core.dll','netstandard.dll','UnityEngine.CoreModule.dll','UnityEngine.JSONSerializeModule.dll','UnityEngine.ScreenCaptureModule.dll','Assembly-CSharp.dll','MemoryPack.dll')]+[root/'runtime/Mods/InfiniteWorldEngine/InfiniteWorld.Bridge.dll',root/'runtime/Mods/ZZ_InfiniteWorldTerrain/InfiniteWorld.Terrain.Experiment.dll']
 subprocess.run(['mcs','-langversion:7.2','-warnaserror+','-target:library','-nostdlib']+['-r:'+str(p) for p in refs]+['-out:'+str(mods/'Preview15NativeDistanceProbe.dll'),str(repo/'tools/Preview15NativeDistanceProbe.cs')],check=True)
 (mods/'ModInfo.xml').write_text('<xml><Name value="ZZZ_Preview15NativeDistanceProbe"/><DisplayName value="Isolated PP15 distance diagnostic"/><Author value="IWE test"/><Version value="1.0.0"/><SkipWithAntiCheat value="true"/></xml>')
 if role=='server':
  cfg=root/'runtime/serverconfig.xml';tree=ET.parse(cfg)
  for p in tree.getroot():
   if p.get('name')=='ServerMaxAllowedViewDistance':p.set('value','64')
  tree.write(cfg,encoding='utf-8',xml_declaration=True)
  props={p.get('name'):p.get('value') for p in tree.getroot()};port=props['ServerPort'];print('TEST_SERVER_PORT='+port)
 else:
  (folder/'connect').write_text(port);(folder/'set-distance').write_text(str(args.distance))
print('SOURCE='+str(source));print('BUILD='+latest['source_build'])
