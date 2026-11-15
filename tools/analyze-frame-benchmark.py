#!/usr/bin/env python3
"""Analyze isolated application-loop frame samples, not display-present timings."""
import argparse,csv,json,math,statistics
from pathlib import Path

def analyze(path):
    meta=json.loads(path.with_suffix('.json').read_text());rows=list(csv.DictReader(path.open()))
    if not rows:raise ValueError('Empty benchmark')
    frame=[float(r['intervalMs']) for r in rows]
    if any(not math.isfinite(x) or x<=0 for x in frame):raise ValueError('Invalid frame interval')
    ordered=sorted(frame);n=len(frame)
    def percentile(p):return ordered[max(0,math.ceil(p*n)-1)]
    def low(p):return 1000/statistics.mean(ordered[-max(1,math.ceil(p*n)):])
    def streak(limit):
        longest=current=0
        for t in frame:
            current=current+1 if t>limit else 0;longest=max(longest,current)
        return longest
    reasons=[]
    if not meta.get('lockedView'):reasons.append('camera not locked; exploratory comparison only')
    if not meta.get('godBuff') and not meta.get('godMode'):reasons.append('test player not protected')
    if meta['mode']!='full':reasons.append('component isolation or paused-generation diagnostic')
    native={}
    for name in rows[0]:
        if name in ('Main Thread','Gfx.WaitForPresentOnGfxThread','WaitForTargetFPS','GC.Collect'):
            values=[float(r[name])/1e6 for r in rows if float(r[name])>=0]
            native[name]=dict(meanMs=statistics.mean(values),p99Ms=sorted(values)[max(0,math.ceil(.99*len(values))-1)]) if values else None
    return dict(metadata=meta,sampleMeaning='UnityUpdate cadence; not measured display delivery',acceptanceEligible=not reasons,limitations=reasons,frames=n,durationSeconds=sum(frame)/1000,applicationFps=1000/statistics.mean(frame),medianFrameMs=statistics.median(frame),p95FrameMs=percentile(.95),p99FrameMs=percentile(.99),p999FrameMs=percentile(.999) if n>=10000 else None,onePercentLowApplicationFps=low(.01),pointOnePercentLowApplicationFps=low(.001) if n>=10000 else None,longestFrameMs=max(frame),over16_67=sum(t>1000/60 for t in frame),over33_33=sum(t>1000/30 for t in frame),longestSlowStreak=streak(1000/60),longest33msStreak=streak(1000/30),meanStageMs={k:statistics.mean(float(r[k]) for r in rows) for k in ('iweMs','buildingsMs','vegetationMs','materialsMs')},nativeCounters=native,gcCollections={k:int(rows[-1][k])-int(rows[0][k]) for k in ('gc0','gc1','gc2')},allocationApiMeasured=meta.get('allocationApiMeasured',False),gpuFrameTimingAvailable=any(float(r['gpuMs'])>0 for r in rows))

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('csv',type=Path,nargs='+');p.add_argument('--output',type=Path);a=p.parse_args();result=[analyze(path) for path in a.csv];text=json.dumps(result,indent=2)
    if a.output:a.output.write_text(text+'\n')
    else:print(text)
