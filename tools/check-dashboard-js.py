#!/usr/bin/env python3
"""Syntax-only check using Ubuntu's JavaScriptCore; not a browser/UI test."""
import ctypes,ctypes.util,pathlib,sys
library=ctypes.util.find_library('javascriptcoregtk-4.1') or ctypes.util.find_library('javascriptcoregtk-6.0')
if not library:raise SystemExit('JavaScriptCore unavailable; run node --check InfiniteWorld.Admin.Server/web/app.js on a host with Node.')
j=ctypes.CDLL(library)
j.JSGlobalContextCreate.argtypes=[ctypes.c_void_p];j.JSGlobalContextCreate.restype=ctypes.c_void_p
j.JSStringCreateWithUTF8CString.argtypes=[ctypes.c_char_p];j.JSStringCreateWithUTF8CString.restype=ctypes.c_void_p
j.JSCheckScriptSyntax.argtypes=[ctypes.c_void_p,ctypes.c_void_p,ctypes.c_void_p,ctypes.c_int,ctypes.POINTER(ctypes.c_void_p)];j.JSCheckScriptSyntax.restype=ctypes.c_bool
j.JSStringRelease.argtypes=[ctypes.c_void_p];j.JSGlobalContextRelease.argtypes=[ctypes.c_void_p]
ctx=j.JSGlobalContextCreate(None)
try:
 for path in sorted(pathlib.Path('InfiniteWorld.Admin.Server/web').glob('*.js')):
  src=j.JSStringCreateWithUTF8CString(path.read_bytes());error=ctypes.c_void_p()
  try:
   if not j.JSCheckScriptSyntax(ctx,src,None,1,ctypes.byref(error)):raise SystemExit('Dashboard JavaScript syntax invalid: '+str(path))
   print('Dashboard JavaScript syntax valid: '+str(path)+' (no browser rendering tested).')
  finally:j.JSStringRelease(src)
finally:j.JSGlobalContextRelease(ctx)
