#!/usr/bin/env python3
"""Read ECMA-335 metadata without loading or executing game assemblies."""
import struct, pathlib, json, hashlib, sys
class Assembly:
 def __init__(self,path):
  self.path=path;self.b=pathlib.Path(path).read_bytes();b=self.b
  u16=lambda p:struct.unpack_from('<H',b,p)[0];u32=lambda p:struct.unpack_from('<I',b,p)[0]
  pe=u32(60);opt=pe+24;self.sections=[struct.unpack_from('<IIII',b,opt+u16(pe+20)+40*i+8) for i in range(u16(pe+6))]
  cli=self.offset(u32(opt+(112 if u16(opt)==0x20b else 96)+112));self.cli=cli
  md=self.offset(u32(cli+8));p=md+16+u32(md+12);p=(p+3)&~3;ns=u16(p+2);p+=4;streams={}
  for _ in range(ns):
   off,size=u32(p),u32(p+4);e=b.index(0,p+8);name=b[p+8:e].decode();streams[name]=(md+off,size);p=(e+4)&~3
  self.streams=streams;tab=streams.get('#~',streams.get('#-'))[0];heap=b[tab+6];valid=struct.unpack_from('<Q',b,tab+8)[0];p=tab+24
  self.counts={}
  for i in range(64):
   if valid>>i&1:self.counts[i]=u32(p);p+=4
  self.coded={'ResolutionScope':(2,[0,26,35,1]),'TypeDefOrRef':(2,[2,1,27]),'HasConstant':(2,[4,8,23]),'HasCustomAttribute':(5,[6,4,1,2,8,9,10,0,14,23,20,17,26,27,32,35,38,39,40,42,44,43]),'CustomAttributeType':(3,[6,10]),'HasFieldMarshal':(1,[4,8]),'HasDeclSecurity':(2,[2,6,32]),'MemberRefParent':(3,[2,1,26,6,27]),'HasSemantics':(1,[20,23]),'MethodDefOrRef':(1,[6,10]),'MemberForwarded':(1,[4,6]),'Implementation':(2,[38,35,39]),'TypeOrMethodDef':(1,[2,6])}
  schemas=['hsssg','ResolutionScope s s','i s s TypeDefOrRef 4 6','4','h s b','6','i h h s b 8','8','h h s','2 TypeDefOrRef','MemberRefParent s b','h HasConstant b','HasCustomAttribute CustomAttributeType b','HasFieldMarshal b','h HasDeclSecurity b','h i 2','i 4','b','2 20','20','h s TypeDefOrRef','2 23','23','h s b','h 6 HasSemantics','2 MethodDefOrRef MethodDefOrRef','s','b','h MemberForwarded s 26','i 4','i i','i','i h h h h i b s s','i','i i i','h h h h i b s s b','i 35','i i i 35','i s b','i i s s Implementation','i i s Implementation','2 2','h h TypeOrMethodDef s','MethodDefOrRef b','42 TypeDefOrRef']
  schemas[0]='h s g g g'
  def size(t):
   if t in ['h','i']:return {'h':2,'i':4}[t]
   if t in ['s','g','b']:return 4 if heap & {'s':1,'g':2,'b':4}[t] else 2
   if t.isdigit():return 4 if self.counts.get(int(t),0)>=65536 else 2
   bits,tables=self.coded[t];return 4 if max(self.counts.get(x,0) for x in tables)>=(1<<(16-bits)) else 2
  self.tables={};self.row_offsets={}
  for i in range(45):
   if i not in self.counts:continue
   sizes=[size(t) for t in schemas[i].split()];rows=[];offs=[]
   for _ in range(self.counts[i]):
    row=[];offs.append(p)
    for n in sizes:row.append(int.from_bytes(b[p:p+n],'little'));p+=n
    rows.append(row)
   self.tables[i]=rows;self.row_offsets[i]=offs
 def offset(self,rva):
  for vs,va,rs,rp in self.sections:
   if va<=rva<va+max(vs,rs):return rp+rva-va
  raise ValueError('RVA not mapped')
 def string(self,n):
  p=self.streams['#Strings'][0]+n;return self.b[p:self.b.index(0,p)].decode(errors='replace')
 def blob(self,n):
  p=self.streams['#Blob'][0]+n;v,k=self.compressed(self.b,p);return self.b[p+k:p+k+v]
 @staticmethod
 def compressed(b,p):
  a=b[p]
  if a<128:return a,1
  if a<192:return ((a&63)<<8)|b[p+1],2
  return ((a&31)<<24)|int.from_bytes(b[p+1:p+4],'big'),4
 def full_name(self,table,index):
  row=self.tables[table][index-1]
  name=self.string(row[1])
  if table==2:
   parent=next((r[1] for r in self.tables.get(41,[]) if r[0]==index),None)
   if parent:return self.full_name(2,parent)+'/'+name
  if table==1 and row[0]&3==3:
   return self.full_name(1,row[0]>>2)+'/'+name
  return '.'.join(filter(None,[self.string(row[2]),name]))
 def typename(self,token):
  tag=token&3;idx=token>>2
  if not idx:return '?'
  row=self.tables[{0:2,1:1,2:27}[tag]][idx-1]
  if tag==2:return 'TypeSpec'
  return self.full_name({0:2,1:1}[tag],idx)
 def signature(self,data):
  p=0
  names={1:'void',2:'bool',3:'char',4:'sbyte',5:'byte',6:'short',7:'ushort',8:'int',9:'uint',10:'long',11:'ulong',12:'float',13:'double',14:'string',24:'IntPtr',25:'UIntPtr',28:'object'}
  def read():
   nonlocal p
   v,k=self.compressed(data,p);p+=k;return v
  def typ():
   nonlocal p
   t=data[p];p+=1
   if t in names:return names[t]
   if t in [17,18]:return self.typename(read())
   if t==29:return typ()+'[]'
   if t==16:return typ()+'&'
   if t==15:return typ()+'*'
   if t in [19,30]:return ('!' if t==19 else '!!')+str(read())
   if t==21:
    base=typ();return base+'<'+','.join(typ() for _ in range(read()))+'>'
   if t in [31,32]:read();return typ()
   return 'element'+str(t)
  try:
   flags=data[p];p+=1
   if flags==6:return typ()
   if flags&16:read()
   count=read();ret=typ();return ret+' ('+', '.join(typ() for _ in range(count))+')'
  except (IndexError,KeyError):return 'unparsed:'+data.hex()
 def il(self,row):
  if not row[0]:return b''
  p=self.offset(row[0]);first=self.b[p]
  if first&3==2:return self.b[p+1:p+1+(first>>2)]
  size=struct.unpack_from('<I',self.b,p+4)[0];start=p+((struct.unpack_from('<H',self.b,p)[0]>>12)*4);return self.b[start:start+size]
 def report(self,selected):
  out={'path':self.path,'sha256':hashlib.sha256(self.b).hexdigest(),'assembly':[],'references':[],'types':{}}
  for r in self.tables.get(32,[]):out['assembly'].append({'name':self.string(r[7]),'version':'.'.join(map(str,r[1:5]))})
  for r in self.tables.get(35,[]):out['references'].append({'name':self.string(r[6]),'version':'.'.join(map(str,r[:4]))})
  types=self.tables.get(2,[]);methods=self.tables.get(6,[]);fields=self.tables.get(4,[])
  for i,r in enumerate(types):
   name=self.full_name(2,i+1)
   if not any(s in name for s in selected):continue
   end=types[i+1] if i+1<len(types) else [0,0,0,0,len(fields)+1,len(methods)+1]
   fs=[];ms=[]
   for j in range(r[4]-1,end[4]-1):
    f=fields[j];item={'name':self.string(f[1]),'type':self.signature(self.blob(f[2]))}
    for c in self.tables.get(11,[]):
     if c[1]==((j+1)<<2):
      raw=self.blob(c[2]);item['constant']=raw.decode('utf-16le') if c[0]==14 else raw.hex()
    fs.append(item)
   for j in range(r[5]-1,end[5]-1):
    m=methods[j];ms.append({'token':hex(0x06000000+j+1),'name':self.string(m[3]),'signature':self.signature(self.blob(m[4])),'flags':m[2],'il':self.il(m).hex()})
   out['types'][name]={'fields':fs,'methods':ms}
  return out
if __name__=='__main__':
 print(json.dumps(Assembly(sys.argv[1]).report(sys.argv[2:] or ['VersionInformation','Constants','IModApi','ModEvents','World','Chunk','Region','Origin','NetPackage','ConnectionManager','RWG','GameManager']),indent=2))
