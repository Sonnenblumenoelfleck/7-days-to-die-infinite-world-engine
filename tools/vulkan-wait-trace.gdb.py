# Development-only bounded Vulkan call trace; loaded by parent GDB, never by game.
import gdb, json, struct, time
TARGETS={'vkCreateSwapchainKHR','vkCreateFence','vkResetFences','vkAcquireNextImageKHR','vkQueueSubmit','vkQueuePresentKHR','vkWaitForFences','vkWaitSemaphores','vkWaitSemaphoresKHR'}
seen=set();calls=0

def reg(name):return int(gdb.parse_and_eval('$'+name))
def mem(ptr,n):return bytes(gdb.selected_inferior().read_memory(ptr,n))
def u64(ptr,n):return list(struct.unpack('<'+'Q'*min(n,8),mem(ptr,8*min(n,8)))) if ptr and n else []
def log(kind,**data):gdb.write('IWE_VK_API '+json.dumps(dict(kind=kind,time=time.monotonic(),thread=gdb.selected_thread().global_num,**data))+'\n')
class CallEnd(gdb.FinishBreakpoint):
 def __init__(self,name,out=0):super().__init__(gdb.newest_frame(),internal=True);self.name=name;self.out=out
 def stop(self):
  data={'name':self.name,'result':reg('eax')&0xffffffff}
  if self.out:
   try:data['created']=u64(self.out,1)
   except Exception:pass
  log('end',**data);return False
class Call(gdb.Breakpoint):
 def __init__(self,addr,name):super().__init__('*'+hex(addr),internal=True);self.name=name
 def stop(self):
  global calls
  calls+=1
  if calls>512:self.enabled=False;return False
  d={'name':self.name};out=0
  try:
   rsi=reg('rsi');rdx=reg('rdx');rcx=reg('rcx')
   if self.name=='vkCreateSwapchainKHR':
    b=mem(rsi,104);d.update(width=struct.unpack_from('<I',b,44)[0],height=struct.unpack_from('<I',b,48)[0],presentMode=struct.unpack_from('<I',b,88)[0],oldSwapchain=struct.unpack_from('<Q',b,96)[0]);out=rcx
   elif self.name=='vkCreateFence':d['flags']=struct.unpack_from('<I',mem(rsi,20),16)[0];out=rcx
   elif self.name in ('vkWaitForFences','vkResetFences'):
    d.update(count=rsi,fences=u64(rdx,rsi))
    if self.name=='vkWaitForFences':d.update(waitAll=rcx,timeout=reg('r8'))
   elif self.name=='vkAcquireNextImageKHR':d.update(swapchain=rsi,timeout=rdx,semaphore=rcx,fence=reg('r8'))
   elif self.name=='vkQueueSubmit':
    d.update(count=rsi,fence=rcx)
    if rsi:
     b=mem(rdx,72);wc=struct.unpack_from('<I',b,16)[0];sc=struct.unpack_from('<I',b,56)[0];d.update(waitSemaphores=u64(struct.unpack_from('<Q',b,24)[0],wc),signalSemaphores=u64(struct.unpack_from('<Q',b,64)[0],sc))
   elif self.name=='vkQueuePresentKHR':
    b=mem(rsi,64);wc=struct.unpack_from('<I',b,16)[0];d.update(waitSemaphores=u64(struct.unpack_from('<Q',b,24)[0],wc),swapchains=struct.unpack_from('<I',b,32)[0])
   elif 'WaitSemaphores' in self.name:
    b=mem(rsi,40);n=struct.unpack_from('<I',b,20)[0];d.update(semaphores=u64(struct.unpack_from('<Q',b,24)[0],n),values=u64(struct.unpack_from('<Q',b,32)[0],n),timeout=rdx)
   log('begin',**d);CallEnd(self.name,out)
  except Exception as e:log('trace-error',name=self.name,detail=str(e))
  return False
class Address(gdb.FinishBreakpoint):
 def __init__(self,name):super().__init__(gdb.newest_frame(),internal=True);self.name=name
 def stop(self):
  addr=reg('rax')
  if addr and addr not in seen:seen.add(addr);Call(addr,self.name);log('hook',name=self.name,address=hex(addr))
  return False
class Lookup(gdb.Breakpoint):
 def stop(self):
  try:
   name=gdb.parse_and_eval('(char*)$rsi').string()
   if name in TARGETS:Address(name)
  except Exception:pass
  return False
gdb.execute('set breakpoint pending on')
Lookup('vkGetDeviceProcAddr',internal=True)
Lookup('vkGetInstanceProcAddr',internal=True)
