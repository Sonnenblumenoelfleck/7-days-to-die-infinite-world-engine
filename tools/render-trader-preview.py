#!/usr/bin/env python3
"""Map of planned traders and quest buildings as SVG, from the same planner as the dashboard.

  python3 tools/render-trader-preview.py CATALOGUE OUTPUT_DIR [SEED ...]

A map made with tools/trader-fixtures/catalogue.txt shows invented traders and says so.
"""
import concurrent.futures,html,json,pathlib,subprocess,sys
ROOT=pathlib.Path(__file__).resolve().parent.parent;PALETTE=[(65,110,65),(190,161,90),(219,229,234),(112,105,83),(78,66,61)]
def tile(seed,x,z,text,level=6):
 body=dict(op='preview',seed=str(seed),shape='natural-v1',options='',x=str(x),z=str(z),level=level,wilderness=True,quests=True,traders='normal;starter=1;quests=1',traderCatalogue=text)
 r=subprocess.run(['mono',str(ROOT/'artifacts/IWE.WorldManager.exe')],input=json.dumps(body),capture_output=True,text=True,timeout=240)
 if r.returncode:raise SystemExit(r.stderr.strip())
 return json.loads(r.stdout)
def render(seed,tiles,invented):
 size=tiles[0]['size'];x0=min(int(t['x']) for t in tiles);z1=max(int(t['z'])+size for t in tiles);span=max(int(t['x'])+size for t in tiles)-x0;k=1000/span;out=[]
 X=lambda v:round((int(v)-x0)*k,1);Z=lambda v:round((z1-int(v))*k,1);cell=size/32
 for t in tiles:
  for i,(biome,height) in enumerate(t['pixels']):
   c=[min(255,int(v*(.55+height/220))) for v in PALETTE[biome]];out.append('<rect x="%s" y="%s" width="%.1f" height="%.1f" fill="rgb(%d,%d,%d)"/>'%(X(int(t['x'])+i%32*cell),Z(int(t['z'])+(i//32+1)*cell),cell*k+.3,cell*k+.3,*c))
 seen=set()
 def once(row):
  new=row['id'] not in seen;seen.add(row['id']);return new
 line=lambda a,b,c,d,colour,w:'<line x1="%s" y1="%s" x2="%s" y2="%s" stroke="%s" stroke-width="%.1f"/>'%(X(a),Z(b),X(c),Z(d),colour,w)
 for t in tiles:
  out+=[line(r['x0'],r['z0'],r['x1'],r['z1'],'#b79d71' if r['dry'] else '#59b6e8',max(1,r['width']*2*k)) for r in t['rivers']]
  for lake in t['lakes']:out+=['<rect x="%s" y="%s" width="%.1f" height="%.1f" fill="#59b6e8"/>'%(X(a),Z(int(b)+n),n*k+.2,n*k+.2) for a,b,n in lake['cells']]
 for t in tiles:
  out+=['<polyline points="%s" fill="none" stroke="#e8dcc0" stroke-width="1.6"/>'%' '.join('%s,%s'%(X(a),Z(b)) for a,b in r['points']) for r in t['roads'] if once(r)]
 for t in tiles:
  out+=['<rect x="%.1f" y="%.1f" width="%.1f" height="%.1f" fill="none" stroke="#f6d785" stroke-width="1.5"/>'%(X(c['x'])-c['radius']*k,Z(c['z'])-c['radius']*k,2*c['radius']*k,2*c['radius']*k) for c in t['cities'] if once(c)]
  out+=['<circle cx="%s" cy="%s" r="2.5" fill="%s"/>'%(X(p['x']),Z(p['z']),'#d9edfc' if p['access'] else '#ff3b30') for p in t['pois'] if once(p)]
 for t in tiles:
  out+=['<circle cx="%s" cy="%s" r="3.5" fill="#ffe14d" stroke="#333" stroke-width=".5"><title>%s tier %d</title></circle>'%(X(q['x']),Z(q['z']),html.escape(q['prefab']),q['tier']) for q in t['questPlaces']]
  out+=['<text x="%s" y="%s" fill="#ff9d96" font-size="11" text-anchor="middle">%s</text>'%(X(r['x']),Z(r['z']),r['reason']) for r in t['tradersRejected']]
 for t in tiles:
  for q in t['traders']:
   a,b,r=X(q['x']),Z(q['z']),q['catchment']*k;out.append('<rect x="%.1f" y="%.1f" width="%.1f" height="%.1f" fill="none" stroke="#e0529c" stroke-dasharray="6 5"/><rect x="%.1f" y="%.1f" width="12" height="12" fill="#e0529c" stroke="#fff" stroke-width="1.5"/><text x="%.1f" y="%.1f" fill="#fff" font-size="13">%s</text>'%(a-r,b-r,2*r,2*r,a-6,b-6,a+9,b+5,('Start: ' if q['starter'] else '')+html.escape(q['prefab'])))
 notes=['Seed %s, %d x %d blocks'%(seed,span,span)+(' - INVENTED trader records, not places of the game' if invented else ''),'pink: trader and quest catchment; yellow: quest building; white: other building; red: building without a road','yellow frame: town; red text: why a cell has no trader']
 out+=['<text x="8" y="%d" fill="#fff" font-size="14">%s</text>'%(1020+i*18,n) for i,n in enumerate(notes)]
 return '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1000 1065" font-family="sans-serif"><rect width="1000" height="1065" fill="#101b25"/><g clip-path="url(#c)">'+''.join(out[:-3])+'</g><clipPath id="c"><rect width="1000" height="1000"/></clipPath>'+''.join(out[-3:])+'</svg>'
if __name__=='__main__':
 if len(sys.argv)<3:raise SystemExit(__doc__)
 text=pathlib.Path(sys.argv[1]).read_text();folder=pathlib.Path(sys.argv[2]);folder.mkdir(parents=True,exist_ok=True);seeds=sys.argv[3:] or ['414141','7','99']
 with concurrent.futures.ThreadPoolExecutor(4) as pool:
  jobs={s:[pool.submit(tile,s,x,z,text) for z in (-1,0) for x in (-1,0)] for s in seeds}
  for s in seeds:
   tiles=[j.result() for j in jobs[s]];(folder/('trader-preview-'+s+'.svg')).write_text(render(s,tiles,'fixture_' in text));n=lambda key:len({r['id'] for t in tiles for r in t[key]});print('PREVIEW seed=%s towns=%d traders=%d starter=%d questBuildings=%d buildings=%d withoutRoad=%d'%(s,n('cities'),n('traders'),len({r['id'] for t in tiles for r in t['traders'] if r['starter']}),n('questPlaces'),n('pois'),len({p['id'] for t in tiles for p in t['pois'] if not p['access']})))
