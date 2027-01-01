/* Development only, built into the test folder by tools/native_server.py. Adds up how long the garbage collector of the runtime stops all threads and how
   much was allocated, so that a long picture can be told apart from a slow function. Reads public entry points of the runtime, changes nothing. */
#define _GNU_SOURCE
#include <dlfcn.h>
#include <stdint.h>
#include <time.h>
#include <execinfo.h>
#include <pthread.h>
#include <signal.h>
#include <stdio.h>
#include <string.h>
#include <unistd.h>
#include <stdlib.h>
typedef void (*gc_event)(void*,int,uint32_t,int);
static volatile int64_t begun,paused,longest,count;static size_t (*total)(void);static int ready;
static int64_t now(void){struct timespec t;clock_gettime(CLOCK_MONOTONIC,&t);return t.tv_sec*1000000000LL+t.tv_nsec;}
/* 6: about to stop the threads, 9: they run again. Called by the collecting thread while nothing else runs, therefore no locks and no managed code. */
static void event(void*p,int what,uint32_t generation,int serial){(void)p;(void)generation;(void)serial;if(what==6)begun=now();else if(what==9&&begun){int64_t t=now()-begun;begun=0;paused+=t;count++;if(t>longest)longest=t;}}
int iwe_gc_start(const char*runtime){if(ready)return 1;void*h=dlopen(runtime,RTLD_NOW|RTLD_NOLOAD);if(!h)return 0;void*(*create)(void*)=dlsym(h,"mono_profiler_create");void(*set)(void*,gc_event)=dlsym(h,"mono_profiler_set_gc_event_callback");total=dlsym(h,"GC_get_total_bytes");if(!create||!set||!total)return 0;set(create(0),event);return ready=1;}
void iwe_gc_read(int64_t*v){v[0]=paused;v[1]=count;v[2]=longest;v[3]=total?(int64_t)total():0;}
void iwe_gc_reset(void){longest=0;}
/* Where the watched thread stands when one call takes longer than usual: a second thread looks every millisecond and asks for the stack once per call. */
static pthread_t watched;static volatile int64_t entered;static void*frames[40];static volatile int depth;static char text[16][900];static volatile int rows;static int limit_ms=8;
static void look(int s){(void)s;int n=backtrace(frames,40);depth=n;}
static void*guard(void*x){(void)x;int64_t seen=0;while(1){usleep(1000);int64_t e=entered;if(!e||e==seen||now()-e<limit_ms*1000000LL)continue;seen=e;depth=0;if(pthread_kill(watched,SIGRTMIN+9))continue;for(int i=0;i<50&&!depth;i++)usleep(100);
  if(!depth||rows>=16)continue;
  char*o=text[rows];size_t at=0;for(int i=1;i<depth&&at<800;i++){Dl_info f;if(dladdr(frames[i],&f)&&f.dli_fname){const char*b=strrchr(f.dli_fname,'/');at+=snprintf(o+at,900-at,"%s+%lx%s%s<",b?b+1:f.dli_fname,(unsigned long)((char*)frames[i]-(char*)f.dli_fbase),f.dli_sname?":":"",f.dli_sname?f.dli_sname:"");}else at+=snprintf(o+at,900-at,"managed<");}rows++;}return 0;}
void iwe_watch_start(void){static int on;if(on)return;on=1;void*warm[4];backtrace(warm,4);watched=pthread_self();struct sigaction a;memset(&a,0,sizeof a);a.sa_handler=look;a.sa_flags=SA_RESTART;sigaction(SIGRTMIN+9,&a,0);pthread_t t;pthread_create(&t,0,guard,0);}
void iwe_watch_enter(void){entered=now();}void iwe_watch_leave(void){entered=0;}
const char*iwe_watch_row(int i){return i<rows?text[i]:0;}void iwe_watch_clear(void){rows=0;}
/* What the worker threads do: every two milliseconds each of them notes its managed stack, and whether it stands in the allocator of the runtime. */
#include <dirent.h>
#include <sys/syscall.h>
#include <ucontext.h>
#define DEEP 24
#define SAMPLES 120000
typedef struct{void*native[6];void*method[DEEP];int n,natives,tid;}Sample;
typedef int(*walker)(void*,void*,void*,int,void*);static void(*walk)(walker,void*,void*);static char*(*full)(void*,int);static Sample*samples;static volatile int taken;static volatile int sampling;
static int step(void*method,void*domain,void*base,int offset,void*x){(void)domain;(void)base;(void)offset;Sample*s=x;if(method)s->method[s->n++]=method;return s->n>=DEEP;}
static void note(int sig,siginfo_t*i,void*context){(void)sig;(void)i;if(!sampling)return;int at=__sync_fetch_and_add(&taken,1);if(at>=SAMPLES)return;Sample*s=samples+at;s->n=0;s->tid=(int)syscall(SYS_gettid);void*f[10];int n=backtrace(f,10);s->natives=0;for(int k=2;k<n&&s->natives<6;k++)s->native[s->natives++]=f[k];walk(step,context,s);}
static void*sampler(void*x){(void)x;int tids[64],n=0,round=0;pid_t me=getpid();while(1){if(!sampling){usleep(20000);round=0;continue;}if(round++%100==0){n=0;DIR*d=opendir("/proc/self/task");struct dirent*e;while(d&&(e=readdir(d))&&n<64){char p[300],c[32]={0};snprintf(p,300,"/proc/self/task/%s/comm",e->d_name);FILE*f=fopen(p,"r");if(!f)continue;if(!fgets(c,31,f))c[0]=0;fclose(f);if(!strncmp(c,"IWE worker",10))tids[n++]=atoi(e->d_name);}if(d)closedir(d);}for(int i=0;i<n;i++)syscall(SYS_tgkill,me,tids[i],SIGRTMIN+10);usleep(2000);}return 0;}
int iwe_profile_start(const char*runtime){static int on;if(!on){void*h=dlopen(runtime,RTLD_NOW|RTLD_NOLOAD);walk=dlsym(h,"mono_stack_walk_async_safe");full=dlsym(h,"mono_method_full_name");samples=calloc(SAMPLES,sizeof(Sample));if(!walk||!full||!samples)return 0;on=1;struct sigaction a;memset(&a,0,sizeof a);a.sa_sigaction=note;a.sa_flags=SA_RESTART|SA_SIGINFO;sigaction(SIGRTMIN+10,&a,0);pthread_t t;pthread_create(&t,0,sampler,0);}taken=0;sampling=1;return 1;}
void iwe_profile_write(const char*file){sampling=0;usleep(50000);FILE*o=fopen(file,"w");if(!o)return;int n=taken<SAMPLES?taken:SAMPLES;for(int i=0;i<n;i++){Sample*s=samples+i;const char*kind="run";for(int k=0;k<s->natives;k++){Dl_info f;if(!dladdr(s->native[k],&f)||!f.dli_sname)continue;if(!strncmp(f.dli_sname,"GC_lock",7)){kind="lock";break;}if(!strncmp(f.dli_sname,"GC_",3))kind="alloc";}fprintf(o,"%s",kind);for(int k=0;k<s->n;k++)fprintf(o,"|%s",full(s->method[k],0));fputc('\n',o);}fclose(o);}
