#!/usr/bin/env python3
"""Development-only, bounded native WSI experiments. Never packaged as a mod.
Uses an explicitly marked diagnostic client and starts GDB as the game's parent.
No global settings, ptrace policy or original installation is modified.
"""
import argparse, atexit, datetime, hashlib, json, os, pathlib, re, signal, subprocess, sys, time


def client_processes():
    result=[]
    for entry in pathlib.Path('/proc').iterdir():
        if not entry.name.isdigit():continue
        try:args=(entry/'cmdline').read_bytes().decode(errors='replace').rstrip('\0').split('\0')
        except (OSError,PermissionError):continue
        if args and pathlib.Path(args[0]).name=='7DaysToDie.x86_64':
            result.append((int(entry.name),args))
    return result


def feature_mode(profile):
    supported=('cities-native-pois-preview-v4','cities-native-pois-preview-v5','cities-native-pois-preview-v6')
    if any('\nfeatures='+v+'\n' in profile for v in supported):return '1'
    if '\nfeatures=' in profile:raise ValueError('Unsupported world feature profile; use the matching full launcher')
    return '0'


def component_environment(component):
    if component not in ('vanilla','iwe-no-lod','iwe'):raise ValueError('Unknown component')
    return {'IWE_LOD_DEBUG_OVERRIDES':'1' if component=='iwe-no-lod' else '0',
            'IWE_PROCEDURAL_LOD':'0' if component=='iwe-no-lod' else '1'}


def server_port(server):
    import xml.etree.ElementTree as E
    values={e.attrib['name']:e.attrib['value'] for e in E.parse(server/'runtime/serverconfig.xml').getroot().iter('property')}
    port=int(values['ServerPort'])
    if not 1024<=port<=65535:raise ValueError('Invalid isolated server port')
    return port


def require_server_connection(server):
    import socket
    port=server_port(server)
    with socket.create_connection(('127.0.0.1',port),timeout=2):pass
    return port


def protect_player(server):
    import socket,xml.etree.ElementTree as E
    config={e.attrib['name']:e.attrib['value'] for e in E.parse(server/'runtime/serverconfig.xml').getroot().iter('property')}
    def drain(s):
        while True:
            try:
                if not s.recv(65536):break
            except socket.timeout:break
    with socket.create_connection(('127.0.0.1',int(config['TelnetPort'])),timeout=3) as s:
        s.settimeout(.25);drain(s);s.sendall((config['TelnetPassword']+'\n').encode());drain(s)
        s.sendall(b'buffplayer Lord_Thomas god\n');drain(s)


def prepare_live_client(root,env):
    # Native staging is offline. Reuse the normal launcher's platform preflight.
    subprocess.run(['bash',str(pathlib.Path(__file__).with_name('run-coherent-test.sh').resolve()),'client',str(root),'prepare-live'],env=env,check=True)


