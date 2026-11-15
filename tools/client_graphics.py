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


def renderer_arguments(renderer, env):
    if renderer not in ('vulkan', 'opengl'):
        raise ValueError('Renderer must be opengl or vulkan')
    args = ['-force-vulkan' if renderer == 'vulkan' else '-force-glcore']
    presentation = env.get('IWE_CLIENT_PRESENTATION')
    if presentation is None:
        presentation = env.get('IWE_VULKAN_PRESENTATION', 'windowed') if renderer == 'vulkan' else 'native'
    if presentation not in ('windowed', 'native', 'fullscreen', 'borderless'):
        raise ValueError('Presentation must be windowed, native, fullscreen or borderless')
    if renderer == 'vulkan':
        args += ['-skipintro', '-screen-fullscreen', '0']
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
    if (root / 'userdata/IWE/DisplayTransition.pending').exists():
        print('IWE_DISPLAY_RECOVERY unfinished transition; using windowed', flush=True)
        return 'windowed'
    saved = root / 'userdata/IWE/DisplaySettings.json'
    if saved.is_file():
        try:
            value = json.loads(saved.read_text())
            if value.get('version') == 1 and value.get('mode') in ('fullscreen', 'windowed'):
                return value['mode']
        except (OSError, ValueError):
            print('IWE_DISPLAY_RECOVERY unreadable preferences; using windowed', flush=True)
    return 'windowed'


def observed_api(text):
    if 'Vulkan API version' in text:
        return 'vulkan'
    if re.search(r'Version:\s*[^\n]*OpenGL|Renderer:.*\n\s*Vendor:.*\n\s*Version:', text):
        return 'opengl'
    return None


def launch(root, renderer):
    root = Path(root).resolve()
    if not (root / '.iwe-test-environment').is_file():
        raise ValueError('Marked isolated client required')
    runtime = root / 'runtime'
    env = os.environ.copy()
    presentation = resolve_presentation(root, renderer, env)
    env['IWE_CLIENT_PRESENTATION'] = presentation
    if renderer == 'vulkan':
        env['IWE_DISPLAY_MODE'] = presentation
    if renderer == 'vulkan' and presentation in ('fullscreen', 'borderless'):
        try:
            saved = json.loads((root / 'userdata/IWE/DisplaySettings.json').read_text())
            if saved.get('mode') == 'fullscreen' and 640 <= int(saved['width']) <= 16384 and 480 <= int(saved['height']) <= 16384:
                env.update(IWE_DISPLAY_WIDTH=str(saved['width']), IWE_DISPLAY_HEIGHT=str(saved['height']), IWE_DISPLAY_NAME=str(saved.get('display', '')))
        except (OSError, ValueError, KeyError, TypeError):
            pass
    args = renderer_arguments(renderer, env)
    # Nanosecond suffix prevents repeated launches from overwriting diagnostic evidence.
    log = root / 'logs' / ('manual-client-' + time.strftime('%Y%m%d-%H%M%S') + '-' + str(time.time_ns() % 1000000000) + '.log')
    args = [str(runtime / '7DaysToDie.x86_64')] + args + ['-EACEnabled=false', '-logfile', str(log), '-UserDataFolder=' + str(root / 'userdata')]
    env.pop('IWE_TEST_SHUTDOWN_SECONDS', None)
    env.update(IWE_TEST_ROOT=str(root), XDG_CONFIG_HOME=str(root / 'home/.config'), XDG_DATA_HOME=str(root / 'home/.local/share'), LD_LIBRARY_PATH=str(runtime))
    report = {'presentationRequested': os.environ.get('IWE_CLIENT_PRESENTATION', os.environ.get('IWE_VULKAN_PRESENTATION', 'native')), 'presentationResolved': presentation, 'requested': renderer, 'actual': None, 'arguments': args, 'log': str(log), 'environment': {k: env[k] for k in ('DISPLAY', 'WAYLAND_DISPLAY', 'XDG_SESSION_TYPE', 'VK_DRIVER_FILES', 'VK_ICD_FILENAMES', 'DRI_PRIME', 'MESA_VK_DEVICE_SELECT', 'IWE_VULKAN_DEVICE_INDEX', 'IWE_VULKAN_PRESENTATION', 'IWE_DISPLAY_MODE', 'IWE_DISPLAY_MONITOR') if k in env}, 'stages': [], 'visualValidation': False}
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
    while process.poll() is None:
        try:
            # Logs grow rapidly in gameplay; stop rescanning once startup stages are known.
            if 'lod' not in report['stages']:
                with log.open(errors='replace') as stream:
                    text = stream.read(4 * 1024 * 1024)
                changed = False
                api = observed_api(text)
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
    except (ValueError, OSError) as error:
        sys.exit(str(error))
