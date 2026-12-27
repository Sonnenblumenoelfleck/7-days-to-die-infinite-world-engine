#!/usr/bin/env python3
"""Controls only the exact isolated native64 test window; no global screenshots."""
import pathlib,subprocess,sys,time
repo=pathlib.Path(__file__).resolve().parents[1];root=repo/'artifacts/releases/client/20261118T213923Z-379a9d16/source/artifacts/integration/pp15-native-square-03-client';windows=[]
for proc in pathlib.Path('/proc').glob('[0-9]*'):
 try:
  args=(proc/'cmdline').read_bytes().split(b'\0')
  if not args or pathlib.Path(args[0].decode()).name!='7DaysToDie.x86_64' or ('-UserDataFolder='+str(root/'userdata')).encode() not in args:continue
  windows=[w for w in subprocess.check_output(['xdotool','search','--onlyvisible','--pid',proc.name],text=True).split() if '7 Days' in subprocess.check_output(['xdotool','getwindowname',w],text=True)]
 except (FileNotFoundError,PermissionError):pass
if len(windows)!=1:raise SystemExit('Exact marked test client window unavailable')
w=windows[0];action=sys.argv[1]
if action=='capture':
 name=sys.argv[2]
 if not name.replace('-','').replace('_','').isalnum():raise SystemExit('Safe evidence name required')
 subprocess.run(['import','-window',w,'-resize','1200x700',str(repo/'artifacts/analysis/pp15/native-distance-square-01'/(name+'.png'))],check=True,timeout=15)
elif action=='close':
 import ctypes as c
 x=c.CDLL('libX11.so.6');x.XOpenDisplay.restype=c.c_void_p;x.XOpenDisplay.argtypes=[c.c_char_p];d=x.XOpenDisplay(None)
 if not d:raise SystemExit('No X11 display; no client stopped')
 x.XInternAtom.restype=c.c_ulong;x.XInternAtom.argtypes=[c.c_void_p,c.c_char_p,c.c_int]
 class Data(c.Union):_fields_=[('b',c.c_char*20),('s',c.c_short*10),('l',c.c_long*5)]
 class Message(c.Structure):_fields_=[('type',c.c_int),('serial',c.c_ulong),('send_event',c.c_int),('display',c.c_void_p),('window',c.c_ulong),('message_type',c.c_ulong),('format',c.c_int),('data',Data)]
 class Event(c.Union):_fields_=[('message',Message),('pad',c.c_long*24)]
 event=Event();event.message.type=33;event.message.send_event=1;event.message.display=d;event.message.window=int(w);event.message.message_type=x.XInternAtom(d,b'WM_PROTOCOLS',0);event.message.format=32;event.message.data.l[0]=x.XInternAtom(d,b'WM_DELETE_WINDOW',0)
 x.XSendEvent.argtypes=[c.c_void_p,c.c_ulong,c.c_int,c.c_long,c.POINTER(Event)];x.XSendEvent(d,int(w),0,0,c.byref(event));x.XFlush.argtypes=[c.c_void_p];x.XFlush(d);x.XCloseDisplay.argtypes=[c.c_void_p];x.XCloseDisplay(d)
 print('Sent ordinary WM_DELETE_WINDOW to the exact test client')
elif action=='key':
 if sys.argv[2] not in ('Escape','Return','F1'):raise SystemExit('Reviewed UI key required')
 subprocess.run(['xdotool','windowactivate','--sync',w,'keydown',sys.argv[2]],check=True)
 try:time.sleep(.25)
 finally:subprocess.run(['xdotool','keyup',sys.argv[2]],check=True)
elif action=='click':
 x,z=map(float,sys.argv[2:4]);assert 0<=x<=1 and 0<=z<=1
 geometry=dict(line.split('=',1) for line in subprocess.check_output(['xdotool','getwindowgeometry','--shell',w],text=True).splitlines() if '=' in line)
 subprocess.run(['xdotool','windowactivate','--sync',w,'mousemove','--window',w,str(round(x*int(geometry['WIDTH']))),str(round(z*int(geometry['HEIGHT']))),'mousedown','1'],check=True)
 try:time.sleep(.25)
 finally:subprocess.run(['xdotool','mouseup','1'],check=True)
else:raise SystemExit('capture/key/click only')
