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
    env = os.environ.copy()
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


if __name__ == '__main__':
    try:
        if len(sys.argv) != 4 or sys.argv[1] != 'launch':
            raise ValueError('Usage: client_graphics.py launch MARKED_ROOT opengl|vulkan')
        sys.exit(launch(sys.argv[2], sys.argv[3]))
    except (ValueError, OSError, subprocess.SubprocessError) as error:
        sys.exit(str(error))
