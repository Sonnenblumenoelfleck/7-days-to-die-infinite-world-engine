#!/usr/bin/env python3
"""List the trader places of an installed game for a new IWE world.

  python3 tools/trader_catalogue.py GAME_DIR OUTPUT [--report REPORT.json]

Only the files of the game decide: a prefab is a trader place if its own XML says TraderArea=true. As far as the
files name them, the references block -> entity -> npc -> trader, dialog and quest list are followed; a broken reference
excludes the place. Names that are not found are reported, never guessed.
"""
import argparse,hashlib,json,pathlib,re,sys,xml.etree.ElementTree as E
HEAD='IWE-TRADER-CATALOGUE-1';NAME=re.compile(r'^[A-Za-z0-9_]{1,64}$');TEXT=re.compile(r'^[A-Za-z0-9_, ]{0,160}$')
def table(path,tag,key):
 """{name: {property: value}} with inheritance; None if the file is absent."""
 if not path.is_file():return None
 rows={}
 for node in E.parse(path).getroot().iter(tag):
  name=node.get(key)
  if name:rows[name]=dict(node.attrib,**{p.get('name'):p.get('value','') for p in node.findall('property') if p.get('name')})
 def full(name,depth=0):
  row=rows.get(name,{});base=row.get('Extends') or row.get('extends')
  return dict(full(base,depth+1),**row) if base in rows and depth<16 else row
 return {n:full(n) for n in rows}
class Game:
 def __init__(self,root):
  config=root/'Data/Config';self.root=root;self.missing=[]
  def load(name,tag,key):
   t=table(config/name,tag,key)
   if t is None:self.missing.append(name)
   return t
  self.blocks=load('blocks.xml','block','name') or {};self.entities=load('entityclasses.xml','entity_class','name') or {};self.npcs=load('npc.xml','npc_info','id') or {}
  self.traders=load('traders.xml','trader_info','id') or {};self.quests=load('quests.xml','quest_list','id') or {};self.dialogs=load('dialogs.xml','dialog','id') or {}
 def npc(self,names):
  """(npc id or '', note, broken) of the entity that the prefab's own blocks spawn."""
  found={}
  for block in names:
   for value in self.blocks[block].values():
    for part in re.split(r'[,; ]+',value):
     who=self.entities.get(part,{}).get('NPCID')
     if who:found[who]=part
  known={w:e for w,e in found.items() if w in self.npcs}
  if found and not known:return '','npc '+','.join(sorted(found))+' missing in npc.xml',True
  if len(known)!=1:return '','npc not named by the prefab blocks' if not known else 'several npcs: '+','.join(sorted(known)),False
  who=next(iter(known));info=self.npcs[who]
  for attribute,rows,file in (('trader_id',self.traders,'traders.xml'),('quest_list',self.quests,'quests.xml'),('dialog_id',self.dialogs,'dialogs.xml')):
   value=info.get(attribute)
   if value and value not in rows:return who,attribute+' '+value+' missing in '+file,True
  return who,'npc '+who+' via '+known[who]+(' trader '+info['trader_id'] if info.get('trader_id') else ' without trader_id'),not info.get('trader_id')
def numbers(text,count):
 v=[int(n.strip()) for n in text.split(',')]
 if len(v)!=count:raise ValueError('numbers '+text)
 return v
def read(root):
 game=Game(root);rows=[]
 for path in sorted((root/'Data/Prefabs').rglob('*.xml'),key=lambda p:p.relative_to(root).as_posix()):
  raw=path.read_bytes()
  if b'TraderArea' not in raw:continue
  row=dict(name=path.stem,sha256=hashlib.sha256(raw).hexdigest(),usable=False,reason='');rows.append(row)
  try:
   props={n.get('name'):n.get('value','') for n in E.fromstring(raw).iter('property') if n.get('name')}
   if props.get('TraderArea','').strip().lower()!='true':rows.pop();continue
   tts=path.with_suffix('.tts');nim=path.with_name(path.stem+'.blocks.nim')
   if not tts.is_file():raise ValueError('no block file')
   w,h,d=numbers(props['PrefabSize'],3);offset=int(props.get('YOffset','0'));tier=int(props.get('DifficultyTier','0') or 0);north=int(props.get('RotationToFaceNorth','2') or 2)
   if not(8<=w<=160 and 8<=d<=160 and 1<=h<=120 and -32<=offset<=0 and 0<=north<=3 and 0<=tier<=10):raise ValueError('size or offset outside the supported range')
   kinds=props.get('POIMarkerType','').split(',');starts=props.get('POIMarkerStart','').split('#');sizes=props.get('POIMarkerSize','').split('#');exits=[]
   for i,kind in enumerate(kinds):
    if kind.strip()=='RoadExit':exits.append(numbers(starts[i],3)+numbers(sizes[i],3))
   names=[]
   if nim.is_file():
    present=set(re.findall(rb'[A-Za-z0-9_:.\-]{3,}',nim.read_bytes()));names=[b for b in game.blocks if b.encode() in present]
   npc,note,broken=game.npc(names);row.update(npc=npc,npcNote=note,entrance='road marker' if exits else 'front side')
   if broken:raise ValueError(note)
   fields=[path.stem,props.get('Tags',''),props.get('QuestTags',''),w,h,d,tier,north,offset,'level',props.get('AllowedBiomes',''),npc,';'.join(','.join(map(str,e)) for e in exits)]
   if not NAME.match(path.stem) or npc and not NAME.match(npc) or not all(TEXT.match(str(fields[i])) for i in (1,2,10)):raise ValueError('unexpected characters')
   row.update(usable=True,record='|'.join(map(str,fields)))
  except (ValueError,KeyError,IndexError,E.ParseError) as e:row['reason']=type(e).__name__+': '+str(e)
 return game,rows
def main():
 p=argparse.ArgumentParser(description=__doc__,formatter_class=argparse.RawDescriptionHelpFormatter);p.add_argument('game',type=pathlib.Path);p.add_argument('output',type=pathlib.Path);p.add_argument('--report',type=pathlib.Path);a=p.parse_args()
 if not (a.game/'Data/Prefabs').is_dir():sys.exit('No game files at '+str(a.game))
 game,rows=read(a.game);usable=[r for r in rows if r['usable']]
 if a.report:a.report.write_text(json.dumps(dict(schema=1,missingConfig=game.missing,places=rows),indent=1)+'\n')
 for r in rows:print('TRADER_PLACE '+r['name']+(' usable '+r['npcNote']+', entrance '+r['entrance'] if r['usable'] else ' excluded '+r['reason']))
 if not usable:sys.exit('The game files contain no usable trader place.')
 a.output.write_text(HEAD+'\n'+'\n'.join(r['record'] for r in usable)+'\n');print('TRADER_CATALOGUE usable='+str(len(usable))+' excluded='+str(len(rows)-len(usable)))
if __name__=='__main__':main()
