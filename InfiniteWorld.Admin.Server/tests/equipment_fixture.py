"""A stand-in for the files of a world, for tests only. It proves the way of the data through snapshot, migration and rollback; it says nothing about
the real files of the game, for which no reader exists yet."""
import json,pathlib
class Reader:
 catalogue={'gunPistol':{'system':'common'},'ammo9mm':{'system':'common'},'steel':{'system':'common'},'questNote':{'system':'common'},'modScope':{'system':'common'},'vehicleBike':{'system':'common'},
  'modernHelmet':{'system':'modern'},'modernVest':{'system':'modern'},'modernPlateMod':{'system':'modern','kind':'part'},'dyeRed':{'system':'common'},'classicSteelHelmet':{'system':'classic'},'classicPuffer':{'system':'classic'},'classicLiner':{'system':'classic','kind':'part'}}
 def paths(self,root):return sorted((pathlib.Path(root)/'userdata/Saves').rglob('*.items.json'))
 def read(self,root):
  rows=[]
  for path in self.paths(root):
   value=json.loads(path.read_text());name=path.relative_to(root).as_posix()
   for part,items in sorted(value['parts'].items()):rows.append({'id':name+'#'+part,'owner':value['owner'],'player':value['player'],'items':items})
  return rows
 def write(self,root,boxes):
  for path in self.paths(root):
   name=path.relative_to(root).as_posix();value=json.loads(path.read_text());value['parts']={b['id'].split('#')[1]:b['items'] for b in boxes if b['id'].split('#')[0]==name};path.write_text(json.dumps(value,sort_keys=True))
def item(name,count=1,quality=3,use=.25,mods=(),**more):return {'name':name,'count':count,'quality':quality,'use':use,'mods':list(mods),**more}
def fill(root):
 """Three players, one of them long offline and with a full backpack, a chest, a vehicle, and files IWE does not understand."""
 save=pathlib.Path(root)/'userdata/Saves/World/Game';(save/'Player').mkdir(parents=True);(save/'Region/empty').mkdir(parents=True)
 def write(path,owner,player,parts):(save/path).write_text(json.dumps({'owner':owner,'player':player,'parts':parts},sort_keys=True))
 pistol=item('gunPistol',mods=[item('modScope')],meta={'ammo':7},dye='red')
 write('Player/a.items.json','a',True,{'bag':[pistol,item('ammo9mm',150),None,item('modernPlateMod')],'belt':[item('steel',20),None],'equipment':[item('modernHelmet',quality=6,use=.5,mods=[item('modernPlateMod')],dye='blue'),item('modernVest')]})
 write('Player/b.items.json','b',True,{'bag':[item('steel',6000+i) for i in range(45)],'belt':[item('questNote')],'equipment':[item('modernHelmet'),None]})
 write('Player/c.items.json','c',True,{'bag':[None],'belt':[None],'equipment':[None,None]})
 write('chest.items.json','world',False,{'box':[item('modernVest',quality=1),item('steel',5),None]});write('bike.items.json','a',False,{'basket':[item('vehicleBike'),item('ammo9mm',3)]})
 for n in 'abc':(save/('Player/'+n+'.ttp')).write_bytes(bytes(range(256))*20+n.encode())
 (save/'Region/r.0.0.7rg').write_bytes(b'\0region'*9000);iwe=pathlib.Path(root)/'userdata/IWE';(iwe/'abc').mkdir(parents=True);(iwe/'abc/world.sqlite').write_bytes(b'SQLite'*5000);(iwe/'Admin').mkdir();(iwe/'Admin/key').write_text('secret');(pathlib.Path(root)/'userdata/Saves/serveradmin.xml').write_text('<admins/>')
