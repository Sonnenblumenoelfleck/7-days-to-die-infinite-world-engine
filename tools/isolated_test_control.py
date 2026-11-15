"""Temporary process-control mod for explicit native test/bootstrap runs only."""
from pathlib import Path
import subprocess
import uuid
from contextlib import contextmanager

def install(root,role):
    root=Path(root).resolve()
    if not (root/'.iwe-test-environment').is_file() or role not in ('server','client'):
        raise ValueError('Explicit marked native test required')
    source=Path((root/'.iwe-test-environment').read_text().strip())
    managed=source/('7DaysToDieServer_Data/Managed' if role=='server' else '7DaysToDie_Data/Managed')
    target=root/'runtime/Mods/ZZZ_IsolatedRuntimeTestControl'
    if target.exists():raise ValueError('Previous isolated test control still installed; review it first')
    staging=root/'logs'/('isolated-test-control-building-'+uuid.uuid4().hex);staging.mkdir()
    code=Path(__file__).with_name('IsolatedRuntimeTestControl.cs')
    command=['mcs','-langversion:7.2','-warnaserror+','-target:library','-nostdlib']
    command+=['-r:'+str(managed/name) for name in ('mscorlib.dll','System.dll','System.Core.dll','netstandard.dll','UnityEngine.CoreModule.dll','Assembly-CSharp.dll','MemoryPack.dll')]
    subprocess.run(command+['-out:'+str(staging/'IsolatedRuntimeTestControl.dll'),str(code)],check=True)
    (staging/'ModInfo.xml').write_text('<xml><Name value="ZZZ_IsolatedRuntimeTestControl"/><DisplayName value="Isolated native test lifetime"/><Author value="IWE tests"/><Version value="1.0.0"/><SkipWithAntiCheat value="true"/></xml>\n')
    staging.rename(target)
    return target

def archive(root,label):
    root=Path(root);target=root/'runtime/Mods/ZZZ_IsolatedRuntimeTestControl'
    if target.exists():target.rename(root/'logs'/('isolated-test-control-'+label))

@contextmanager
def scope(root,role,label,enabled):
    installed=False
    try:
        if enabled:install(root,role);installed=True
        yield
    finally:
        if installed:archive(root,label)