def selected_world_arguments(root,world_id,renderer,selection_file):
    selected=json.loads(pathlib.Path(selection_file).read_text())
    if selected.get('id')!=world_id or pathlib.Path(selected['clientRoot']).resolve()!=root.resolve():raise ValueError('Selected world does not match the explicit isolated client')
    return ['bash',str(pathlib.Path(__file__).with_name('run-selected-world.sh').resolve()),'client',renderer]


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('root', type=pathlib.Path)
    p.add_argument('label')
    p.add_argument('--release-test-prefix')
    p.add_argument('--release-archive',type=pathlib.Path)
    p.add_argument('--public-launcher',type=pathlib.Path)
    p.add_argument('--public-world-profile',type=pathlib.Path)
    p.add_argument('--regular-launcher',action='store_true')
    p.add_argument('--selected-world-id')
    p.add_argument('--renderer',choices=['vulkan','opengl'],default='vulkan')
    p.add_argument('--frame-sample')
    p.add_argument('--component', choices=['vanilla', 'iwe-no-lod', 'iwe'], default='vanilla')
    p.add_argument('--presentation', choices=['windowed','native-fullscreen','staged-fullscreen','preferences'], default='windowed')
    p.add_argument('--size', default='1280x720')
    p.add_argument('--seconds', type=int, default=90)
    p.add_argument('--heartbeat-stall-seconds',type=int,default=25,choices=(25,60,120),help='Bounded diagnostic allowance for long initial native chunk loads; never a runtime change')
    p.add_argument('--gameplay-seconds',type=int)
    p.add_argument('--transition', choices=['none','fullscreen','roundtrip','wm-roundtrip','cycle'], default='none')
    p.add_argument('--resume-preferences', action='store_true')
    p.add_argument('--graphics-jobs',choices=['default','off','legacy'],default='default')
    p.add_argument('--gfx-thread',choices=['default','direct'],default='default')
    p.add_argument('--trace-vulkan',action='store_true')
    p.add_argument('--map-vulkan-addresses',action='store_true')
    p.add_argument('--onscreen-swapchain',action='store_true')
    p.add_argument('--submit-thread',action='store_true')
    p.add_argument('--autojoin',action='store_true')
    p.add_argument('--wait-for-server',action='store_true',help='Explicit isolated UI test: stay at initialized menu until native server readiness')
    p.add_argument('--surface-audit',action='store_true',help='Enable separately installed PP14 read-only surface test component')
    p.add_argument('--split-transition',action='store_true')
    p.add_argument('--defer-resolution-callback',action='store_true')
    p.add_argument('--quiesce-occlusion',action='store_true')
    p.add_argument('--drain-occlusion',action='store_true')
    p.add_argument('--native-screen-api',action='store_true')
    p.add_argument('--composited-window',action='store_true')
    p.add_argument('--window-geometry',action='store_true')
    p.add_argument('--monitor',type=int)
    p.add_argument('--server-root',type=pathlib.Path)
    p.add_argument('--present-mode',choices=['default','fifo','mailbox','immediate'],default='default')
    p.add_argument('--validation-layer',type=pathlib.Path)
    p.add_argument('--validation-sync',action='store_true')
    p.add_argument('--native-fault-stack', action='store_true')
    p.add_argument('--stop-supervisor',action='store_true',help='Request controlled stop of this exact diagnostic case')
    p.add_argument('--recover-orphan',action='store_true',help='Interrupt only an orphan debugger for this exact diagnostic case')
    p.add_argument('--no-gdb', action='store_true')
    p.add_argument('--auth',type=pathlib.Path)
    p.add_argument('--icd',type=pathlib.Path)
    p.add_argument('--sdl-backend',choices=['default','x11','wayland'],default='default')
    p.add_argument('--x11-min-images',type=int,choices=[2,3,4])
    a=p.parse_args();root=a.root.resolve()
    if a.gameplay_seconds is not None and not 15<=a.gameplay_seconds<=600:p.error('Bounded gameplay measurement requires15..600 seconds')
    if (a.public_launcher or a.regular_launcher or a.release_test_prefix or a.selected_world_id) and (not a.no_gdb or a.presentation!='preferences'):p.error('Regular/public launcher test requires no-gdb and preferences mode; no screen overrides')
    if a.public_launcher and (a.public_world_profile is None or not a.public_world_profile.is_file()):p.error('Matching public world profile required')
    if a.frame_sample and not re.fullmatch(r'[A-Za-z0-9_-]{1,64}',a.frame_sample):p.error('Safe frame sample label required')
    if a.sdl_backend=='wayland' and a.x11_min_images is not None:p.error('X11 image-count diagnostic does not apply to native Wayland')
    if a.validation_sync and a.validation_layer is None:p.error('Synchronization validation requires an explicit private layer')
    if a.native_fault_stack and a.no_gdb:p.error('Native fault capture requires parent GDB')
    if not re.fullmatch(r'[A-Za-z0-9_-]+',a.label) or not 45<=a.seconds<=900:
        p.error('Unique safe label and duration 45..900 seconds required')
    if not all((root/n).is_file() for n in ['.iwe-test-environment','.iwe-benchmark-environment','.iwe-advanced-profile']):
        p.error('Explicit marked isolated diagnostic root required')
    managed_test=bool(a.selected_world_id and re.fullmatch(r'[a-f0-9]{32}',a.selected_world_id) and root.name=='managed-'+a.selected_world_id+'-client' and (root/'.iwe-dashboard-native-test').is_file() and (root/'.iwe-dashboard-native-test').read_text().strip()==a.selected_world_id)
    if not managed_test and 'pp13-vulkan-diagnosis-' not in root.name and not re.fullmatch(r'pp14-native-[A-Za-z0-9_-]+-client',root.name) and not (a.release_test_prefix and re.fullmatch(r'pp13-amdvlk-[A-Za-z0-9_-]+',a.release_test_prefix) and root.name==a.release_test_prefix+'-client'):
        p.error('Use a dedicated pp13-vulkan-diagnosis-* root; never a gameplay root')
    if not re.fullmatch(r'\d{3,5}x\d{3,5}',a.size):p.error('WIDTHxHEIGHT required')
    width,height=map(int,a.size.split('x'))
    if not 640<=width<=7680 or not 480<=height<=4320:p.error('Unsafe dimensions')
    try:features=feature_mode((root/'.iwe-advanced-profile').read_text())
    except ValueError as error:p.error(str(error))
    if a.stop_supervisor:
        targets=[]
        for entry in pathlib.Path('/proc').iterdir():
            if not entry.name.isdigit() or int(entry.name)==os.getpid():continue
            try:args=(entry/'cmdline').read_bytes().decode(errors='replace').rstrip('\0').split('\0')
            except OSError:continue
            if len(args)<4 or pathlib.Path(args[0]).name not in ('python','python3') or pathlib.Path(args[1]).name!='diagnose-vulkan-fullscreen.py':continue
            if pathlib.Path(args[2]).resolve()==root and args[3]==a.label and '--stop-supervisor' not in args and '--recover-orphan' not in args:targets.append(int(entry.name))
        for pid in targets:os.kill(pid,signal.SIGTERM)
        print(json.dumps({'stopRequestedForSupervisors':targets,'case':a.label}));return
    if a.recover_orphan:
        log=str(root/'logs'/a.label/'Player.log')
        targets=[]
        for entry in pathlib.Path('/proc').iterdir():
            if not entry.name.isdigit():continue
            try:
                args=(entry/'cmdline').read_bytes().decode(errors='replace').rstrip('\0').split('\0')
                status=(entry/'status').read_text()
            except OSError:continue
            if not args or pathlib.Path(args[0]).name!='gdb' or log not in args:continue
            parent=int(re.search(r'^PPid:\s+(\d+)',status,re.M).group(1))
            try:parent_args=pathlib.Path('/proc',str(parent),'cmdline').read_bytes()
            except OSError:parent_args=b''
            if b'diagnose-vulkan-fullscreen.py' in parent_args:p.error('Diagnostic supervisor still active; refuse recovery')
            targets.append(int(entry.name))
        for pid in targets:os.kill(pid,signal.SIGINT)
        print(json.dumps({'recoveryInterruptedOrphanDebuggers':targets,'case':a.label}))
        return
    if a.autojoin:
        if a.server_root is None or not (a.server_root/'.iwe-test-environment').is_file():p.error('Marked server required before client startup')
        try:require_server_connection(a.server_root)
        except (OSError,ValueError) as error:
            if not a.wait_for_server:p.error('Isolated server unavailable before client startup: '+str(error))
    if client_processes():p.error('A client is already running; do not overlap comparisons')
    out=root/'logs'/a.label
    out.mkdir(exist_ok=False)
    mods=root/'runtime/Mods';disabled=root/'disabled-mods'
    for name in ('InfiniteWorldEngine','ZZ_InfiniteWorldTerrain','ZZZ_Preview5AutoJoin'):
        source=disabled/name if a.component!='vanilla' else mods/name
        dest=mods/name if a.component!='vanilla' else disabled/name
        if source.exists():source.rename(dest)
    prefs=root/'home/.config/unity3d/unknown/unknown/prefs'
    display=root/'userdata/IWE/DisplaySettings.json'
    if not a.resume_preferences:
        import shutil
        for target,name in ((prefs,'prefs'),(display,'DisplaySettings.json')):
            saved=root/'baseline-preferences'/name
            if saved.exists():shutil.copy2(saved,target)
    # Preserve stale command evidence, rather than allowing a previous quit/request
    # to silently control a new experiment.
    for name in ('fullscreen-request','fullscreen-capture','fullscreen-quit','fullscreen-heartbeat.txt','fps-start','fps-stop','test-server-ready'):
        old=root/'logs'/name
        if old.exists():old.rename(out/('previous-'+name))
    if a.autojoin:
        if a.component=='vanilla' or a.server_root is None or not (a.server_root/'.iwe-test-environment').is_file():p.error('Autospawn requires an explicitly marked matching IWE server for God-buff protection')
        for marker in ('.iwe-world','.iwe-advanced-profile','.iwe-coherent-profile'):
            if (a.server_root/marker).read_bytes()!=(root/marker).read_bytes():p.error('Server/client world profile mismatch before test startup')
        client_build=json.loads((mods/'InfiniteWorldEngine/IWE.Package.json').read_text())['modBuild']
        server_build=json.loads((a.server_root/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text())['modBuild']
        if client_build!=server_build:p.error('Server/client build mismatch before test startup')
    boot=root/'runtime/7DaysToDie_Data/boot.config'
    if root not in boot.parent.resolve().parents:p.error('Boot config parent must be privately staged')
    original_boot=pathlib.Path((root/'.iwe-test-environment').read_text().splitlines()[0])/'7DaysToDie_Data/boot.config'
    original_boot_hash=hashlib.sha256(original_boot.read_bytes()).hexdigest()
    old_link=os.readlink(boot) if boot.is_symlink() else None
    old_bytes=boot.read_bytes()
    boot_text=original_boot.read_text()
    if a.graphics_jobs!='default':
        boot_text=re.sub(r'^gfx-enable-native-gfx-jobs=.*$', 'gfx-enable-native-gfx-jobs=0', boot_text,flags=re.M)
        boot_text=re.sub(r'^gfx-enable-gfx-jobs=.*$', 'gfx-enable-gfx-jobs='+('0' if a.graphics_jobs=='off' else '1'), boot_text,flags=re.M)
    boot_temp=boot.with_name('boot.config.diagnostic-'+a.label)
    with boot_temp.open('x') as f:f.write(boot_text)
    boot_temp.replace(boot) # Replace the PRIVATE symlink, never write its Steam target.
    def restore_boot():
        temp=boot.with_name('boot.config.restore-'+a.label)
        if old_link is not None:temp.symlink_to(old_link)
        else:temp.write_bytes(old_bytes)
        temp.replace(boot)
    atexit.register(restore_boot)
    env=os.environ.copy()
    for option,key in ((a.auth,'XAUTHORITY'),(a.icd,'VK_ICD_FILENAMES')):
        if option is not None:
            if not option.is_file():p.error('Missing '+key+' file')
            env[key]=str(option.resolve())
    for key in ('IWE_PP5_AUTOJOIN','IWE_PP12_BENCH','IWE_DISPLAY_WIDTH','IWE_DISPLAY_HEIGHT','IWE_DISPLAY_NAME'):
        env.pop(key,None)
    env.update(IWE_TEST_ROOT=str(root),IWE_FULLSCREEN_PROBE='1',
               IWE_NATIVE_TERRAIN='coherent-v2',IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',
               IWE_WORLD_FEATURES=features,IWE_PROCEDURAL_LOD='1',
               IWE_WORLD_CLIENT=str(root),
               XDG_CONFIG_HOME=str(root/'home/.config'),XDG_DATA_HOME=str(root/'home/.local/share'),
               LD_LIBRARY_PATH=str(root/'runtime'))
    env.update(component_environment(a.component))
    if a.x11_min_images is not None:env['vk_x11_override_min_image_count']=str(a.x11_min_images)
    if a.sdl_backend!='default':env['SDL_VIDEODRIVER']=a.sdl_backend
    if a.sdl_backend=='wayland':env.pop('DISPLAY',None)
    if a.validation_layer is not None:
        layer=a.validation_layer.resolve()
        if not (layer/'VkLayer_khronos_validation.json').is_file():p.error('Private validation manifest required')
        env.update(VK_LAYER_PATH=str(layer),VK_INSTANCE_LAYERS='VK_LAYER_KHRONOS_validation',VK_LAYER_SETTINGS_PATH=str(out),VK_LOADER_DEBUG='error,warn,layer')
        text='khronos_validation.debug_action = VK_DBG_LAYER_ACTION_LOG_MSG\nkhronos_validation.report_flags = error,warn\nkhronos_validation.log_filename = '+str(out/'validation.log')+'\n'
        if a.validation_sync:text+='khronos_validation.enables = VK_VALIDATION_FEATURE_ENABLE_SYNCHRONIZATION_VALIDATION_EXT\n'
        (out/'vk_layer_settings.txt').write_text(text)
    if a.submit_thread:env['MESA_VK_ENABLE_SUBMIT_THREAD']='1'
    if a.present_mode!='default':env['MESA_VK_WSI_PRESENT_MODE']=a.present_mode
    if a.composited_window:env['IWE_FULLSCREEN_COMPOSITED_TEST']='1'
    if a.drain_occlusion:env['IWE_FULLSCREEN_DRAIN_TEST']='1'
    if a.native_screen_api:env['IWE_FULLSCREEN_NATIVE_SCREEN_TEST']='1'
    if a.quiesce_occlusion:env['IWE_FULLSCREEN_QUIESCE_TEST']='1'
    if a.defer_resolution_callback:env['IWE_FULLSCREEN_DEFER_CALLBACK_TEST']='1'
    if a.split_transition:env['IWE_FULLSCREEN_SPLIT_TEST']='1'
    env.update(IWE_ISOLATED_TEST_COMPONENTS='1',IWE_AUTOMATION_ROOT=str(root),IWE_TEST_COMPONENTS='ZZZ_FullscreenDiagnostics'+(',ZZZ_Preview5AutoJoin' if a.autojoin else '')+(',ZZZ_Preview14SurfaceAudit' if a.surface_audit else ''),IWE_FULLSCREEN_PROBE='1')
    if a.autojoin:env.update(IWE_PP5_AUTOJOIN='1',IWE_PP5_INTERACTIVE='1',IWE_TEST_CONNECT_PORT=str(server_port(a.server_root)))
    if a.wait_for_server:
        if not a.autojoin:p.error('--wait-for-server requires explicit --autojoin')
        env['IWE_TEST_WAIT_SERVER_READY']='1'
    if a.server_root is not None:env['IWE_WORLD_SERVER']=str(a.server_root.resolve())
    env['IWE_DISPLAY_MODE']='fullscreen' if a.presentation=='staged-fullscreen' else 'windowed' if a.presentation=='windowed' else 'native'
    args=[str(root/'runtime/7DaysToDie.x86_64'),'-force-vulkan' if a.renderer=='vulkan' else '-force-glcore','-skipintro','-skipnewsscreen=true',
          '-EACEnabled=false','-UserDataFolder='+str(root/'userdata'),'-logfile',str(out/'Player.log')]
    if a.presentation!='preferences':args+=['-screen-fullscreen','1' if a.presentation=='native-fullscreen' else '0','-screen-width',str(width),'-screen-height',str(height)]
    if a.presentation=='native-fullscreen':args+=['-window-mode','borderless']
    if a.gfx_thread=='direct':args+=['-force-gfx-direct']
    if a.monitor is not None:
        if not 1<=a.monitor<=99:p.error('Monitor index must be 1..99')
        args+=['-monitor',str(a.monitor)]
    if a.onscreen_swapchain:args+=['-force-vulkan-onscreen-swapchain']
    if a.release_test_prefix:
        if a.release_archive is None or not a.release_archive.is_file():p.error('Pinned release archive required for fixed-pair launcher test')
        env['IWE_RELEASE_ZIP']=str(a.release_archive.resolve())
        args=['bash',str(pathlib.Path(__file__).with_name('run-client-release-test.sh').resolve()),'client',a.release_test_prefix,a.renderer]
    elif a.public_launcher:
        args=[sys.executable,str(a.public_launcher.resolve()),'--game',(root/'.iwe-test-environment').read_text().splitlines()[0],'--world-profile',str(a.public_world_profile.resolve()),'--root',str(root),'--renderer',a.renderer]
    elif a.selected_world_id:
        sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[1]/'InfiniteWorld.Admin.Server'))
        from core import config_load
        repo=pathlib.Path(__file__).resolve().parents[1];cfg=config_load(repo/'config/dashboard.json');state=pathlib.Path(cfg.get('WorldStateDirectory',repo/'artifacts/dashboard/worlds'))
        if not state.is_absolute():state=repo/state
        args=selected_world_arguments(root,a.selected_world_id,a.renderer,state/'selected.json')
    elif a.regular_launcher:
        # Staging is offline by default. Match the real live launcher's native
        # platform bootstrap before connecting; never waive platform identity.
        prepare_live_client(root,env)
        args=[sys.executable,str(pathlib.Path(__file__).with_name('client_graphics.py').resolve()),'launch',str(root),a.renderer]
    report={'label':a.label,'component':a.component,'graphicsJobs':a.graphics_jobs,'originalBootHash':original_boot_hash,'testBootHash':hashlib.sha256(boot.read_bytes()).hexdigest(),'worldFeatures':features,'presentation':a.presentation,'heartbeatStallSeconds':a.heartbeat_stall_seconds,'arguments':args,
            'baselinePrefsSha256':hashlib.sha256(prefs.read_bytes()).hexdigest() if prefs.exists() else None,
            'debugger':not a.no_gdb,'gfxThread':a.gfx_thread,'transition':a.transition,'events':[],'visualValidation':False,
            'validationRequested':a.validation_layer is not None,'syncValidationRequested':a.validation_sync,
            'environment':{k:env[k] for k in ('vk_x11_override_min_image_count','SDL_VIDEODRIVER','VK_LAYER_PATH','VK_INSTANCE_LAYERS','VK_LAYER_SETTINGS_PATH','DISPLAY','WAYLAND_DISPLAY','XDG_SESSION_TYPE','VK_ICD_FILENAMES','DRI_PRIME','MESA_VK_DEVICE_SELECT','MESA_VK_WSI_PRESENT_MODE','MESA_VK_ENABLE_SUBMIT_THREAD') if k in env}}
    if not a.no_gdb:
        trace=['-ex','source '+str(pathlib.Path(__file__).with_name('vulkan-wait-trace.gdb.py').resolve())] if a.trace_vulkan else []
        if a.map_vulkan_addresses:trace+=['-ex','source '+str(pathlib.Path(__file__).with_name('vulkan-renderpass-addresses.gdb.py').resolve())]
        if a.native_fault_stack:trace+=['-ex','handle SIGSEGV stop print pass','-ex','source '+str(pathlib.Path(__file__).with_name('vulkan-native-fault.gdb.py').resolve())]
        args=['gdb','-q','-batch','-ex','set pagination off','-ex','set confirm off',
              '-ex','set print thread-events off','-ex','handle SIGPWR nostop noprint pass',
              '-ex','handle SIGXCPU nostop noprint pass','-ex','handle SIGSEGV nostop noprint pass']+trace+['-ex','iwe-native-run' if a.native_fault_stack else 'run',
              '-ex','thread apply all bt 32','-ex','info sharedlibrary','-ex','kill','--args']+args
    starting_shots=set((root/'logs').glob('screen*.png'))
    report['utcStart']=datetime.datetime.now(datetime.timezone.utc).isoformat()
    try:
        xr=subprocess.run(['xrandr','--listmonitors'],env=env,capture_output=True,text=True,timeout=3)
        (out/'xrandr-monitors.txt').write_text(xr.stdout+xr.stderr)
    except (OSError,subprocess.TimeoutExpired):pass
    stop_requested=False
    def request_stop(signum,frame):
        nonlocal stop_requested
        stop_requested=True
    signal.signal(signal.SIGTERM,request_stop)
    signal.signal(signal.SIGINT,request_stop)
    quit_deadline=a.seconds
    started=time.monotonic();last_heartbeat=None;last_change=started;interrupted=False;quit_at=None;sent=set();transition_at=None if a.autojoin else 40
    def event(kind,**values):report['events'].append(dict(seconds=round(time.monotonic()-started,3),kind=kind,**values))
    with (out/'native-debugger.log').open('w') as log:
        process=subprocess.Popen(args,cwd=root/'runtime',env=env,stdout=log,stderr=subprocess.STDOUT,start_new_session=True)
        while process.poll() is None:
            elapsed=time.monotonic()-started
            if a.wait_for_server and not (root/'logs/test-server-ready').exists():
                logs=list(a.server_root.glob('logs/manual-server-*.log'))
                if logs:
                    latest=max(logs,key=lambda v:v.stat().st_mtime)
                    with latest.open(errors='replace') as source_log:server_text=source_log.read(8*1024*1024)
                    if 'SESSION_READY' in server_text and 'WORLD_END' not in server_text:
                        try:
                            require_server_connection(a.server_root)
                            (root/'logs/test-server-ready').write_text(str(latest)+'\n')
                            event('native-server-ready-gate-opened')
                        except (OSError,ValueError):pass
            hb=root/'logs/fullscreen-heartbeat.txt'
            if hb.exists():
                text=hb.read_text(errors='replace')
                if text!=last_heartbeat:
                    last_heartbeat=text;last_change=time.monotonic()
                    if a.autojoin and transition_at is None and 'playerReady=True' in text and 'godBuff=True' in text:
                        transition_at=elapsed+15
                        if a.gameplay_seconds is not None:quit_deadline=min(a.seconds,elapsed+a.gameplay_seconds)
                        event('native-player-render-ready',transitionEarliest=transition_at,quitDeadline=quit_deadline)
                    if a.autojoin and 'playerReady=True' in text and 'godBuff=False' in text:
                        try:protect_player(a.server_root);event('authorized-native-god-buff-requested')
                        except OSError as error:event('server-unreachable',error=type(error).__name__);stop_requested=True
                    with (out/'heartbeat-history.txt').open('a') as f:f.write(text)
            if elapsed>30 and 'capture' not in sent:
                (root/'logs/fullscreen-capture').write_text(a.label);sent.add('capture');event('capture-requested')
            if a.transition not in ('none','cycle') and transition_at is not None and elapsed>transition_at and 'fullscreen' not in sent:
                if a.transition=='wm-roundtrip':
                    import importlib.util
                    spec=importlib.util.spec_from_file_location('ewmh',pathlib.Path(__file__).with_name('x11-diagnostic-fullscreen.py'));ewmh=importlib.util.module_from_spec(spec);spec.loader.exec_module(ewmh)
                    pid=next(pid for pid,args in client_processes() if '-UserDataFolder='+str(root/'userdata') in args)
                    event('ewmh-fullscreen-requested',**ewmh.request(pid,True,a.auth))
                else:(root/'logs/fullscreen-request').write_text('3840,2160,1');event('fullscreen-requested')
                sent.add('fullscreen')
            if a.transition=='cycle' and transition_at is not None:
                for index,request in enumerate(('2560,1440,3','3840,2160,1','2560,1440,3','3840,2160,1','2560,1440,3')):
                    key='mode-cycle-'+str(index)
                    if elapsed>transition_at+index*20 and key not in sent:
                        (root/'logs/fullscreen-request').write_text(request);sent.add(key);event('mode-cycle-requested',index=index,request=request)
                    if elapsed>transition_at+index*20+8 and key+'-capture' not in sent:
                        (root/'logs/fullscreen-capture').write_text(key);sent.add(key+'-capture');event('mode-cycle-capture',index=index)
            if a.transition in ('roundtrip','wm-roundtrip') and transition_at is not None and elapsed>transition_at+30 and 'windowed' not in sent:
                if a.transition=='wm-roundtrip':event('ewmh-windowed-requested',**ewmh.request(pid,False,a.auth))
                else:(root/'logs/fullscreen-request').write_text('1280,720,3');event('windowed-requested')
                sent.add('windowed')
            if a.transition not in ('none','cycle') and transition_at is not None and elapsed>transition_at+15 and 'fullscreen-capture' not in sent:
                (root/'logs/fullscreen-capture').write_text('fullscreen-stage');sent.add('fullscreen-capture');event('fullscreen-capture-requested')
            if a.autojoin and transition_at is not None and elapsed>transition_at-3 and 'gameplay-capture' not in sent:
                (root/'logs/fullscreen-capture').write_text('settled-gameplay');sent.add('gameplay-capture');event('gameplay-capture-requested')
            if a.window_geometry and transition_at is not None and elapsed>transition_at-1 and elapsed<transition_at+6:
                try:
                    import importlib.util
                    spec=importlib.util.spec_from_file_location('geometry',pathlib.Path(__file__).with_name('x11-diagnostic-fullscreen.py'));geometry=importlib.util.module_from_spec(spec);spec.loader.exec_module(geometry)
                    active=next(pid for pid,args in client_processes() if '-UserDataFolder='+str(root/'userdata') in args)
                    event('x11-window-geometry',**geometry.request(active,None,a.auth))
                except (StopIteration,FileNotFoundError,RuntimeError):pass
            if a.frame_sample and transition_at is not None and elapsed>transition_at and 'fps-start' not in sent:
                (root/'logs/fps-start').write_text(a.frame_sample);sent.add('fps-start');event('frame-sample-requested',label=a.frame_sample)
            if a.frame_sample and 'fps-start' in sent and elapsed>quit_deadline-4 and 'fps-stop' not in sent:
                (root/'logs/fps-stop').write_text(a.frame_sample);sent.add('fps-stop');event('frame-sample-stop-requested')
            stale=last_heartbeat is not None and time.monotonic()-last_change>a.heartbeat_stall_seconds and quit_at is None
            if not interrupted and (stale or elapsed>a.seconds+30 or stop_requested):
                event('watchdog-interrupt',reason='supervisor-stop-requested' if stop_requested else 'heartbeat-stale' if stale else 'hard-deadline')
                if a.no_gdb:
                    process.terminate()
                else:process.send_signal(signal.SIGINT)
                interrupted=True;interrupt_at=time.monotonic()
            if elapsed>quit_deadline and quit_at is None and not interrupted:
                (root/'logs/fullscreen-quit').write_text('bounded-test-complete');quit_at=time.monotonic();event('graceful-quit-requested')
            if interrupted and time.monotonic()-interrupt_at>15:
                event('watchdog-hard-cleanup');process.kill();break
            time.sleep(.5)
        try:report['exitCode']=process.wait(timeout=3)
        except subprocess.TimeoutExpired:process.kill();report['exitCode']=process.wait()
    # GDB can die without reaping an inferior: only this diagnostic root qualifies.
    for pid,args in client_processes():
        if '-UserDataFolder='+str(root/'userdata') in args:
            os.kill(pid,signal.SIGKILL);event('orphan-test-inferior-cleaned',pid=pid)
    debug=(out/'native-debugger.log').read_text(errors='replace')
    if a.no_gdb:
        report['nativeExitCode']=report['exitCode']
    else:
        report['debuggerExitCode']=report['exitCode']
    report['inferiorOutcome']='normal-exit' if re.search(r'Inferior .*exited normally',debug) else 'debugger-killed' if re.search(r'Inferior .*killed',debug) else 'unknown'
    fault=re.search(r'IWE_NATIVE_FAULT pc=(\S+) module=([^\n]+)',debug)
    if fault:
        report['inferiorOutcome']='native-fault-captured'
        report['nativeFault']={'pc':fault.group(1),'module':fault.group(2)}
    report['threadBacktracesCaptured']=len(re.findall(r'^Thread \d+ ',debug,re.M))
    report['lodRenderingRequested']=a.component=='iwe'
    import shutil
    for target,name in ((prefs,'final-prefs.xml'),(display,'final-DisplaySettings.json')):
        if target.exists():shutil.copy2(target,out/name)
    report['wallSeconds']=round(time.monotonic()-started,3)
    for shot in set((root/'logs').glob('screen*.png'))-starting_shots:
        shutil.copy2(shot,out/shot.name)
    report['autojoinExpected']=a.autojoin
    report['gameplayObserved']=any(e['kind']=='native-player-render-ready' for e in report['events'])
    if a.autojoin and not report['gameplayObserved']:
        player_log=(out/'Player.log').read_text(errors='replace') if (out/'Player.log').exists() else ''
        if 'Could not retrieve server information' in player_log:report['inferiorOutcome']='connection-failed-before-gameplay'
    if a.frame_sample and (root/'logs'/(a.frame_sample+'.frames.json')).is_file():
        shutil.copy2(root/'logs'/(a.frame_sample+'.frames.json'),out/(a.frame_sample+'.frames.json'))
    report['lastHeartbeat']=last_heartbeat
    report['finalPrefsSha256']=hashlib.sha256(prefs.read_bytes()).hexdigest() if prefs.exists() else None
    (out/'result.json').write_text(json.dumps(report,indent=2)+'\n')
    print(json.dumps({'result':str(out/'result.json'),'exit':report['exitCode'],'wallSeconds':report['wallSeconds'],'events':report['events']}))

if __name__=='__main__':main()
