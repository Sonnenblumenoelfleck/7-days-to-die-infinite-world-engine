#!/usr/bin/env python3
"""Test-only EWMH fullscreen request restricted to a diagnostic game's PID."""
import ctypes as C
import os
from pathlib import Path


def request(pid, enable, auth=None):
    args=Path(f'/proc/{pid}/cmdline').read_bytes().split(b'\0')
    if not args or Path(os.fsdecode(args[0])).name!='7DaysToDie.x86_64' or not any(b'/pp13-vulkan-diagnosis-' in a and a.startswith(b'-UserDataFolder=') for a in args):
        raise ValueError('Only an isolated diagnostic game window is eligible')
    if auth:os.environ['XAUTHORITY']=str(auth)
    x=C.CDLL('libX11.so.6');ptr=C.c_void_p;ulong=C.c_ulong
    x.XOpenDisplay.restype=ptr;x.XOpenDisplay.argtypes=[C.c_char_p]
    x.XDefaultRootWindow.restype=ulong;x.XDefaultRootWindow.argtypes=[ptr]
    x.XInternAtom.restype=ulong;x.XInternAtom.argtypes=[ptr,C.c_char_p,C.c_int]
    x.XGetWindowProperty.argtypes=[ptr,ulong,ulong,C.c_long,C.c_long,C.c_int,ulong,C.POINTER(ulong),C.POINTER(C.c_int),C.POINTER(ulong),C.POINTER(ulong),C.POINTER(ptr)]
    x.XFree.argtypes=[ptr];x.XFlush.argtypes=[ptr];x.XCloseDisplay.argtypes=[ptr]
    x.XSendEvent.argtypes=[ptr,ulong,C.c_int,C.c_long,ptr]
    x.XGetGeometry.argtypes=[ptr,ulong,C.POINTER(ulong),C.POINTER(C.c_int),C.POINTER(C.c_int),C.POINTER(C.c_uint),C.POINTER(C.c_uint),C.POINTER(C.c_uint),C.POINTER(C.c_uint)]
    x.XTranslateCoordinates.argtypes=[ptr,ulong,ulong,C.c_int,C.c_int,C.POINTER(C.c_int),C.POINTER(C.c_int),C.POINTER(ulong)]
    error_type=C.CFUNCTYPE(C.c_int,ptr,ptr)
    ignore_error=error_type(lambda display,event:0)
    x.XSetErrorHandler.argtypes=[ptr];x.XSetErrorHandler.restype=ptr
    previous_error=x.XSetErrorHandler(C.cast(ignore_error,ptr))
    d=x.XOpenDisplay(None)
    if not d:
        x.XSetErrorHandler(previous_error);raise RuntimeError('X display unavailable')
    def atom(n):return x.XInternAtom(d,n.encode(),0)
    def prop(w,n):
        t=ulong();fmt=C.c_int();count=ulong();remain=ulong();data=ptr()
        result=x.XGetWindowProperty(d,w,atom(n),0,1024,0,0,C.byref(t),C.byref(fmt),C.byref(count),C.byref(remain),C.byref(data))
        try:return list(C.cast(data,C.POINTER(ulong))[:count.value]) if result==0 and fmt.value==32 and data.value else []
        finally:
            if data.value:x.XFree(data)
    class Data(C.Union):_fields_=[('b',C.c_char*20),('s',C.c_short*10),('l',C.c_long*5)]
    class Message(C.Structure):_fields_=[('type',C.c_int),('serial',ulong),('send_event',C.c_int),('display',ptr),('window',ulong),('message_type',ulong),('format',C.c_int),('data',Data)]
    class Event(C.Union):_fields_=[('message',Message),('padding',C.c_long*24)]
    try:
        root=x.XDefaultRootWindow(d);windows=[w for w in prop(root,'_NET_CLIENT_LIST') if prop(w,'_NET_WM_PID')==[pid]]
        if len(windows)!=1:raise RuntimeError('Exactly one diagnostic game window required: '+str(windows))
        ev=Event();m=ev.message;m.type=33;m.send_event=1;m.display=d;m.window=windows[0];m.message_type=atom('_NET_WM_STATE');m.format=32;m.data.l[0]=1 if enable else 0;m.data.l[1]=atom('_NET_WM_STATE_FULLSCREEN');m.data.l[3]=1
        if enable is not None and not x.XSendEvent(d,root,0,(1<<20)|(1<<19),C.byref(ev)):raise RuntimeError('EWMH send failed')
        x.XFlush(d)
        r=ulong();px=C.c_int();py=C.c_int();w=C.c_uint();h=C.c_uint();border=C.c_uint();depth=C.c_uint();child=ulong()
        x.XGetGeometry(d,windows[0],C.byref(r),C.byref(px),C.byref(py),C.byref(w),C.byref(h),C.byref(border),C.byref(depth))
        x.XTranslateCoordinates(d,windows[0],root,0,0,C.byref(px),C.byref(py),C.byref(child))
        return {'rootX':px.value,'rootY':py.value,'clientWidth':w.value,'clientHeight':h.value,'frameExtents':prop(windows[0],'_NET_FRAME_EXTENTS'),'fullscreenMonitors':prop(windows[0],'_NET_WM_FULLSCREEN_MONITORS'),'window':windows[0],'requestedFullscreen':enable,'previousFullscreen':atom('_NET_WM_STATE_FULLSCREEN') in prop(windows[0],'_NET_WM_STATE')}
    finally:
        x.XCloseDisplay(d);x.XSetErrorHandler(previous_error)
