"""Audit pass metadata and exact native compiled programs; no pixel claim."""
import pathlib,sys,UnityPy
p=next((pathlib.Path(sys.argv[1])/'Data/Addressables/Standalone').glob('*unitybuiltinshaders.bundle'))
def shaders(path):
 return {o.read_typetree()['m_ParsedForm']['m_Name']:o.read_typetree() for o in UnityPy.load(str(path)).objects if o.type.name=='Shader'}
a=shaders(p);b=shaders(sys.argv[2]);tree='IWE/Vegetation/CutoutTwoSided'
for original,clone in [('Nature/Terrain/Diffuse','IWE/Terrain/DiffuseForward'),('Hidden/TerrainEngine/Splatmap/Diffuse-AddPass','IWE/Terrain/DiffuseAddForward')]+([('Legacy Shaders/Transparent/Cutout/VertexLit',tree)] if tree in b else []):
 x,y=a[original],b[clone]
 for key in ['platforms','offsets','compressedLengths','decompressedLengths','compressedBlob','stageCounts']:
  assert x[key]==y[key],key
 for before,after in zip(x['m_ParsedForm']['m_SubShaders'],y['m_ParsedForm']['m_SubShaders']):
  if clone==tree:
   # The only difference: both sides are drawn.
   assert all(q['m_State']['culling']['val']==0 for q in after['m_Passes'])
   for q in after['m_Passes']:q['m_State']['culling']['val']=2.0
  assert after['m_Passes']==[p for p in before['m_Passes'] if p['m_State']['m_Name'].upper()!='DEFERRED']
 print('PASS',clone,'compiledProgramsIdentical=true forwardPassMetadataIdentical=true deferredPassAbsent=true')

for obj in UnityPy.load(sys.argv[2]).objects:
 if obj.type.name=="AssetBundle":
  entries=obj.read_typetree()["m_Container"]
  assert len(entries)==len(b) and all(key==key.lower() for key,value in entries), "Asset paths must be canonical lowercase"
print("PASS canonical shader asset paths")
