"""Keep the existing generation identity for three reviewed client bootstrap edits.

No terrain/planner/native generation instructions are excluded. Exact fail-closed
reconstruction of PP14's hashed source allows client startup support without
invalidating existing native saves. Build identity still hashes the actual source.
"""
def generation_source(path):
 text=path.read_bytes()
 if path.name!='CoherentTerrainMod.cs':return text
 replacements=[
 (b'   NativeChunkStreaming.Install(harmony);\n',b''),
 (b'   MultiplayerClientContext.Prepare();\n',b''),
 (b'if(!MultiplayerClientContext.Owns(root)&&(string.IsNullOrEmpty(root)||!File.Exists(Path.Combine(root,".iwe-test-environment"))||!File.Exists(Path.Combine(root,".iwe-coherent-profile"))||Path.GetFullPath(GameIO.GetUserGameDataDir())!=Path.GetFullPath(Path.Combine(root,"userdata"))))',b'if(string.IsNullOrEmpty(root)||!File.Exists(Path.Combine(root,".iwe-test-environment"))||!File.Exists(Path.Combine(root,".iwe-coherent-profile"))||Path.GetFullPath(GameIO.GetUserGameDataDir())!=Path.GetFullPath(Path.Combine(root,"userdata")))'),
 (b'string lockDir=Path.Combine(MultiplayerClientContext.SessionData(root),"IWE")',b'string lockDir=Path.Combine(GameIO.GetUserGameDataDir(),"IWE")')]
 for before,after in replacements:
  if text.count(before)!=1:raise ValueError('PP15 bootstrap-only generation contract drift')
  text=text.replace(before,after)
 return text
