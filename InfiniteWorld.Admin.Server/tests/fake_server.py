"""Stands in for the dedicated server in dashboard tests: a real process with a real console port. It is no game and proves nothing about the game."""
import signal,socket,sys,time
mode,port,log=sys.argv[1],int(sys.argv[2]),sys.argv[3]
if mode=='stubborn':signal.signal(signal.SIGTERM,signal.SIG_IGN)
out=open(log,'a');server=socket.socket();server.setsockopt(socket.SOL_SOCKET,socket.SO_REUSEADDR,1);server.bind(('127.0.0.1',port));server.listen()
print('ready',flush=True)
while True:
 stream,_=server.accept();stream.sendall(b'Welcome\r\n');text=b''
 while not text.endswith(b'\n'):
  part=stream.recv(100)
  if not part:break
  text+=part
 command=text.decode().strip();out.write('command '+command+'\n');out.flush()
 if command=='saveworld' and mode!='nosave':stream.sendall(b'World saved\r\n')
 if command=='shutdown' and mode in ('good','dirty'):
  if mode=='good':out.write('INF SHUTDOWN_COMPLETE sessionClosed=True\n')
  out.flush();stream.close();time.sleep(.5);sys.exit(0)
 stream.close()
