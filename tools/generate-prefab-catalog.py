#!/usr/bin/env python3
"""Generate compact terrain/identity summaries from the read-only native b10 audit."""
import argparse,base64,json,pathlib,re
p=argparse.ArgumentParser();p.add_argument('audit',type=pathlib.Path);p.add_argument('--output',type=pathlib.Path,default=pathlib.Path('InfiniteWorld.Generation/VanillaPrefabCatalog.Generated.cs'));a=p.parse_args()
data=json.loads(a.audit.read_text());materials=['terrForestGround','terrDirt','terrStone','terrSand','terrSandStone','terrSnow','terrGravel','terrDestroyedStone','terrDestroyedGrass','terrBedrock','terrOreIron','terrOreLead','terrOreCoal','terrOrePotassiumNitrate','terrOreOilDeposit','terrAsphalt']
lines=['// Generated from actual b10 Prefab.Load/RotateY data; contains metadata only.','using System; namespace InfiniteWorld.Generation { public static class VanillaPrefabCatalog {',' public static readonly VanillaPrefabDescriptor[] Entries=new[]{']
for item in data['prefabs']:
 assert re.fullmatch('[a-z0-9_]+',item['name']) and item['rotation'] in (0,2) and item['yOffset']==-1
 raw=bytearray()
 for h,s in zip(item['heights'],item['surfaces']):
  assert -1<=h<255 and (s=='terrainFiller' or s in materials)
  raw.extend((h+1,255 if s=='terrainFiller' else materials.index(s)))
 assert len(raw)==item['size'][0]*item['size'][2]*2
 dims=','.join(map(str,item['size']))
 strings=[json.dumps(item[k]) for k in ['name','tags','questTags']]
 lines.append(' new VanillaPrefabDescriptor('+','.join(strings)+','+dims+','+str(item['tier'])+','+str(item['rotation'])+','+str(item['north'])+','+str(item['tileBlocks'])+','+str(item['sleeperVolumes'])+','+json.dumps(base64.b64encode(raw).decode())+'),')
lines.extend([' };',' private static readonly int[] Commercial={3},Industrial={4},Outskirts={5},Residential={0,1,2};',
' public static VanillaPrefabDescriptor Choose(SettlementLot lot,long seed){int[] choices=lot.Zone==SettlementZone.Commercial?Commercial:lot.Zone==SettlementZone.Industrial?Industrial:lot.Zone==SettlementZone.Outskirts?Outskirts:Residential;int pick=choices[(int)(AdvancedWorldGenerator.Hash(lot.X,lot.Z,seed,441)%(ulong)choices.Length)];return Entries[pick*2+(lot.Rotation==2?1:0)];}','} }'])
a.output.write_text('\n'.join(lines)+'\n');print('Generated',len(data['prefabs']),'verified rotated prefab summaries')
