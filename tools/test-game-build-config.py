#!/usr/bin/env python3
"""Build mistakes that only the real game build would show, found without the game.

Covers the two failures of the first real build (instance handler registered from a static method, missing System.Xml)
for all sources and both roles. tools/check-game-sources.sh goes further but needs Roslyn.
"""
import pathlib,re,unittest
ROOT=pathlib.Path(__file__).resolve().parent.parent
GAME=['InfiniteWorld.Terrain.Experiment','InfiniteWorld.Bridge','InfiniteWorld.Bridge.Server','InfiniteWorld.Bridge.Client']
def plain(text):
 """Without comments and literals; lengths are not preserved."""
 return re.sub(r'//[^\n]*|/\*.*?\*/|@"(?:[^"]|"")*"|"(?:\\.|[^"\\\n])*"|\'(?:\\.|[^\'\\])\'',lambda m:' ' if m[0][0]=='/' else '0',text,flags=re.S)
def block(text,start):
 depth=0
 for i in range(start,len(text)):
  depth+=(text[i]=='{')-(text[i]=='}')
  if depth==0:return i
 return len(text)
def members(body):
 """(head, body) of everything declared directly in a class body."""
 i=0;head=0;out=[]
 while i<len(body):
  if body[i]==';':out.append((body[head:i],''));head=i+1
  elif body[i]=='{':
   end=block(body,i);out.append((body[head:i],body[i:end+1]));i=end;head=i+1
  i+=1
 return out
def classes(text):
 for m in re.finditer(r'\b(?:class|struct)\s+(\w+)[^{;]*\{',text):yield m[1],text[m.end():block(text,m.end()-1)]
def instance_use_in_static(text):
 text='\n'.join('' if l.lstrip().startswith('#') else l for l in plain(text).split('\n'));found=[]
 for name,body in classes(text):
  static,instance,bodies=set(),set(),[]
  for head,code in members(body):
   m=re.match(r'[^=(]*?\b(\w+)\s*(?:<[^>(]*>)?\s*\(',head)
   if not m or re.search(r'\b(class|struct|delegate|enum)\b',head):continue
   if re.search(r'\bstatic\b',head[:m.end()]):static.add(m[1]);bodies.append((m[1],code))
   elif m[1]!=name and m[1] not in ('if','for','foreach','while','switch','lock','using','catch'):instance.add(m[1])
  for method,code in bodies:
   for used in instance-static:
    # Passed as a delegate or called without an object. A local variable or parameter of that name is another thing.
    if re.search(r'(?<![\w.])'+used+r'\s*[();,]',code) and not re.search(r'[\w>\]]\s+'+used+r'\s*[=;,)(]',re.sub(r'\b(return|new|else|in|throw)\b','(',code)):found.append(name+'.'+method+' uses '+used)
 return found
class Build(unittest.TestCase):
 def test_static_methods_do_not_use_instance_methods(self):
  for folder in GAME:
   for file in sorted((ROOT/folder).glob('*.cs')):
    with self.subTest(file=file.name):self.assertEqual(instance_use_in_static(file.read_text()),[])
 def test_the_check_recognises_the_reported_mistake(self):
  bad='class S{ private static void Attach(){ Events.Update.RegisterHandler(Update); } private void Update(ref Data d){} }'
  self.assertEqual(instance_use_in_static(bad),['S.Attach uses Update']);self.assertEqual(instance_use_in_static(bad.replace('static ','')),[])
  self.assertEqual(instance_use_in_static('class S{ static void A(S s){ s.Update(1); /* Update(2) */ var t="Update("; } void Update(int i){} }'),[])
 def test_handlers_are_registered_once_per_process(self):
  text=(ROOT/'InfiniteWorld.Terrain.Experiment/StaticBlockLodService.cs').read_text();start=text[text.index('public void InitMod'):text.index('Attach();')]
  self.assertIn('RuntimeGuard.FirstStart',start);self.assertEqual(text.count('UnityUpdate.RegisterHandler'),1)
 def test_both_roles_get_the_same_framework_references(self):
  terrain=(ROOT/'tools/build-terrain-experiment.sh').read_text();line=[l for l in terrain.splitlines() if 'Assembly-CSharp.dll' in l]
  self.assertEqual(len(line),1,'one shared reference list for server and client')
  for name in ('mscorlib','System','System.Core','System.Xml','netstandard'):self.assertIn('"-r:$managed/'+name+'.dll"',line[0])
  self.assertIn('System.Xml.dll',(ROOT/'tools/build-mods.sh').read_text())
 def test_unity_modules_of_used_types_are_referenced(self):
  # Found by the first build against the game: these types moved out of the core module of Unity.
  terrain=(ROOT/'tools/build-terrain-experiment.sh').read_text();line=[l for l in terrain.splitlines() if 'Assembly-CSharp.dll' in l][0];sources=''.join(p.read_text() for p in (ROOT/'InfiniteWorld.Terrain.Experiment').glob('*.cs'))
  for module,types in {'TextRenderingModule':('TextAnchor','FontStyle'),'IMGUIModule':('GUIStyle','GUILayout'),'InputLegacyModule':('Input',),'JSONSerializeModule':('JsonUtility',),'AssetBundleModule':('AssetBundle',)}.items():
   if any(re.search(r'\b'+name+r'\.',sources) or re.search(r'\b'+name+r'\b\s+\w',sources) for name in types):self.assertIn('UnityEngine.'+module+'.dll',line)
  self.assertIn('Unity.Postprocessing.Runtime.dll',line)  # RadialFog replaces one shader of the picture effects.
 def test_listed_sources_exist_and_are_complete(self):
  text=(ROOT/'tools/build-terrain-experiment.sh').read_text();lists=[l.split() for l in re.findall(r'sources=\(([^)]*)\)',text)];self.assertEqual(len(lists),2)
  for files in lists:
   self.assertEqual(len(files),len(set(files)))
   for f in files:self.assertTrue((ROOT/f).is_file(),f)
  listed=set(sum(lists,[]))
  for f in (ROOT/GAME[0]).glob('*.cs'):self.assertIn(GAME[0]+'/'+f.name,listed,'source that no build uses')
  for f in re.findall(r'InfiniteWorld\.Generation/[\w.]+\.cs',text):self.assertTrue((ROOT/f).is_file(),f)
if __name__=='__main__':unittest.main()
