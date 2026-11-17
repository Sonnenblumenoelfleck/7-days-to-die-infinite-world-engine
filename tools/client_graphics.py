#!/usr/bin/env python3
"""Validated renderer policy and launch-time diagnostics; never edits Unity preferences."""
import json
import os
from pathlib import Path
import re
import signal
import subprocess
import sys
import time
from vulkan_backend import select as select_vulkan_backend


def renderer_arguments(renderer, env):
    if renderer not in ('vulkan', 'opengl'):
        raise ValueError('Renderer must be opengl or vulkan')
    args = ['-force-vulkan' if renderer == 'vulkan' else '-force-glcore']
    presentation = env.get('IWE_CLIENT_PRESENTATION')
    if presentation is None:
        presentation = env.get('IWE_VULKAN_PRESENTATION', 'native') if renderer == 'vulkan' else 'native'
    if presentation not in ('windowed', 'native', 'fullscreen', 'borderless'):
        raise ValueError('Presentation must be windowed, native, fullscreen or borderless')
    if renderer == 'vulkan':
        args += ['-skipintro']
        if presentation != 'native':
            args += ['-screen-fullscreen', '0' if presentation == 'windowed' else '1']
            if presentation in ('fullscreen', 'borderless'):
                args += ['-window-mode','borderless']
        # LinuxFullscreenCoordinator commits real FullScreenWindow only after the
        # compositor has acknowledged decoration removal. Do not race native WSI here.
        device = env.get('IWE_VULKAN_DEVICE_INDEX')
        if device is not None:
            if not re.fullmatch(r'[0-9]+', device) or not 0 <= int(device) <= 63:
                raise ValueError('IWE_VULKAN_DEVICE_INDEX must be an integer from 0 to 63')
            args += ['-force-device-index', str(int(device))]
        for key in ('VK_DRIVER_FILES', 'VK_ICD_FILENAMES'):
            if key in env:
                paths = env[key].split(os.pathsep)
                if any(not p or not Path(p).is_file() for p in paths):
                    raise ValueError(key + ' contains a missing ICD manifest; use the actual installed filename')
    elif presentation != 'native':
        args += ['-screen-fullscreen', '0' if presentation == 'windowed' else '1']
        if presentation in ('fullscreen', 'borderless'):
            args += ['-window-mode', 'borderless']
    benchmark_size = env.get('IWE_BENCHMARK_RESOLUTION')
    if benchmark_size is not None:
        if env.get('IWE_EXPLICIT_BENCHMARK') != '1' or not re.fullmatch(r'[0-9]{3,5}x[0-9]{3,5}', benchmark_size):
            raise ValueError('Benchmark resolution requires IWE_EXPLICIT_BENCHMARK=1 and WIDTHxHEIGHT')
        width, height = map(int, benchmark_size.split('x'))
        if not 640 <= width <= 16384 or not 480 <= height <= 16384:
            raise ValueError('Benchmark resolution outside supported diagnostic limits')
        args += ['-screen-width', str(width), '-screen-height', str(height)]
    monitor = env.get('IWE_DISPLAY_MONITOR')
    if monitor is not None:
        if not re.fullmatch(r'[1-9][0-9]?', monitor):
            raise ValueError('IWE_DISPLAY_MONITOR must be a one-based monitor index from 1 to 99')
        args += ['-monitor', monitor]
    return args


def resolve_presentation(root, renderer, env):
    explicit = env.get('IWE_CLIENT_PRESENTATION') or (env.get('IWE_VULKAN_PRESENTATION') if renderer == 'vulkan' else None)
    requested = explicit or 'native'
    if requested not in ('native', 'windowed', 'fullscreen', 'borderless'):
        raise ValueError('Presentation must be windowed, fullscreen, borderless or native')
    if requested != 'native':
        return requested
    if renderer == 'opengl':
        return 'native'
    # Unity PlayerPrefs are authoritative. Sidecars/pending markers are retained
    # for diagnostics, never used to reset a normal launch.
    return 'native'


def observed_api(text):
    if 'Vulkan API version' in text or 'DISPLAY_STATE api=Vulkan' in text:
        return 'vulkan'
    if re.search(r'Version:\s*[^\n]*OpenGL|Renderer:.*\n\s*Vendor:.*\n\s*Version:', text):
        return 'opengl'
    return None


