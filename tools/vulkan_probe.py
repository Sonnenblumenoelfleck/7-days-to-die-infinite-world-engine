#!/usr/bin/env python3
"""Small runtime capability query, no window, world, worker or render setup."""
import ctypes as C,json,struct,sys
class App(C.Structure):_fields_=[('sType',C.c_uint32),('next',C.c_void_p),('name',C.c_char_p),('version',C.c_uint32),('engine',C.c_char_p),('engineVersion',C.c_uint32),('api',C.c_uint32)]
class Create(C.Structure):_fields_=[('sType',C.c_uint32),('next',C.c_void_p),('flags',C.c_uint32),('app',C.POINTER(App)),('layers',C.c_uint32),('layerNames',C.c_void_p),('extensions',C.c_uint32),('extensionNames',C.c_void_p)]
class Driver(C.Structure):_fields_=[('sType',C.c_uint32),('next',C.c_void_p),('id',C.c_uint32),('name',C.c_char*256),('info',C.c_char*256),('conformance',C.c_ubyte*4)]
def version(n):return '%d.%d.%d'%(n>>22,(n>>12)&1023,n&4095)
def probe():
 lib=C.CDLL('libvulkan.so.1');lib.vkCreateInstance.argtypes=[C.POINTER(Create),C.c_void_p,C.POINTER(C.c_void_p)];lib.vkCreateInstance.restype=C.c_int32
 app=App(0,None,b'IWE Vulkan backend check',1,b'IWE',1,(1<<22)|(1<<12));create=Create(1,None,0,C.pointer(app),0,None,0,None);instance=C.c_void_p()
 code=lib.vkCreateInstance(C.byref(create),None,C.byref(instance))
 if code:raise RuntimeError('vkCreateInstance failed: '+str(code))
 try:
  enum=lib.vkEnumeratePhysicalDevices;enum.argtypes=[C.c_void_p,C.POINTER(C.c_uint32),C.POINTER(C.c_void_p)];enum.restype=C.c_int32
  n=C.c_uint32();code=enum(instance,C.byref(n),None)
  if code or n.value>64:raise RuntimeError('Invalid Vulkan device enumeration: '+str(code))
  devices=(C.c_void_p*n.value)();code=enum(instance,C.byref(n),devices)
  if code:raise RuntimeError('Vulkan device list failed: '+str(code))
  props=lib.vkGetPhysicalDeviceProperties2;props.argtypes=[C.c_void_p,C.c_void_p];result=[]
  for i,device in enumerate(devices):
   d=Driver();d.sType=1000196000;data=C.create_string_buffer(4096);C.c_uint32.from_buffer(data).value=1000059001;C.c_void_p.from_buffer(data,8).value=C.addressof(d);props(device,data)
   raw=data.raw[16:];api,driver,vendor,identity,kind=struct.unpack_from('<5I',raw)
   result.append({'index':i,'name':raw[20:276].split(b'\0')[0].decode(errors='replace'),'vendorID':vendor,'deviceID':identity,'deviceType':kind,'apiVersion':version(api),'driverVersionRaw':driver,'driverID':d.id,'driverName':d.name.decode(errors='replace'),'driverInfo':d.info.decode(errors='replace')})
  return {'devices':result}
 finally:
  lib.vkDestroyInstance.argtypes=[C.c_void_p,C.c_void_p];lib.vkDestroyInstance(instance,None)
if __name__=='__main__':
 try:print(json.dumps(probe()))
 except (OSError,RuntimeError,AttributeError) as e:print(json.dumps({'error':str(e)}));sys.exit(1)
