#!/usr/bin/env python3
"""Index actual b10 biome decoration metadata; no native IDs are hardcoded."""
import pathlib,sys,xml.etree.ElementTree as E,json,hashlib
root=pathlib.Path(__file__).resolve().parent.parent
config=pathlib.Path(sys.argv[1])/'Data/Config'
blocks={b.get('name'):b for b in E.parse(config/'blocks.xml').getroot().findall('block')}
def properties(name):
 own={p.get('name'):p.get('value') for p in blocks[name].findall('property')}
 inherited=properties(own['Extends']) if own.get('Extends') in blocks else {}
 inherited.update(own);return inherited
rows=[];excluded=[]
for biome in E.parse(config/'biomes.xml').getroot().findall('.//biome'):
 name=biome.get('name')
 if name not in ('pine_forest','desert','snow','wasteland','burnt_forest'):continue
 merged={}
 for d in biome.findall('.//decoration'):
  block=d.get('blockname','')
  if d.get('type')!='block' or block not in blocks:continue
  if not block.startswith(('tree','plant','rock','resourceRock','mushroom','driftwood','rubblePile','emberPile','decoCow')):
   excluded.append({'biome':name,'block':block,'reason':'loot helper, trap, entity, or gameplay container'});continue
  prob=float(d.get('prob','0'))
  merged[block]=max(merged.get(block,(0,0))[0],prob),int(d.get('rotatemax','0'))
 for block,(prob,rotation) in sorted(merged.items()):
  if not prob:continue
  canopy=properties(block).get('IsDistantDecoration')=='true' and block.startswith('tree') and not any(v in block.lower() for v in ('grass','shrub','bush','stump','azalea','leaf','juniper'))
  category='Tree' if canopy else 'Grass' if 'grass' in block.lower() else 'Flower' if block.startswith('planted') else 'Rock' if block.startswith(('rock','resourceRock','rubble','ember','driftwood','decoCow')) else 'Bush'
  rows.append(dict(biome=name,block=block,category=category,probability=prob,rotation=rotation))
biomes={'pine_forest':'Forest','desert':'Desert','snow':'Snow','wasteland':'Wasteland','burnt_forest':'Burnt'}
lines=['// Generated from verified installed b10 biomes.xml and blocks.xml.','namespace InfiniteWorld.Generation { public static class VanillaVegetationCatalog {','public static readonly VegetationEntry[] Entries={']
for r in rows:lines.append('new VegetationEntry(AdvancedBiome.%s,"%s","%s",%s,%s),'%(biomes[r['biome']],r['block'],r['category'],repr(r['probability']),r['rotation']))
lines+=['}; }}']
(root/'InfiniteWorld.Generation/VanillaVegetationCatalog.Generated.cs').write_text('\n'.join(lines)+'\n')
alias=root/'Packaging/TerrainShared/Config/blocks.xml';tree=E.parse(alias);app=tree.getroot().find('append');existing={b.get('name') for b in app.findall('block')}
for b in list(app):
 if b.get('name')=='IWE_treePlainsTree':app.remove(b)
for block in sorted({r['block'] for r in rows if r['category']=='Tree'}):
 if 'IWE_'+block in existing:continue
 b=E.SubElement(app,'block',{'name':'IWE_'+block})
 for key,value in [('Extends',block),('Shape','ModelEntity'),('IsDistantDecoration','false'),('CreativeMode','None')]:E.SubElement(b,'property',{'name':key,'value':value})
E.indent(tree);tree.write(alias,encoding='unicode')
report={'source_sha256':{n:hashlib.sha256((config/n).read_bytes()).hexdigest() for n in ('biomes.xml','blocks.xml')},'entries':rows,'excluded':excluded,'interpretation':'Maximum probability across biome/subbiome rules; terrain/altitude-specific subbiome conditions are not reproduced verbatim.'}
(root/'Compatibility/PP10_VEGETATION_CATALOG.json').write_text(json.dumps(report,indent=2)+'\n')
print('Vegetation catalog:',len(rows),'biome entries;',len({r['block'] for r in rows}),'distinct blocks')
