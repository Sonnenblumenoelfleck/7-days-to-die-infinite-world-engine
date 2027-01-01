#!/usr/bin/env python3
"""Blocks, recipe, unlock, texts and window of the fuel still. With SERVER_DIR or an installed server also against the files and classes of the game.
The window is compared with the one of the campfire; that proves that every part exists, not how it looks."""
import csv,os,pathlib,sys
import xml.etree.ElementTree as E
ROOT=pathlib.Path(__file__).resolve().parents[1];C=ROOT/'Packaging/Shared/Config';checks=0
def check(ok,what):
    global checks;checks+=1
    if not ok:sys.exit('FAIL '+what)
block=next(b for b in E.parse(C/'blocks.xml').iter('block') if b.get('name')=='IWE_fuelStill')
props={p.get('name'):p.get('value') for p in block.iter('property') if p.get('name')}
check(props['Extends']=='workbench' and 'Model' not in props and 'Material' not in props,'model and material come from the workbench')
check(any(p.get('name')=='WorkstationWindow' for p in block.findall('property')),'the game reads the window outside of the class Workstation')
check(props['Modules'].split(',')==['tools','output','fuel'] and props['CraftingAreaRecipes']=='IWE_fuelStill','modules of the station')
recipes=list(E.parse(C/'recipes.xml').iter('recipe'));own=[r for r in recipes if r.get('craft_area')=='IWE_fuelStill'];check(len(own)==1,'exactly one recipe')
r=own[0];check((r.get('name'),r.get('count'),r.get('use_ingredient_modifier'))==('ammoGasCan','2500','false') and [(i.get('name'),i.get('count')) for i in r]==[('foodCropCorn','100')] and float(r.get('craft_time'))>0,'100 corn to 2500 gas')
make=[r for r in recipes if r.get('name')=='IWE_fuelStill'];check(len(make)==1 and 'learnable' in make[0].get('tags').split(','),'recipe of the station')
unlock=[p for p in E.parse(C/'progression.xml').iter('passive_effect') if 'IWE_fuelStill' in p.get('tags','').split(',')];check(len(unlock)==1,'unlock')
with open(C/'Localization.csv',encoding='utf-8') as f:text={x['Key']:x for x in csv.DictReader(f)}
check(text['IWE_fuelStill']['german']=='Benzindestille','German name')
for key in ('IWE_fuelStill','IWE_fuelStillDesc','IWE_stillModules'):check(text[key]['german'] and text[key]['english'],key)
group=E.parse(C/'XUi_InGame/xui.xml').find('.//window_group');window=E.parse(C/'XUi_InGame/windows.xml').find('.//window')
check(group.get('name')==props['WorkstationWindow'],'window of the station');names=[w.get('name') for w in group];check(window.get('name') in names and 'windowFuel' in names and 'windowOutput' in names and 'windowCraftingQueue' in names,'parts of the window')
grid=window.find('.//grid');check((grid.get('rows'),grid.get('cols'),grid.get('controller'))==('1','3','WorkstationToolGrid') and grid.get('required_tools') is None,'three module slots')
check(window.find('.//*[@text_key]').get('text_key') in text,'header')
game=pathlib.Path(os.environ.get('SERVER_DIR') or pathlib.Path.home()/'7dtd-development/server-b10');config=game/'Data/Config';native=(config/'XUi_InGame/xui.xml').is_file()
if native:
    g=E.parse(config/'XUi_InGame/xui.xml').getroot();w=E.parse(config/'XUi_InGame/windows.xml').getroot();check(g.tag=='xui' and w.tag=='windows','roots of the patches')
    fire=next(x for x in g.iter('window_group') if x.get('name')=='workstation_campfire');check({k:v for k,v in fire.attrib.items() if k!='name'}=={k:v for k,v in group.attrib.items() if k!='name'},'same attributes as the campfire')
    check([x.get('name') for x in fire]==[n if n!=window.get('name') else 'windowToolsCampfire' for n in names],'same windows as the campfire, in the same order')
    known={x.get('name') for x in w.iter('window')};check(all(n in known for n in names if n!=window.get('name')) and window.get('name') not in known,'windows of the game')
    tools=next(x for x in w.iter('window') if x.get('name')=='windowToolsCampfire')
    shape=lambda x:(x.tag,sorted((k,v) for k,v in x.attrib.items() if k not in ('name','text','text_key','sprite','required_tools','required_tools_only')),[shape(c) for c in x]);check(shape(tools)==shape(window),'built like the tools of the campfire')
    items={i.get('name'):i for i in E.parse(config/'items.xml').iter('item')};blocks={b.get('name') for b in E.parse(config/'blocks.xml').iter('block')}
    for x in [*make[0],*r]:check(x.get('name') in items or x.get('name') in blocks,'ingredient '+x.get('name'))
    stack={p.get('name'):p.get('value') for p in items['ammoGasCan'].iter('property')};check(int(stack['Stacknumber'])>=2500,'one batch fits into a stack')
    code=(game/'7DaysToDieServer_Data/Managed/Assembly-CSharp.dll').read_bytes()
    for name in ('XUiC_WorkstationWindowGroup','XUiC_WorkstationToolGrid','XUiC_RequiredItemStack'):check(name.encode() in code,'class '+name)
print('PASS fuel still configuration checks='+str(checks)+(' with the files of the game' if native else ' WITHOUT the files of the game'))