def isolate_test_components(root, env):
    """Normal launches exclude test Mods, including legacy helpers enabled by files.

    Park instead of delete, and restore only explicitly requested components in a
    verified isolated root. Public packages independently reject these assemblies.
    """
    import shutil
    root=Path(root).resolve();child=env.copy()
    explicit=child.get('IWE_ISOLATED_TEST_COMPONENTS')=='1'
    if explicit and (child.get('IWE_AUTOMATION_ROOT')!=str(root) or
                     not all((root/name).is_file() for name in ('.iwe-test-environment','.iwe-benchmark-environment'))):
        raise ValueError('Test components require explicit opt-in and the exact marked isolated root')
    requested=set(filter(None,child.get('IWE_TEST_COMPONENTS','').split(','))) if explicit else set()
    pattern=re.compile(r'^ZZZ_[A-Za-z0-9_-]+$',re.I)
    if any(not pattern.match(name) or Path(name).name!=name for name in requested):
        raise ValueError('Unreviewed isolated test component request')
    changes=[]
    # b10 loads user-data Mods as well as the installation's legacy Mods path.
    # Keep independent parking indices so equal names cannot overwrite history.
    for mods,park in ((root/'runtime/Mods',root/'test-components'),(root/'userdata/Mods',root/'test-components/userdata')):
        if mods.is_symlink():raise ValueError('Symlinked Mods directory refused for test isolation')
        index=park/'parked.json';records=json.loads(index.read_text()) if index.is_file() else {}
        if any(Path(name).name!=name or Path(path).name!=path for name,path in records.items()):
            raise ValueError('Invalid parked test component index')
        for folder in list(mods.iterdir()) if mods.is_dir() else []:
            if not folder.is_dir() or not pattern.match(folder.name) or folder.name in requested:continue
            if folder.is_symlink():raise ValueError('Symlinked test component refused')
            park.mkdir(parents=True,exist_ok=True);destination=folder.name+'-'+str(time.time_ns())
            folder.rename(park/destination);records[folder.name]=destination;changes.append('parked:'+folder.name)
        for name in requested:
            destination=mods/name
            if not destination.exists() and name in records:
                source=park/records[name]
                if source.is_symlink() or not source.is_dir():raise ValueError('Parked test component unavailable')
                mods.mkdir(parents=True,exist_ok=True);source.rename(destination);records.pop(name);changes.append('restored:'+name)
        if park.exists():
            temp=index.with_suffix('.tmp');temp.write_text(json.dumps(records,sort_keys=True));temp.replace(index)
    if not explicit:
        for key in list(child):
            if re.match(r'IWE_PP[0-9]+_',key) or key in ('IWE_FULLSCREEN_PROBE','IWE_FEATURE_PROBE','IWE_COHERENT_PROBE','IWE_ISOLATED_TEST_CONTROL','IWE_TEST_SHUTDOWN_SECONDS','IWE_TEST_CONNECT_PORT') or re.match(r'IWE_M[0-9]+_PROBE$',key):child.pop(key,None)
        child.pop('IWE_TEST_COMPONENTS',None);child.pop('IWE_AUTOMATION_ROOT',None)
    if changes:print('IWE_TEST_COMPONENT_POLICY '+','.join(changes),flush=True)
    return child


