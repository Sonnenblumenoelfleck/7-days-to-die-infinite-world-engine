"""Test-only parent-GDB driver: pass Mono JIT faults, retain native WSI faults."""
import gdb
last_signal=None
exited=False

def stopped(event):
 global last_signal
 last_signal=event.stop_signal if isinstance(event,gdb.SignalEvent) else None

def ended(event):
 global exited
 exited=True

gdb.events.stop.connect(stopped)
gdb.events.exited.connect(ended)
class NativeRun(gdb.Command):
 def __init__(self):super().__init__('iwe-native-run',gdb.COMMAND_RUNNING)
 def invoke(self,arg,tty):
  global last_signal
  command='run'
  while not exited:
   last_signal=None
   try:gdb.execute(command)
   except KeyboardInterrupt:break
   except gdb.error as error:
    gdb.write('IWE_NATIVE_GDB_ERROR '+str(error)+'\n');break
   if exited:break
   if last_signal!='SIGSEGV':break
   pc=int(gdb.parse_and_eval('$pc'));module=gdb.solib_name(pc) or ''
   if any(name in module for name in ('libvulkan','amdvlk','libVkLayer','UnityPlayer','libdrm','libX11','libwayland')):
    gdb.write('IWE_NATIVE_FAULT pc='+hex(pc)+' module='+module+'\n')
    for cmd in ('info registers','x/12i $pc-16','info proc mappings'):
     try:gdb.execute(cmd)
     except gdb.error as error:gdb.write(str(error)+'\n')
    break
   # Mono intentionally uses JIT-managed null-check faults; let its handler run.
   command='continue'
NativeRun()
