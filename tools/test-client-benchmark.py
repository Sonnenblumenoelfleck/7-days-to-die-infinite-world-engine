#!/usr/bin/env python3
"""The parts of tools/client-benchmark.py that need no game: guards, evaluation, cold start. All numbers here are made up."""
import contextlib,importlib.util,io,json,pathlib,tempfile,unittest
REPO=pathlib.Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('client_benchmark',REPO/'tools/client-benchmark.py');bench=importlib.util.module_from_spec(spec);spec.loader.exec_module(bench)
HEAD='phase,intervalMs,gpuMs,cpuMainMs,cpuRenderMs,presentWaitMs,collections,Draw Calls Count [Count],WaitForTargetFPS [TimeNanoseconds]\n'
class Tests(unittest.TestCase):
 def setUp(self):
  self.dir=tempfile.TemporaryDirectory();self.root=pathlib.Path(self.dir.name).resolve()
  for f in ('runtime/Mods','userdata/IWE/Benchmark'):(self.root/f).mkdir(parents=True)
  (self.root/'.iwe-test-environment').write_text('x\n');(self.root/'.iwe-world').write_text('IWE-WORLD-1\nid=abc\nname=x\n');self.world={'name':'My Benchmark','clientRoot':str(self.root)}
 def tearDown(self):self.dir.cleanup()
 def result(self,run,name,frames,gpu=-1,**meta):
  folder=self.root/'userdata/IWE/Benchmark'/run;folder.mkdir(exist_ok=True)
  data=dict(processor='made up',graphicsDevice='made up',graphicsApi='Vulkan',width=1,height=1,build='x',nativeViewDistance=8,settled=True,godBuff=True,focused=True,windowOpen=False,framesNotKept=0,arriveSeconds=5,lodSettings='a',vsync=0,targetFrameRate=-1);data.update(meta)
  (folder/(name+'.json')).write_text(json.dumps(data));(folder/(name+'.csv')).write_text(HEAD+''.join('1,50,-1,-1,-1,-1,0,1,0\n' for _ in range(5))+''.join('3,%f,%f,-1,-1,-1,%d,2000,0\n'%(t,gpu,i//50) for i,t in enumerate(frames)));return folder
 def test_only_the_benchmark_world(self):
  self.assertEqual(bench.target(self.world),(self.root,'abc'))
  with self.assertRaises(bench.Problem):bench.target(dict(self.world,name='Home'))
  (self.root/'.iwe-test-environment').unlink()
  with self.assertRaises(bench.Problem):bench.target(self.world)
 def test_linked_client_is_refused(self):
  (self.root/'runtime/Mods').rmdir();(self.root/'runtime').rmdir();(self.root/'runtime').symlink_to('/usr')
  with self.assertRaises(bench.Problem):bench.target(self.world)
 def test_percentiles(self):
  n=bench.load(self.result('a','forest-4km',[10.0]*98+[20.0,40.0]))['forest-4km']['view']
  self.assertEqual((n['frames'],n['median'],n['p95'],n['p99'],n['longest'],n['over16'],n['collections']),(100,10,10,20,40,2,1));self.assertAlmostEqual(n['low'],25);self.assertAlmostEqual(n['fps'],1000/10.4);self.assertEqual(n['Draw Calls Count'],2000)
 def test_what_limits(self):
  get=lambda **k:(lambda d:bench.limit_of(d['view'],d['meta']))(next(iter(bench.load(self.result('r%d'%len(k)+str(sorted(k.items()))[:40].replace('/','').replace(' ',''),'x',[10.0]*100,**k)).values())))
  self.assertEqual(get(gpu=9.8),'GPU');self.assertEqual(get(gpu=4),'CPU');self.assertEqual(get(),'not measurable');self.assertEqual(get(gpu=5,targetFrameRate=100),'frame limit')
 def test_which_thread_limits(self):
  n=dict(median=10,gpu=4,main=None,render=None,wait=None);self.assertEqual(bench.limit_of(n,{}),'CPU');self.assertEqual(bench.limit_of(dict(n,main=9.7,wait=.2,render=5),{}),'CPU: main thread');self.assertEqual(bench.limit_of(dict(n,main=9.8,wait=5,render=9.6),{}),'CPU: render thread (draw calls)')
 def test_causes_of_long_pictures(self):
  row=lambda t,gc=0,gpu=-1,**own:dict({'intervalMs':str(t),'collections':str(gc),'gpuMs':str(gpu)},**{'iwe-'+k+' [Ms]':str(v) for k,v in own.items()})
  calm=[row(10,all=.5)]*4;rows=calm+[row(30,all=18,meshUpload=15,tileDraw=1)]+calm+[row(25,1,all=.5)]+[row(10,1,all=.5)]*4+[row(40,1,39,all=.5)]+[row(10,1,all=.5)]*4+[row(22,1,all=.5)]
  self.assertEqual(bench.spikes(rows,10),{'distant view: upload of near meshes':1,'garbage collection':1,'graphics card':1,'game or system':1})
 def test_costs_of_parts(self):
  self.result('c','cost-complete',[10.0]*50,gpu=9);self.result('c','cost-no-tree-models',[8.0]*50,gpu=7.5);f=self.result('c','cost-no-game-shadows',[6.0]*50,gpu=5,shadowDistance=100);out=io.StringIO()
  with contextlib.redirect_stdout(out):bench.report([f])
  text=out.getvalue();self.assertRegex(text,r'tree-models +2.00 ms, graphics card 1.50 ms');self.assertIn('NOT VALID: the game put its shadows back',text)
 def test_doubtful_runs_are_marked(self):
  self.assertEqual(len(bench.load(self.result('b','x',[10.0]*10,settled=False,windowOpen=True))['x']['doubts']),2)
 def test_reports(self):
  a=self.result('one','city-4km',[10.0]*50);b=self.result('two','city-4km',[5.0]*50,lodSettings='b',width=2);out=io.StringIO()
  with contextlib.redirect_stdout(out):bench.report([a]);bench.report([a,b])
  text=out.getvalue();self.assertIn('settings differ',text);self.assertIn('Not comparable: width differs',text);self.assertIn('100.00 >  200.00',text)
 def test_cold_start_moves_only_caches_of_this_world(self):
  base=self.root/'userdata/IWE'
  for f in ('LodTiles-v10/abc/a','LodTiles-v10/other/a','StaticLodMeshes-v1/abc/a','StaticLod-v1/abc/snapshots/a','StaticLod-v1/abc/revisions/a'):(base/f).parent.mkdir(parents=True,exist_ok=True);(base/f).write_text(f)
  with contextlib.redirect_stdout(io.StringIO()):bench.cold(self.root,'abc')
  left=sorted(str(p.relative_to(base)) for p in base.rglob('a') if 'set-aside' not in str(p));self.assertEqual(left,['LodTiles-v10/other/a','StaticLod-v1/abc/revisions/a']);self.assertEqual(len([p for p in base.rglob('a') if 'set-aside' in str(p)]),3)
 def test_removal_takes_a_parked_copy_too(self):
  park=self.root/'test-components';(park/'1-x').mkdir(parents=True);(park/'2-y').mkdir();(park/'parked.json').write_text(json.dumps({bench.MOD:'1-x','ZZZ_Other':'2-y'}));(self.root/'runtime/Mods'/bench.MOD).mkdir()
  with contextlib.redirect_stdout(io.StringIO()):bench.remove(self.root)
  self.assertEqual((json.loads((park/'parked.json').read_text()),(park/'1-x').exists(),(park/'2-y').exists(),list((self.root/'runtime/Mods').iterdir())),({'ZZZ_Other':'2-y'},False,True,[]))
 def test_scenarios_match_the_mod(self):
  text=(REPO/'tools/client-benchmark/ClientBenchmark.cs').read_text()
  for s in bench.SCENARIOS+bench.SHORT+bench.COSTS:self.assertIn('Name="%s"'%s,text)
 def test_loading_figures(self):
  f=self.result('s','stream-new',[10.0]*100,statusMeasure='LOD memoryHits=5 diskHits=1 diskMisses=4 meshCacheHits=10 meshCacheMisses=10 meshArraysReused=0 meshArraysMade=5',statusAfter='LOD memoryHits=8 diskHits=2 diskMisses=8 meshCacheHits=40 meshCacheMisses=20 meshArraysReused=9 meshArraysMade=6');csvfile=f/'stream-new.csv';lines=csvfile.read_text().splitlines()
  names=',originShift,iwe-workers [Ms],iwe-all [Ms],lod-edgeMissing [Count],lod-openChunks [Count],lod-coarse [Count],lod-busyWorkers [Count],lod-queuedJobs [Count],GC Allocated In Frame [Bytes]';out=[lines[0]+names]
  for i,l in enumerate(lines[1:]):k=i-5;out.append(l+',%d,4,1,%d,%d,2,3,%d,10485'%(k==50,3 if 20<=k<30 or k==40 else 0,6,1 if k==2 else 0))
  csvfile.write_text('\n'.join(out)+'\n');v=bench.load(f)['stream-new'];s=v['view']['stream'];self.assertAlmostEqual(s['missing'],11);self.assertAlmostEqual(s['longest'],.1);self.assertEqual((s['missingMost'],s['busy'],s['use'],s['queued'],s['backlog']),(3,3,75,1,8));self.assertAlmostEqual(s['allocated'],1,2);self.assertEqual(v['view']['shifts'],(1,10.0))
  c=bench.caches(v['meta']);self.assertEqual((c['meshCacheHits'],c['meshCacheMisses'],c['diskMisses']),(30,10,4));text=io.StringIO()
  with contextlib.redirect_stdout(text):bench.loading(bench.load(f))
  self.assertRegex(text.getvalue(),r'stream-new +11.0% +0.10s +3 .* 75% +50% +90%')
 def test_results_without_loading_figures(self):
  self.assertIsNone(bench.load(self.result('o','x',[10.0]*10))['x']['view']['stream'])
 def test_scenarios_exist_in_the_component(self):
  text=(REPO/'tools/client-benchmark/ClientBenchmark.cs').read_text();self.assertEqual([n for n in bench.KNOWN if 'Name="%s"'%n not in text],[])
if __name__=='__main__':unittest.main()
