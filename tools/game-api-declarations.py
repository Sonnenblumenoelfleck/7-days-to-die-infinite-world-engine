#!/usr/bin/env python3
"""C# declarations of the recorded game interface, for tools/check-game-sources.sh only.

Written from Documentation/ROLE-integration-metadata.json (names and signatures, no code). The result is read by the
error-tolerant check; it is never compiled into anything and proves nothing about behaviour.
"""
import json,pathlib,re,sys
ROOT=pathlib.Path(__file__).resolve().parent.parent
# Relations the recorded metadata does not contain.
BASES={'ModEvents/ModEvent`1':'ModEvents.ModEventAbs<ModEvents.ModEventHandlerDelegate<T0>>','ModEvents/ModEventInterruptible`1':'ModEvents.ModEventAbs<ModEvents.ModEventInterruptibleHandlerDelegate<T0>>','World':'WorldBase','GameManager':'UnityEngine.MonoBehaviour','Origin':'UnityEngine.MonoBehaviour'}
KEYWORDS=set('event object string params lock in out ref is as base this checked default operator'.split())
def name(text):
 text=re.sub(r'`\d+','',text).replace('/','.').replace('!!','M').replace('!','T')
 return re.sub(r'\[0:?,?[^\]]*\]','[,]',text)
def split(text):
 depth=0;part='';out=[]
 for c in text:
  if c==',' and depth==0:out.append(part.strip());part='';continue
  depth+=c in '<[';depth-=c in '>]';part+=c
 return out+[part.strip()] if part.strip() else out
def member(m,static_types):
 signature,flags=m['signature'],m['flags'];at=signature.index(' (');result,args=name(signature[:at]),split(signature[at+2:-1]);n=m['name'];generic=max([int(x) for x in re.findall(r'!!(\d+)',signature)]+[-1])+1
 parameters=', '.join(('ref '+name(a[:-1]) if a.endswith('&') else name(a))+' p'+str(i) for i,a in enumerate(args))
 return n,result,parameters,'static ' if flags&16 else 'virtual ' if flags&64 and not flags&32 else '',generic
def declare(types,key,indent=1):
 t=types[key];short=key.split('/')[-1];arity=int(short.split('`')[1]) if '`' in short else 0;plain=short.split('`')[0];pad=' '*indent;methods=t['methods'];fields=t['fields'];generics='<'+', '.join('T'+str(i) for i in range(arity))+'>' if arity else ''
 if any(f['name']=='value__' for f in fields):return pad+'public enum '+plain+'{'+','.join(f['name']+'='+str(int.from_bytes(bytes.fromhex(f['constant']),'little',signed=True)) for f in fields if 'constant' in f)+'}\n'
 invoke=[m for m in methods if m['name']=='Invoke']
 if invoke and any(m['name']=='BeginInvoke' for m in methods):_,r,p,_,_=member(invoke[0],types);return pad+'public delegate '+r+' '+plain+generics+'('+p+');\n'
 kind='interface' if re.match(r'I[A-Z]',plain) else 'struct' if key.startswith('ModEvents/S') else 'class';out=pad+'public '+kind+' '+plain+generics+(' : '+BASES[key] if key in BASES else '')+' {\n';seen=set()
 for f in fields:
  if '<' in f['name'] or f['name'] in seen:continue
  seen.add(f['name']);instance=kind!='class' or f['name'][0].islower() or f['name'].startswith('m_')
  constant='constant' in f;out+=pad+' public '+('static ' if constant or not instance or f['name'] in STATIC else '')+name(f['type'])+' @'+f['name']+';\n'
 properties={}
 for m in methods:
  n,r,p,s,g=member(m,types)
  if '<' in n or n=='.cctor' or '.' in n and n!='.ctor':continue
  if re.match(r'[gs]et_',n) and (n.startswith('get_') and not p or n.startswith('set_') and ',' not in p):
   properties.setdefault(n[4:],[r if n.startswith('get_') else re.sub(r' p0$','',p),s]);continue
  if n.startswith(('add_','remove_','op_')):continue
  access='' if kind=='interface' else 'public ';body=';' if kind=='interface' else ' {throw null;}'
  if n=='.ctor':
   if p or kind=='class':out+=pad+' public '+plain+'('+p+'){throw null;}\n'
  else:out+=pad+' '+access+('' if kind=='interface' else s)+r+' @'+n+('<'+', '.join('M'+str(i) for i in range(g))+'>' if g else '')+'('+p+')'+body+'\n'
 for n,(r,s) in properties.items():
  if n not in seen:out+=pad+' '+('' if kind=='interface' else 'public '+s)+r+' @'+n+'{get;set;}\n'
 for nested in types:
  if nested.startswith(key+'/') and '/' not in nested[len(key)+1:]:out+=declare(types,nested,indent+1)
 return out+pad+'}\n'
STATIC={'Instance'}
def main():
 role=sys.argv[1];types=json.loads((ROOT/'Documentation'/(role+'-integration-metadata.json')).read_text())['types']
 STATIC.update(n for n in (f['name'] for f in types['ModEvents']['fields']))
 sys.stdout.write('// Recorded interface, declarations only.\n'+''.join(declare(types,k) for k in types if '/' not in k))
if __name__=='__main__':main()