def launch(root, renderer):
    root = Path(root).resolve()
    if not (root / '.iwe-test-environment').is_file():
        raise ValueError('Marked isolated client required')
    runtime = root / 'runtime'
    for command in Path('/proc').glob('[0-9]*/cmdline'):
        try:
            parts=command.read_bytes().rstrip(b'\0').split(b'\0')
            if parts and Path(os.fsdecode(parts[0])).name=='7DaysToDie.x86_64' and os.fsencode('-UserDataFolder='+str(root/'userdata')) in parts:
                raise ValueError('This client profile is already running; refusing concurrent PlayerPrefs/save access')
        except (FileNotFoundError,PermissionError,ProcessLookupError):pass
    env = isolate_test_components(root,os.environ)
    if (root / '.iwe-advanced-profile').is_file() and (
            env.get('IWE_NATIVE_TERRAIN') != 'coherent-v2' or env.get('IWE_ADVANCED_WORLD') != '1'):
        raise ValueError('Advanced world launch requires the complete world-profile environment; use run-client-release-test.sh or run-selected-world.sh, not client_graphics.py directly')
    if env.get('IWE_EXPLICIT_BENCHMARK') == '1' and not (root / '.iwe-benchmark-environment').is_file():
        raise ValueError('Explicit benchmark overrides require a marked benchmark root')
    presentation = resolve_presentation(root, renderer, env)
    env['IWE_CLIENT_PRESENTATION'] = presentation
    if renderer == 'vulkan':
        env['IWE_DISPLAY_MODE'] = presentation
    env.update(IWE_TEST_ROOT=str(root), XDG_CONFIG_HOME=str(root/'home/.config'), XDG_DATA_HOME=str(root/'home/.local/share'), LD_LIBRARY_PATH=str(runtime))
    backend_report = None
    if renderer == 'vulkan':
        env, backend_report = select_vulkan_backend(root, env)
    args = renderer_arguments(renderer, env)
    # Nanosecond suffix prevents repeated launches from overwriting diagnostic evidence.
    log = root / 'logs' / ('manual-client-' + time.strftime('%Y%m%d-%H%M%S') + '-' + str(time.time_ns() % 1000000000) + '.log')
    args = [str(runtime / '7DaysToDie.x86_64')] + args + ['-EACEnabled=false', '-logfile', str(log), '-UserDataFolder=' + str(root / 'userdata')]
    env.pop('IWE_TEST_SHUTDOWN_SECONDS', None)
    env.update(IWE_TEST_ROOT=str(root), XDG_CONFIG_HOME=str(root / 'home/.config'), XDG_DATA_HOME=str(root / 'home/.local/share'), LD_LIBRARY_PATH=str(runtime))
    report = {'presentationRequested': os.environ.get('IWE_CLIENT_PRESENTATION', os.environ.get('IWE_VULKAN_PRESENTATION', 'native')), 'presentationResolved': presentation, 'requested': renderer, 'actual': None, 'arguments': args, 'log': str(log), 'environment': {k: env[k] for k in ('DISPLAY', 'WAYLAND_DISPLAY', 'XDG_SESSION_TYPE', 'VK_DRIVER_FILES', 'VK_ICD_FILENAMES', 'DRI_PRIME', 'MESA_VK_DEVICE_SELECT', 'IWE_VULKAN_DEVICE_INDEX', 'IWE_VULKAN_PRESENTATION', 'IWE_DISPLAY_MODE', 'IWE_DISPLAY_MONITOR') if k in env}, 'stages': [], 'visualValidation': False, 'vulkanBackend': backend_report}
    summary = Path(str(log) + '.launch.json')
    def save():
        temp = summary.with_suffix('.tmp')
        temp.write_text(json.dumps(report, indent=2) + '\n')
        temp.replace(summary)
    print('IWE_GRAPHICS_LAUNCH ' + json.dumps(report), flush=True)
    save()
    process = subprocess.Popen(args, cwd=runtime, env=env)
    def forward(signum, frame):
        if process.poll() is None:
            process.send_signal(signum)
    signal.signal(signal.SIGTERM, forward)
    signal.signal(signal.SIGINT, forward)
    started = time.monotonic()
    checkpoints = [('device', 'GfxDevice: creating device'), ('mono', 'Begin MonoManager'), ('game', 'Last played version:'), ('iwe', '[IWE]'), ('ui', '[XUi] Initialized all window groups'), ('world', 'StartGame done'), ('lod', 'M7_LOD_METRIC')]
    warned = False
    observed_backend = False
    log_offset = 0
    tail_text = ''
    while process.poll() is None:
        try:
            # Read only appended bounded log data; never rescan a growing gameplay log.
            with log.open(errors='replace') as stream:
                stream.seek(log_offset)
                chunk = stream.read(128 * 1024)
                log_offset = stream.tell()
            tail_text = (tail_text + chunk)[-256*1024:]
            text = tail_text
            changed = False
            if renderer == 'vulkan' and not observed_backend:
                try:
                    maps = Path('/proc/'+str(process.pid)+'/maps').read_text()
                    expected = backend_report.get('library')
                    if expected and expected in maps:
                        backend_report['activeLibraryObserved'] = expected
                        observed_backend = True
                        changed = True
                        print('IWE_VULKAN_LIBRARY_OBSERVED '+expected, flush=True)
                    if backend_report['backend']=='amdvlk' and 'libvulkan_radeon.so' in maps:
                        report['backendError']='Unexpected RADV module in AMDVLK process; refusing fallback'
                        process.terminate();changed=True
                except (FileNotFoundError,PermissionError):pass
            states=re.findall(r'DISPLAY_STATE ([^\r\n]+)',text)
            if states and report.get('display')!=states[-1]:
                report['display']=states[-1];changed=True
            physical=re.findall(r'Physical Device (0x[0-9a-fA-F]+) \[([0-9]+)\]: "([^"\n]+)"',text)
            selected=re.findall(r'Selected physical device (0x[0-9a-fA-F]+)',text)
            if selected:
                actual_device=next(({'index':int(i),'name':name} for ptr,i,name in physical if ptr==selected[-1]),None)
                if actual_device and report.get('actualDevice')!=actual_device:
                    report['actualDevice']=actual_device;changed=True
            api = observed_api(text)
            if api and api != renderer:
                report['backendError']='Requested '+renderer+' but game initialized '+api+'; refusing implicit API fallback'
                process.terminate()
            if api and report['actual'] != api:
                report['actual'] = api
                print('IWE_GRAPHICS_ACTUAL ' + api, flush=True)
                changed = True
            for stage, marker in checkpoints:
                if marker in text and stage not in report['stages']:
                    report['stages'].append(stage)
                    print('IWE_GRAPHICS_STAGE ' + stage, flush=True)
                    changed = True
            if changed:
                save()
            if not warned and time.monotonic() - started > 90 and 'ui' not in report['stages']:
                print('IWE_GRAPHICS_STARTUP_INCOMPLETE: UI readiness not observed; process alive is not rendering proof. See ' + str(log), flush=True)
                warned = True
        except FileNotFoundError:
            pass
        time.sleep(1)
    report['exitCode'] = process.returncode
    save()
    print('IWE_GRAPHICS_EXIT ' + str(process.returncode) + ' visualValidation=false', flush=True)
    return process.returncode if process.returncode >= 0 else 128 - process.returncode


