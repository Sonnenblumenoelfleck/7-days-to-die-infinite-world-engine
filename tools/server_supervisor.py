#!/usr/bin/env python3
"""Run one dedicated server and record how it ended.

  python3 tools/server_supervisor.py --root WORLD_SERVER_ROOT [--restarts N] -- COMMAND ...

Every end is written to ROOT/logs/supervisor-last-exit.json; an unexpected one also to
ROOT/logs/crash-*.json. Automatic restarts are off unless --restarts (1..5) is given. Even then
there is no restart after a requested stop, a refused game version, a
consistency error, an unclean IWE save, a start that
never became ready, or repeated crashes. The world files are never touched.
"""
import argparse,json,os,pathlib,re,signal,subprocess,sys,time
REFUSED=78 # RuntimeGuard.RefusedExitCode: IWE ended the server instead of using the vanilla generator.
TAIL=262144;WINDOW=1800;DELAYS=(10,30,60,120,300)
CRASH=re.compile(r'(Caught fatal signal|Got a SIG[A-Z]+|Native stacktrace|Native Crash Reporting|Crash!!!|Out of memory|OutOfMemoryException|StackOverflowException)[^\r\n]{0,200}')
UNSAFE=re.compile(r'(IWE_SAFE_STATE [^\r\n]{0,200}|IWE_FAULT severity=Critical [^\r\n]{0,300}|SHUTDOWN_SAVE_FAILED[^\r\n]{0,200})')
COMPATIBILITY=re.compile(r'(IWE_COMPATIBILITY_REJECTED|IWE_WORLD_START_REFUSED) [^\r\n]{0,400}')

def tail(path,limit=TAIL):
 try:
  with open(path,'rb') as f:f.seek(0,2);f.seek(max(0,f.tell()-limit));return f.read().decode(errors='replace')
 except OSError:return ''
def scan(path):
 """Markers from the whole log, read in blocks; a server log can be large."""
 found={'unsafe':[],'crash':[],'refused':[],'health':None,'ready':False,'clean':False};rest=''
 try:
  with open(path,'rb') as f:
   while True:
    block=f.read(1048576)
    if not block:break
    text=rest+block.decode(errors='replace')
    # Each line is examined once: the unfinished last one is carried over.
    cut=text.rfind('\n')+1 if len(text)<4194304 else len(text);rest=text[cut:];text=text[:cut];collect(text,found)
   collect(rest,found)
 except OSError:pass
 return found
def collect(text,found):
 for key,pattern in (('unsafe',UNSAFE),('crash',CRASH),('refused',COMPATIBILITY)):
  for m in pattern.finditer(text):
   if len(found[key])<8:found[key].append(m.group(0))
 health=[l for l in text.splitlines() if 'IWE_HEALTH ' in l]
 if health:found['health']=health[-1][-1500:]
 found['ready']|='SESSION_READY' in text;found['clean']|='SHUTDOWN_COMPLETE sessionClosed=True' in text
def write(path,value):
 temp=path.with_name(path.name+'.tmp-'+str(os.getpid()))
 try:
  with open(temp,'w') as f:json.dump(value,f,indent=2);f.write('\n');f.flush();os.fsync(f.fileno())
  os.replace(temp,path)
 finally:
  if temp.exists():temp.unlink()

