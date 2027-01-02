'use strict';
// Plan of the blood moon. IWE chooses the day; sky, warning, hordes and the end of the night are those of the game.
const IweMoon=(()=>{
 const modes=[['Game','Vorgabe des Spiels'],['Off','Keine Blutmondnacht (0)'],['Fixed','Fester Abstand'],['Random','Zufällig in einem Bereich']],line=IweRules.sender();
 let ui=null,moon=null,status={},touched=false;
 const nights=n=>n+(n===1?' Nacht':' Nächte'),clock=h=>String(h).padStart(2,'0')+':00 Uhr',plan=v=>v.mode==='Fixed'?[v.interval,v.interval]:[Math.max(v.minimum,v.pause+1),v.maximum];
 function problem(v){if(v.minimum>v.maximum)return 'Der kleinste Abstand ('+v.minimum+') ist größer als der größte ('+v.maximum+').';if(v.pause+1>v.maximum)return 'Kein Tag ist möglich: '+nights(v.pause)+' Pause verlangen mindestens '+(v.pause+1)+' Tage Abstand, der größte Abstand ist aber '+v.maximum+'.';return '';}
 function explain(v){const [a,b]=plan(v);if(v.mode==='Game')return 'Das Spiel bestimmt die Blutmondnächte nach seinen eigenen Servereinstellungen.';if(v.mode==='Off')return 'Es gibt keine Blutmondnächte.';if(v.mode==='Fixed')return v.interval===1?'Jede Nacht ist Blutmondnacht.':'Blutmondnacht alle '+v.interval+' Tage, also '+nights(v.interval-1)+' Pause dazwischen.';return 'Nächste Blutmondnacht zufällig '+(a===b?'genau '+a:a+'–'+b)+(b===1?' Tag':' Tage')+' nach der vorherigen, mindestens '+nights(a-1)+' Pause.';}
 function interval(text){if(String(text).trim()==='0'&&ui.mode.value==='Fixed')throw Error('0 heißt: keine Blutmondnacht. Dafür oben den Modus „Keine Blutmondnacht“ wählen.');return IweRules.whole(text,'Abstand',1,10000);}
 function read(){const v={mode:ui.mode.value,interval:interval(ui.interval.value),minimum:IweRules.whole(ui.minimum.value,'Kleinster Abstand',1,10000),maximum:IweRules.whole(ui.maximum.value,'Größter Abstand',1,10000),pause:IweRules.whole(ui.pause.value,'Mindestpause',0,9999)},wrong=problem(v);if(wrong)throw Error(wrong);return v;}
 function preview(){ui.fixed.hidden=ui.mode.value!=='Fixed';ui.random.hidden=ui.mode.value!=='Random';try{const v=read();write(ui.effect,explain(v)+(v.mode==='Random'&&v.pause+1>v.minimum?' Die Mindestpause hebt den kleinsten Abstand auf '+(v.pause+1)+' Tage.':''));ui.effect.className='';ui.valid=true;}catch(e){write(ui.effect,e.message);ui.effect.className='error';ui.valid=false;}buttons();}
 function buttons(){ui.save.disabled=!(moon&&IweRules.ready(status)&&ui.valid&&!line.busy);}
 function mount(root){
  const box=el('section',undefined,'panel wide season-form'),live=el('div'),mode=el('select'),interval=IweRules.number(7,1,10000),minimum=IweRules.number(4,1,10000),maximum=IweRules.number(10,1,10000),pause=IweRules.number(3,0,9999),fixed=el('div',undefined,'toolbar'),random=el('div',undefined,'toolbar'),effect=el('p'),message=el('p'),head=el('h2','Blutmondnacht'),bar=el('div',undefined,'toolbar'),preset=el('div',undefined,'toolbar');
  for(const [k,text] of modes){const o=el('option',text);o.value=k;mode.append(o);}message.setAttribute('role','status');effect.setAttribute('role','status');
  const save=button('Plan speichern',async()=>{const v=read();await line.send(message,{action:'moon_configure',target:'IWE_moon',moonMode:v.mode,moonInterval:v.interval,moonMinimum:v.minimum,moonMaximum:v.maximum,moonBreak:v.pause,moonRevision:moon?.revision},()=>{touched=false;});show(status);});
  bar.append(IweRules.field('Modus',mode),save);fixed.append(IweRules.field('Alle',interval,'Abstand zweier Blutmondnächte in Spieltagen'),el('span','Tage'));
  for(const n of [7,14,28])preset.append(button(n+' Tage',()=>{interval.value=n;touched=true;preview();}));fixed.append(...preset.childNodes);
  random.append(IweRules.field('Kleinster Abstand in Tagen',minimum),IweRules.field('Größter Abstand in Tagen',maximum),IweRules.field('Mindestpause in Nächten',pause,'So viele Nächte ohne Blutmond liegen immer dazwischen'));
  mode.onchange=interval.oninput=minimum.oninput=maximum.oninput=pause.oninput=()=>{touched=true;preview();};
  box.append(head,live,bar,fixed,random,effect,message,el('p','IWE bestimmt nur den Tag. Warnung, Himmel, Horden und das Ende am Morgen macht das Spiel. Gezählt werden Spieltage; eine Pause oder ein gestoppter Server verschiebt nichts. Eine laufende Blutmondnacht geht immer normal zu Ende. Warnzeit und Anzahl der Zombies stehen in den Servereinstellungen des Spiels.','muted'));
  root.append(box);ui={head,live,mode,interval,minimum,maximum,pause,fixed,random,effect,message,save,valid:true};touched=false;preview();
 }
 function state(m){
  if(m.active)return 'Blutmond läuft';if(!m.next)return m.waiting?'wartet':'aus';if(m.next===m.day)return m.hour>=m.dusk?'Blutmond beginnt':m.warning>=0&&m.hour>=m.warning?'heute, Warnung ist gegeben':'heute Abend';const n=m.next-m.day;return n===1?'morgen':'in '+n+' Tagen';
 }
 function show(s){
  if(!ui)return;status=s||{};moon=status.data?.moon||null;buttons();
  if(!moon){write(ui.head,'Blutmondnacht: nicht verfügbar');IweDom.update(ui.live,el('p',status.online?'Der laufende Server hat keinen Blutmond-Planer, oder er passt nicht zu dieser Spielversion.':'Server ist offline.','muted'));return;}
  write(ui.head,'Blutmondnacht: '+state(moon));const name=modes.find(m=>m[0]===moon.mode)?.[1]||moon.mode;
  const live=[el('p',moon.explanation),table('moon',['Merkmal','Wert'],[['Modus',name],['Heute','Tag '+moon.day+', '+clock(moon.hour)],['Nächste Blutmondnacht',moon.waiting?'wird nach dieser Nacht bestimmt':moon.next?'Tag '+moon.next:'keine'],['Letzte Blutmondnacht',moon.held?'Tag '+moon.held:'keine bekannt'],['Beginn und Ende',clock(moon.dusk)+' bis '+clock(moon.dawn)+' am nächsten Morgen'],['Vorwarnung',moon.warning<0?'keine':'am selben Tag um '+clock(moon.warning)],['Plan führt',moon.managed?'IWE':'das Spiel']])];
  if(moon.problem)live.push(el('p',moon.problem,'error'));if(moon.enemies===0&&moon.mode!=='Off')live.push(el('p','In den Servereinstellungen ist die Zahl der Blutmond-Zombies 0: Der Mond wird rot, aber es kommt keine Horde.','error'));
  if(moon.forecast.length>1){const d=el('details');d.dataset.key='forecast';d.append(el('summary','Kalender der nächsten Blutmondnächte'),el('p','Tag '+moon.forecast.join(', Tag ')),el('p','Gilt, solange der Plan nicht geändert wird und keine Nacht ausfällt.','muted'));live.push(d);}
  IweDom.update(ui.live,...live);if(!touched){ui.mode.value=moon.mode;ui.interval.value=moon.interval;ui.minimum.value=moon.minimum;ui.maximum.value=moon.maximum;ui.pause.value=moon.break;preview();}
 }
 return {mount,show};
})();