def launch_server(root):
    root=Path(root).resolve()
    if not (root/'.iwe-test-environment').is_file():raise ValueError('Marked prepared server required')
    runtime=root/'runtime';env=isolate_test_components(root,os.environ)
    env.update(IWE_TEST_ROOT=str(root),XDG_CONFIG_HOME=str(root/'home/.config'),XDG_DATA_HOME=str(root/'home/.local/share'),LD_LIBRARY_PATH=str(runtime))
    log=root/'logs'/('manual-server-'+time.strftime('%Y%m%d-%H%M%S')+'-'+str(time.time_ns()%1000000000)+'.log')
    args=[str(runtime/'7DaysToDieServer.x86_64'),'-quit','-batchmode','-nographics','-dedicated','-configfile='+str(runtime/'serverconfig.xml'),'-logfile',str(log),'-UserDataFolder='+str(root/'userdata')]
    print('IWE_SERVER_LAUNCH log='+str(log),flush=True);process=subprocess.Popen(args,cwd=runtime,env=env)
    def forward(signum,frame):
        if process.poll() is None:process.send_signal(signum)
    signal.signal(signal.SIGINT,forward);signal.signal(signal.SIGTERM,forward)
    return process.wait()


if __name__ == '__main__':
    try:
        if len(sys.argv)==3 and sys.argv[1]=='server':sys.exit(launch_server(sys.argv[2]))
        if len(sys.argv) != 4 or sys.argv[1] != 'launch':
            raise ValueError('Usage: client_graphics.py launch MARKED_ROOT opengl|vulkan')
        sys.exit(launch(sys.argv[2], sys.argv[3]))
    except (ValueError, OSError, subprocess.SubprocessError) as error:
        sys.exit(str(error))