class Supervisor:
 def __init__(self,root,command,restarts=0,sleep=None,clock=time.monotonic):
  if not 0<=restarts<=5:raise ValueError('Restarts must be 0..5')
  self.root=pathlib.Path(root).resolve();self.logs=self.root/'logs'
  if not self.logs.is_dir():raise ValueError('Prepared server root with a logs directory required')
  self.command=command;self.restarts=restarts;self.clock=clock;self.sleep=sleep or self.wait;self.stopping=False;self.child=None;self.crashes=[]
 def wait(self,seconds):
  end=time.monotonic()+seconds
  while not self.stopping and time.monotonic()<end:time.sleep(.2)
 def stop(self,number,_frame=None):
  self.stopping=True
  if self.child is not None and self.child.poll() is None:self.child.send_signal(number)
 def native_log(self,since):
  files=[p for p in self.logs.glob('manual-server-*.log') if p.stat().st_mtime>=since-1]
  return max(files,key=lambda p:p.stat().st_mtime) if files else None
 def once(self):
  began=time.time();started=self.clock();self.child=subprocess.Popen(self.command);code=self.child.wait();log=self.native_log(began);found=scan(log) if log else scan(os.devnull)
  expected=self.stopping or code==0 and found['clean']
  report={'schema':1,'startedUtc':time.strftime('%Y-%m-%dT%H:%M:%SZ',time.gmtime(began)),'endedUtc':time.strftime('%Y-%m-%dT%H:%M:%SZ',time.gmtime()),'uptimeSeconds':round(self.clock()-started,1),'exitCode':code if code>=0 else None,'signal':-code if code<0 else code-128 if 128<code<160 else None,
   'expected':expected,'stopRequested':self.stopping,'becameReady':found['ready'],'cleanIweShutdown':found['clean'],'consistencyMarkers':found['unsafe'],'crashMarkers':found['crash'],'compatibilityRefusal':found['refused'],'lastHealth':found['health'],'log':str(log) if log else None}
  if not expected:report['logTail']=tail(log,16384).splitlines()[-80:] if log else []
  return report
 def refusal(self,report):
  """Reason why no restart is allowed, or None."""
  if report['stopRequested']:return 'stop-requested'
  if report['expected']:return 'regular-end'
  if any('database' in l for l in report['compatibilityRefusal'] if 'IWE_WORLD_START_REFUSED' in l):return 'world-database-needs-operator'
  if report['exitCode']==REFUSED or report['compatibilityRefusal']:return 'game-version-not-compatible'
  if self.restarts==0:return 'automatic-restart-disabled'
  if report['consistencyMarkers']:return 'consistency-error-needs-operator'
  if not report['log']:return 'no-server-log'
  if not report['becameReady']:return 'server-never-became-ready'
  now=self.clock();self.crashes=[t for t in self.crashes if now-t<WINDOW]+[now]
  return 'crash-loop' if len(self.crashes)>self.restarts else None
 def run(self):
  while True:
   report=self.once();reason=self.refusal(report);report['restart']=reason or 'in-'+str(DELAYS[len(self.crashes)-1])+'-seconds'
   try:
    write(self.logs/'supervisor-last-exit.json',report)
    if not report['expected']:write(self.logs/('crash-'+time.strftime('%Y%m%d-%H%M%S')+'-'+str(time.time_ns()%1000000000)+'.json'),report)
   except OSError as error:print('IWE_SUPERVISOR report not written: '+str(error),file=sys.stderr,flush=True)
   print('IWE_SUPERVISOR '+' '.join(k+'='+str(report[k]) for k in ('expected','exitCode','signal','uptimeSeconds','restart')),flush=True)
   if reason is None:
    self.sleep(DELAYS[len(self.crashes)-1])
    if not self.stopping:continue
   code=report['exitCode'];return 128+report['signal'] if code is None else code

def main():
 p=argparse.ArgumentParser(description=__doc__,formatter_class=argparse.RawDescriptionHelpFormatter);p.add_argument('--root',required=True);p.add_argument('--restarts',type=int,default=0);p.add_argument('command',nargs=argparse.REMAINDER);a=p.parse_args()
 command=a.command[1:] if a.command[:1]==['--'] else a.command
 if not command:p.error('Server command required')
 try:s=Supervisor(a.root,command,a.restarts)
 except ValueError as error:p.error(str(error))
 signal.signal(signal.SIGTERM,s.stop);signal.signal(signal.SIGINT,s.stop);return s.run()
if __name__=='__main__':sys.exit(main())
