'use strict';
// Extreme weather: one form per event, what is running, and what has been. The server decides and answers; this page only shows and asks.
const IweWeather=(()=>{
 const line=IweRules.sender(),seasons=['Frühling','Sommer','Herbst','Winter'],biomes=['Kiefernwald','Wüste','Schnee','Ödland','Verbrannter Wald'];
 let ui=null,data=null,status={},chosen=null,touched=false;
 const when=t=>'Tag '+(Math.floor(t/24000)+1)+', '+String(Math.floor(t%24000/1000)).padStart(2,'0')+':'+String(Math.floor(t%1000*.06)).padStart(2,'0')+' Uhr',span=t=>t>=48000?(t/24000).toLocaleString('de-DE',{maximumFractionDigits:1})+' Tagen':(t/1000).toLocaleString('de-DE',{maximumFractionDigits:1})+' Stunden';
 const list=(mask,names)=>names.filter((n,i)=>mask>>i&1).join(', '),percent=v=>v<0?'unverändert':v+' %',degrees=v=>v===0?'unverändert':(v>0?'+':'−')+Math.abs(v)+' °C',current=()=>data?.events.find(e=>e.id===chosen)||null,running=id=>data?.running.find(r=>r.id===id)||null;
 function checks(names,title){const box=el('fieldset'),inputs=[];box.append(el('legend',title));for(const n of names){const i=el('input'),l=el('label');i.type='checkbox';i.onchange=()=>{touched=true;check();};l.append(i,' '+n);inputs.push(i);box.append(l,' ');}return {box,get mask(){return inputs.reduce((m,i,k)=>m+(i.checked?1<<k:0),0);},set mask(m){inputs.forEach((i,k)=>{i.checked=Boolean(m>>k&1);});}};}
 // Empty means: this event leaves the value to the other weather.
 const optional=(text,name,max)=>String(text).trim()===''?-1:IweRules.whole(text,name,0,max);
 function signed(text){const t=String(text).trim().replace('−','-');if(!/^[+-]?\d{1,2}$/.test(t)||Math.abs(Number(t))>25)throw Error('Temperatur: eine ganze Zahl von -25 bis 25 eingeben.');return Number(t);}
 function read(){
  const n=IweRules.whole,v={enabled:ui.enabled.checked,every:n(ui.every.value,'Häufigkeit',1,1000),shortest:n(ui.shortest.value,'Kürzeste Dauer',1,720),longest:n(ui.longest.value,'Längste Dauer',1,720),pause:n(ui.pause.value,'Mindestpause',1,24000),intensity:n(ui.intensity.value,'Stärke',25,150),seasons:ui.seasons.mask,biomes:ui.biomes.mask,temperature:signed(ui.temperature.value),rain:optional(ui.rain.value,'Niederschlag',100),fog:optional(ui.fog.value,'Nebel',60),wind:optional(ui.wind.value,'Wind',100),storm:ui.storm.checked};
  if(v.shortest>v.longest)throw Error('Die kürzeste Dauer ('+v.shortest+') ist länger als die längste ('+v.longest+').');if(!v.seasons)throw Error('Mindestens eine Jahreszeit wählen.');if(!v.biomes)throw Error('Mindestens ein Biom wählen.');return v;
 }
 function check(){
  let text='';try{read();}catch(e){text=e.message;}write(ui.wrong,text);const ready=Boolean(data&&current()&&IweRules.ready(status)&&!line.busy);ui.save.disabled=!ready||Boolean(text);ui.start.disabled=!ready||!data.active||Boolean(running(chosen));ui.end.disabled=!ready||!data.active||!running(chosen);
 }
 function fill(){const e=current();if(!e)return;touched=false;ui.enabled.checked=e.enabled;for(const k of ['every','shortest','longest','pause','intensity','temperature'])ui[k].value=e[k];for(const k of ['rain','fog','wind'])ui[k].value=e[k]<0?'':e[k];ui.seasons.mask=e.seasons;ui.biomes.mask=e.biomes;ui.storm.checked=e.storm;ui.stormLabel.hidden=!e.stormPossible;write(ui.title,e.name);write(ui.effect,e.effect+(e.wide?' Kommt in alle gewählten Biome zugleich.':' Kommt jeweils in eines der gewählten Biome.'));check();}
 function choose(id){chosen=id;write(ui.message,'');fill();ui.form.hidden=false;show(status);}
 function mount(root){
  const box=el('section',undefined,'panel wide season-form'),head=el('h2','Extremwetter'),live=el('div'),form=el('div'),title=el('h3'),effect=el('p'),wrong=el('p',undefined,'error'),message=el('p'),enabled=el('input'),on=el('label'),storm=el('input'),stormLabel=el('label'),n=IweRules.number,f=IweRules.field;
  ui={head,live,form,title,effect,wrong,message,enabled,storm,stormLabel,every:n(14,1,1000),shortest:n(1,1,720),longest:n(1,1,720),pause:n(1,1,24000),intensity:n(100,25,150),temperature:n(0,-25,25),rain:n('',0,100),fog:n('',0,60),wind:n('',0,100),hours:n('',1,720),seasons:checks(seasons,'Jahreszeiten'),biomes:checks(biomes,'Biome')};
  for(const i of [enabled,storm]){i.type='checkbox';i.onchange=()=>{touched=true;check();};}on.append(enabled,' Kann von selbst auftreten');stormLabel.append(storm,' Mit einem Sturm des Spiels beginnen (Vorwarnung, Schaden im Freien, Schutz unter einem Dach)');
  for(const k of ['every','shortest','longest','pause','intensity','temperature','rain','fog','wind'])ui[k].oninput=()=>{touched=true;check();};for(const k of ['rain','fog','wind'])ui[k].placeholder='frei';ui.hours.placeholder='zufällig';message.setAttribute('role','status');wrong.setAttribute('role','status');
  const target=()=>({target:'IWE_weather',weatherEvent:chosen});
  ui.save=button('Ereignis speichern',async()=>{const v=read(),o={action:'weather_configure',...target(),weatherRevision:data?.revision};for(const k of Object.keys(v))o['weather'+k[0].toUpperCase()+k.slice(1)]=v[k];await line.send(message,o,()=>{touched=false;});show(status);});
  ui.start=button('Jetzt starten',async()=>{let hours=0;try{hours=String(ui.hours.value).trim()===''?0:IweRules.whole(ui.hours.value,'Dauer',1,720);}catch(e){write(message,e.message);return;}await line.send(message,{action:'weather_start',...target(),weatherHours:hours});show(status);});
  ui.end=button('Beenden',async()=>{await line.send(message,{action:'weather_end',...target()});show(status);});
  const row=(...c)=>{const b=el('div',undefined,'toolbar');b.append(...c);return b;};
  form.append(title,effect,row(on,f('Im Mittel alle … Tage',ui.every,'Mittlere Wartezeit nach der Pause')),row(f('Dauer von (Stunden)',ui.shortest),f('bis',ui.longest),f('Mindestpause (Stunden)',ui.pause),f('Stärke in %',ui.intensity,'100 % sind die Werte unten')),ui.seasons.box,ui.biomes.box,row(f('Temperatur ± °C',ui.temperature),f('Niederschlag %',ui.rain,'Leer: das übrige Wetter entscheidet'),f('Nebel %',ui.fog,'Höchstens 60'),f('Wind %',ui.wind)),stormLabel,wrong,row(ui.save),row(ui.start,f('Dauer in Stunden',ui.hours),ui.end),message,el('p','Starten und Beenden nutzt die gespeicherten Werte. Ein Ereignis kommt und geht allmählich, höchstens zwei Spielstunden lang.','muted'));form.hidden=true;
  box.append(head,live,form);root.append(box);touched=false;
 }
 function show(s){
  if(!ui)return;status=s||{};data=status.data?.weather||null;
  if(!data){write(ui.head,'Extremwetter: nicht verfügbar');ui.form.hidden=true;IweDom.update(ui.live,el('p',status.online?'Der laufende Server hat kein Extremwetter, oder es passt nicht zu dieser Spielversion.':'Server ist offline.','muted'));return;}
  write(ui.head,'Extremwetter: '+(!data.active?'wartet auf die Jahreszeiten':data.running.length?data.running.map(r=>r.name).join(', '):'zurzeit keins'));const live=[];if(data.problem)live.push(el('p',data.problem,'error'));if(!data.active)live.push(el('p','Extremwetter wirkt nur mit eingeschalteten Jahreszeiten. Einstellen geht schon jetzt.','muted'));
  if(data.running.length)live.push(el('h3','Läuft gerade'),table('running',['Ereignis','Wo','Beginn','Voraussichtliches Ende','Stärke jetzt'],data.running.map(r=>({...r,key:r.id})),r=>[r.name,list(r.biomes,biomes),when(r.begin),when(r.end)+' (in '+span(Math.max(0,r.end-data.now))+')',Math.round(r.strength*100)+' %']));
  live.push(el('h3','Ereignisse'),table('events',['Ereignis','Von selbst','Nächste mögliche Auslösung','Wirkung',''],data.events.map(e=>({...e,key:e.id})),e=>[e.name,e.enabled?'im Mittel alle '+e.every+' Tage':'aus',running(e.id)?'läuft':!e.enabled?'–':!data.active?'nach dem Einschalten der Jahreszeiten':(e.next?when(e.next):'wird bestimmt')+(e.waiting?' ('+e.waiting+')':''),'Temperatur '+degrees(e.temperature)+', Regen/Schnee '+percent(e.rain)+', Nebel '+percent(e.fog)+', Wind '+percent(e.wind),button(e.id===chosen?'gewählt':'Einstellen',()=>choose(e.id))]));
  const d=el('details');d.dataset.key='past';d.append(el('summary','Verlauf'),data.past.length?table('past',['Ereignis','Wo','Beginn','Ende','Auslöser'],data.past.map(p=>({...p,key:p.id+p.begin})),p=>[p.name,list(p.biomes,biomes),when(p.begin),when(p.end),(p.admin?'Administrator':'von selbst')+(p.cut?', vorzeitig beendet':'')]):el('p','Noch keine.','muted'));live.push(d);
  IweDom.update(ui.live,...live);if(chosen&&!touched)fill();else check();
 }
 return {mount,show};
})();
