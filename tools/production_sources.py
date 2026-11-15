#!/usr/bin/env python3
"""Compile-time separation for legacy embedded development probes.

Original development sources stay intact. Release compilers consume generated
copies with only the explicitly listed test members/calls removed. Worldgen source
and immutable generator fingerprints are not rewritten. Fail closed on source drift.
"""
import argparse
import hashlib
import json
from pathlib import Path
import re

DEVELOPMENT_FILES = frozenset(('Preview4NativeProbe.cs','Preview4ClientProbe.cs',
 'DamageNativeProbe.cs','PlayableNativeProbe.cs','ExpansionNativeProbe.cs',
 'InfiniteNativeProbe.cs','AdvancedNativeProbe.cs','LodUiProbe.cs','TerrainMod.cs'))

def exact(text, old, new='', count=1):
    if text.count(old) != count:
        raise ValueError('Release source policy drift: '+old[:100])
    return text.replace(old,new)

def member(text, declaration):
    start=text.index(declaration)
    if text.count(declaration)!=1:raise ValueError('Ambiguous development member')
    brace=text.index('{',start)
    # Ignore strings, character literals and comments when balancing C# bodies.
    tokens=re.compile(r'@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'|//[^\n]*|/\*[\s\S]*?\*/|[{}]')
    depth=0
    for token in tokens.finditer(text,brace):
        if token.group()=='{':depth+=1
        elif token.group()=='}':
            depth-=1
            if depth==0:return text[:start]+text[token.end():]
    raise ValueError('Unbalanced development member')

def production(name,text):
    if name=='CoherentTerrainMod.cs':
        text=exact(text,'private readonly ExpansionNativeProbe expansionProbe=new ExpansionNativeProbe();')
        text=exact(text,'private bool requested,verified,worldReady;','private bool worldReady;')
        text=exact(text,'if(Environment.GetEnvironmentVariable("IWE_COHERENT_PROBE")=="1")CoherentDistantAdapter.Probe();')
        text=exact(text,'    Probe();\n')
        text=exact(text,'if(worldReady&&Expansion!=null)expansionProbe.Update();')
        text=member(text,'private void Probe()')
        text=exact(text,'verified=true;')
    elif name=='InfiniteNativeWorldAdapter.cs':
        for field,typ,flag in [('probe','InfiniteNativeProbe','IWE_M6_PROBE'),('advancedProbe','AdvancedNativeProbe','IWE_M8_PROBE'),('playableProbe','PlayableNativeProbe','IWE_FEATURE_PROBE'),('cityProbe','Preview4NativeProbe','IWE_PP4_NATIVE_PROBE')]:
            text=exact(text,'private '+typ+' '+field+';')
            lines=[line for line in text.splitlines(True) if flag in line]
            if len(lines)!=1:raise ValueError('Development initializer drift: '+flag)
            text=exact(text,lines[0])
            text=exact(text,field+'=null;')
            text=exact(text,'if('+field+'!=null)'+field+'.Before(Model);')
            text=exact(text,'if('+field+'!=null)'+field+'.After(Model,owner,raw);')
    elif name=='CoherentDistantAdapter.cs':
        text=member(text,'public static void Probe()')
        text=member(text,'private sealed class ProbeTiles:')
    elif name=='ProceduralDistantRenderer.cs':text=member(text,'public static void Probe()')
    elif name=='IweDebugHud.cs':text=member(text,'public void NativeProbe()')
    elif name=='PlayerPositionDiagnostics.cs':text=member(text,'public static void Probe(World world)')
    elif name=='PlayableCorridorAdapter.cs':
        text=exact(text,'private bool planned,probeSaved;','private bool planned;')
        text=exact(text,'probeSaved=false;')
        text=exact(text,'bool demand=Environment.GetEnvironmentVariable("IWE_PLAYABLE_PROBE")=="1";','bool demand=false;')
        text=member(text,'if(state==PlayableAreaState.Ready&&!probeSaved&&Environment.GetEnvironmentVariable("IWE_PLAYABLE_PROBE")=="1")')
    elif name=='ClientMod.cs':
        text=exact(text,'private DateTime testStopAt=DateTime.MaxValue;')
        text=exact(text,'int seconds;string root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");')
        text=member(text,'if(int.TryParse(Environment.GetEnvironmentVariable("IWE_TEST_SHUTDOWN_SECONDS"),out seconds)')
        text=member(text,'private void TestUpdate(')
    elif name=='ServerMod.cs':
        text=exact(text,'private DateTime testStopAt=DateTime.MaxValue;')
        text=exact(text,'int seconds;string testRoot=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");')
        text=member(text,'if(int.TryParse(Environment.GetEnvironmentVariable("IWE_TEST_SHUTDOWN_SECONDS"),out seconds)')
        text=member(text,'if(now>=testStopAt)')
    return text

def generate(paths,output):
    output.mkdir(parents=True,exist_ok=True);result=[];manifest=[]
    for path in paths:
        if path.name in DEVELOPMENT_FILES:
            manifest.append(dict(source=str(path),excluded=True));continue
        raw=path.read_bytes();text=production(path.name,raw.decode());target=output/path.name
        if target in result:raise ValueError('Ambiguous source basename')
        target.write_text(text);result.append(target)
        manifest.append(dict(source=str(path),sha256=hashlib.sha256(raw).hexdigest(),productionSha256=hashlib.sha256(target.read_bytes()).hexdigest()))
    (output/'SOURCE_POLICY.json').write_text(json.dumps(manifest,indent=2)+'\n')
    return result

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('output',type=Path);p.add_argument('sources',nargs='+',type=Path);a=p.parse_args()
    for path in generate(a.sources,a.output):print(path)
