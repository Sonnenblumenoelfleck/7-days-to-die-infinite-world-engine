#!/usr/bin/env python3
"""Reject development/test code even when hidden inside an allowlisted assembly."""
import argparse
from pathlib import Path
import re
from assembly_inventory import Assembly

BAD_PATH=re.compile(r'(?:^|/)(?:ZZZ_[^/]*|[^/]*(?:Benchmark|AutoJoin|FrameProbe|TestMod|Preview\d+[^/]*Probe)[^/]*)(?:/|$)',re.I)
BAD_CONTROL=('IWE_PP5_AUTOJOIN','IWE_ISOLATED_TEST_COMPONENTS','IWE_TEST_CONNECT_PORT','IWE_TEST_SHUTDOWN_SECONDS','IWE_COHERENT_PROBE','IWE_PLAYABLE_PROBE',
 'IWE_PP4_NATIVE_PROBE','IWE_PP4_CLIENT_PROBE','IWE_M6_PROBE','IWE_M8_PROBE',
 'IWE_PP12_BENCH','IWE_M7_PLAYER_PROBE','IWE_TERRAIN_PROBE','IWE_LOD_UI_PROBE','nativeDirectConnectButton=true','test-only synthetic occupied')

def check_assembly(path):
    assembly=Assembly(str(path))
    for index in range(len(assembly.tables.get(2,[]))):
        name=assembly.full_name(2,index+1)
        if re.search(r'Benchmark|AutoJoin',name,re.I) or re.search(r'(?:^|[./+])(?:\w*Probe|ProbeTiles)(?:$|[</+])',name,re.I):
            raise ValueError('Development type in production assembly: '+name)
    for row in assembly.tables.get(6,[]):
        if assembly.string(row[3]) in ('Probe','NativeProbe','TestUpdate','BusySlot','BudgetEnd','ValidateFrustum','ValidatePoses'):
            raise ValueError('Development method in production assembly: '+assembly.string(row[3]))
    raw=Path(path).read_bytes()
    for token in BAD_CONTROL:
        if token.encode() in raw or token.encode('utf-16le') in raw:
            raise ValueError('Development control in production assembly: '+token)

def check_directory(root):
    if not root.is_dir():raise ValueError('Production package directory required')
    checked=0
    for path in root.rglob('*'):
        if BAD_PATH.search(path.relative_to(root).as_posix()):raise ValueError('Test/benchmark package path: '+str(path))
        if path.is_file() and path.suffix.lower() in ('.dll','.exe'):
            check_assembly(path);checked+=1
    if checked==0:raise ValueError('No production assemblies checked')
    return checked

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('package',type=Path);a=p.parse_args()
    print('PASS production component policy:',check_directory(a.package),'assemblies')
