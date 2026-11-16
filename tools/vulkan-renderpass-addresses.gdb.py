"""Development-only API address map, no per-frame breakpoints or GPU changes."""
import gdb,json,struct
NAMES={'vkCmdBeginRenderPass','vkCmdBeginRenderPass2','vkCmdBeginRenderPass2KHR','vkCmdNextSubpass','vkCmdNextSubpass2','vkCmdNextSubpass2KHR','vkCmdEndRenderPass','vkCmdEndRenderPass2','vkCmdEndRenderPass2KHR','vkCmdBeginRendering','vkCmdEndRendering','vkQueueSubmit','vkQueuePresentKHR','vkCreateSwapchainKHR','vkCreateWaylandSurfaceKHR','vkCreateXlibSurfaceKHR','vkCreateXcbSurfaceKHR'}
class SurfaceReturn(gdb.FinishBreakpoint):
 def __init__(self,name,out):super().__init__(gdb.newest_frame(),internal=True);self.name=name;self.out=out
 def stop(self):
  try:
   code=int(gdb.parse_and_eval('$eax'))&0xffffffff
   handle=struct.unpack('<Q',bytes(gdb.selected_inferior().read_memory(self.out,8)))[0] if code==0 else 0
   gdb.write('IWE_VK_SURFACE '+json.dumps({'api':self.name,'result':code,'surface':hex(handle)})+'\n')
  except gdb.error as error:gdb.write('IWE_VK_SURFACE_ERROR '+str(error)+'\n')
  return False
class SurfaceCall(gdb.Breakpoint):
 def __init__(self,pc,name):super().__init__('*'+hex(pc),internal=True);self.name=name
 def stop(self):
  SurfaceReturn(self.name,int(gdb.parse_and_eval('$rcx')));return False
class Address(gdb.FinishBreakpoint):
 def __init__(self,name):super().__init__(gdb.newest_frame(),internal=True);self.name=name
 def stop(self):
  pc=int(gdb.parse_and_eval('$rax'))
  if pc and self.name.startswith('vkCreate') and 'Surface' in self.name:SurfaceCall(pc,self.name)
  gdb.write('IWE_VK_ADDRESS '+json.dumps({'name':self.name,'address':hex(pc),'module':gdb.solib_name(pc)})+'\n')
  return False
class Lookup(gdb.Breakpoint):
 def stop(self):
  try:
   name=gdb.parse_and_eval('(char*)$rsi').string()
   if name in NAMES:Address(name)
  except gdb.error:pass
  return False
gdb.execute('set breakpoint pending on')
Lookup('vkGetDeviceProcAddr',internal=True)
Lookup('vkGetInstanceProcAddr',internal=True)
