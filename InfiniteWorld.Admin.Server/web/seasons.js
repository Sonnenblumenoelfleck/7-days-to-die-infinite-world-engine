'use strict';
// Optional seasons. The server decides; this page shows its state and sends requests that are applied without a restart.
const IweSeasons=(()=>{
 const names={Spring:'Frühling',Summer:'Sommer',Autumn:'Herbst',Winter:'Winter'},states={Active:'AKTIV',Off:'AUS – normales Klima',Faulted:'ABGESCHALTET NACH FEHLER – normales Klima',NotStarted:'startet',Stopped:'beendet'},presets=[14,28,56,112];
 let farmUi=null,farm=null,farmTouched=false,climateUi=null,climate=null,climateTouched=false;
 let ui=null,current=null,server={},touched=false,busy=false;
 const percent=v=>(v*100).toFixed(1).replace('.',',')+' %';
 const ready=()=>Boolean(current)&&!busy&&Boolean(server.online)&&server.data?.phase==='world_ready'&&!server.simulation;
 function mount(root){
  const form=el('div',undefined,'panel wide season-form'),state=el('h2','Jahreszeiten'),detail=el('p','','muted'),problem=el('p','','error'),enabled=el('input'),length=el('select'),custom=el('input'),message=el('p','');enabled.type='checkbox';custom.type='number';custom.min=4;custom.max=1000;custom.step=1;custom.value=28;custom.title='Eigene Zykluslänge in Spieltagen, 4 bis 1000';message.setAttribute('role','status');
  for(const n of presets){const o=el('option',n+' Tage ('+(n/4).toString().replace('.',',')+' je Jahreszeit)');o.value=n;length.append(o);}const own=el('option','Eigene Länge');own.value='custom';length.append(own);length.value='28';
  const save=button('Speichern und anwenden',()=>send('season_configure',{seasonsEnabled:enabled.checked,seasonDays:length.value==='custom'?Number(custom.value):Number(length.value)}));
  enabled.onchange=length.onchange=custom.oninput=()=>{touched=true;custom.hidden=length.value!=='custom';};
  const twice=(text,action,question)=>{const b=button(text,()=>{if(b.dataset.armed!=='1'){b.dataset.armed='1';b.textContent=question;setTimeout(()=>{b.dataset.armed='';b.textContent=text;},5000);return;}b.dataset.armed='';b.textContent=text;send(action,{});});return b;};
  const reset=twice('Fortschritt zurücksetzen','season_reset','Wirklich auf den ersten Frühlingstag setzen?'),resync=twice('Mit Weltzeit abgleichen','season_resync','Wirklich? Die Jahreszeit kann springen.');
  const on=el('label','Jahreszeiten aktivieren '),len=el('label','Länge eines Zyklus ');on.append(enabled);len.append(length,custom);const bar=el('div',undefined,'toolbar'),more=el('div',undefined,'toolbar');bar.append(on,len,save);more.append(reset,resync);
  form.append(state,detail,problem,bar,more,message,el('p','Änderungen wirken im laufenden Spiel ohne Neustart. Ausschalten stellt das normale Klima wieder her und hält den Fortschritt an; beim Einschalten geht es dort weiter. Eine andere Länge behält den Punkt im Jahr bei. Blöcke und Spielstand werden nicht verändert.','muted'),el('p','Welche Wetterwerte das Spiel übernimmt, ist im Spiel noch nicht bestätigt. Die Client-Diagnose nennt die verbundenen Werte.','muted'));
  root.append(form);ui={state,detail,problem,enabled,length,custom,message,save,reset,resync};touched=false;custom.hidden=true;mountFarm(root);mountClimate(root);
 }
 function show(status){
  if(!ui)return;showFarm(status||{});showClimate(status||{});server=status||{};current=server.data?.seasons||null;const ok=ready();for(const k of ['save','reset','resync'])ui[k].disabled=!ok;
  if(!current){ui.state.textContent='Jahreszeiten: nicht verfügbar';ui.detail.textContent=server.online?'Der laufende Server hat kein Jahreszeiten-Modul.':'Server ist offline. Einstellungen lassen sich nur bei laufender Welt ändern.';ui.problem.textContent='';return;}
  ui.state.textContent='Jahreszeiten: '+(states[current.state]||current.state);ui.detail.textContent=(current.enabled?'':'Angehalten bei: ')+names[current.season]+' · Tag '+current.dayOfCycle+' von '+current.cycleDays+' · Jahreszeit '+percent(current.seasonProgress)+' · noch '+left(current)+' bis '+names[order[(order.indexOf(current.season)+1)%4]]+' · Jahr '+percent(current.progress)+(server.online?'':' · letzter bekannter Stand');ui.problem.textContent=current.problem||'';
  if(!touched){ui.enabled.checked=current.enabled;const known=presets.includes(current.cycleDays);ui.length.value=known?String(current.cycleDays):'custom';ui.custom.value=current.cycleDays;ui.custom.hidden=known;}
 }
 const order=['Spring','Summer','Autumn','Winter'];
 const left=c=>{const d=c.cycleDays/4*(1-c.seasonProgress);return d<1?Math.max(1,Math.round(d*24))+' Std.':d.toFixed(1).replace('.',',')+' Tage';};
 const degrees=v=>v.toFixed(1).replace('.',',').replace('-','−')+' °C';
 const options=[['enabled','Saisonaler Anbau','Pflanzen wachsen nach Jahreszeit, Temperatur und Biom'],['forestOnly','Nur passende Biome','Feldfrüchte wachsen im Freien nur im Kiefernwald; Pilze auch im verbrannten Wald und Ödland, Yucca und Aloe in der Wüste, Schneebeeren im Schnee'],['winterRest','Winterruhe','Im Winter wächst im Freien nichts'],['frostDamage','Frostschaden','Langer oder harter Frost schwächt Pflanzen je nach Art und lässt sie am Ende erfrieren; kurze Kälte kostet nur Zeit']];
 function mountFarm(root){
  const form=el('div',undefined,'panel wide season-form'),state=el('h2','Anbau und Gewächshäuser'),detail=el('p','','muted'),problem=el('p','','error'),bar=el('div',undefined,'toolbar'),message=el('p',''),boxes={},speed=el('input'),view=el('div');message.setAttribute('role','status');
  for(const [k,text,help] of options){const label=el('label',text+' '),box=el('input');box.type='checkbox';box.onchange=()=>{farmTouched=true;};label.title=help;label.append(box);boxes[k]=box;bar.append(label);}
  speed.type='number';speed.min=25;speed.max=400;speed.step=5;speed.value=100;speed.oninput=()=>{farmTouched=true;};const label=el('label','Geschwindigkeit in % ');label.title='100 ist das Wachstum des Spiels';label.append(speed);
  const save=button('Anbauregeln anwenden',()=>send('farm_configure',{farmEnabled:boxes.enabled.checked,farmForestOnly:boxes.forestOnly.checked,farmWinterRest:boxes.winterRest.checked,farmFrostDamage:boxes.frostDamage.checked,farmSpeed:Number(speed.value)},{target:'IWE_farming',farmRevision:farm?.revision},message));bar.append(label,save);
  form.append(state,detail,problem,bar,message,view,el('p','Diese Regeln gelten für alle Spieler. Sie wirken nur bei aktiven Jahreszeiten. Es wird nie eine Pflanze entfernt; ohne die Regeln wächst alles wieder wie im Spiel. Ob der Hinweis beim Ansehen einer Pflanze erscheint, stellt jeder Spieler im Spiel selbst ein (Strg+F7).','muted'));root.append(form);farmUi={state,detail,problem,boxes,speed,save,message,view};farmTouched=false;
 }
 const extras=[['light','Pflanzenlicht','Sonne, Lampen und Pflanzenlampen bestimmen mit der Temperatur das Wachstum; gewöhnliche Lampen geben ein Viertel des Sonnenlichts. Braucht den saisonalen Anbau'],['networks','Heiz- und Luftnetze','Rohre, Heizkessel, Pumpen, Ventile, Heizkörper, Schächte und Thermostate wirken; auch Lagerfeuer und Schmieden heizen geschlossene Räume'],['survival','Körpertemperatur','Kälte, Hitze, Wind, Nässe, Kleidung und geheizte Räume wirken auf die Spieler']];
 function mountClimate(root){
  const form=el('div',undefined,'panel wide season-form'),state=el('h2','Heizung, Pflanzenlicht und Körpertemperatur'),detail=el('p','','muted'),problem=el('p','','error'),bar=el('div',undefined,'toolbar'),message=el('p',''),boxes={},view=el('div');message.setAttribute('role','status');
  for(const [k,text,help] of extras){const label=el('label',text+' '),box=el('input');box.type='checkbox';box.onchange=()=>{climateTouched=true;};label.title=help;label.append(box);boxes[k]=box;bar.append(label);}
  const save=button('Klimaregeln anwenden',()=>send('climate_configure',{climateLight:boxes.light.checked,climateNetworks:boxes.networks.checked,climateSurvival:boxes.survival.checked},{target:'IWE_climate',climateRevision:climate?.revision},message));bar.append(save);
  form.append(state,detail,problem,bar,message,view,el('p','Alle drei sind einzeln schaltbar und wirken nur bei aktiven Jahreszeiten. Ausgeschaltet verhält sich alles wie im Spiel; gesetzte Blöcke, Thermostate und Ventile bleiben erhalten.','muted'));root.append(form);climateUi={state,detail,problem,boxes,save,message,view};climateTouched=false;
 }
 function showClimate(status){
  if(!climateUi)return;climate=status.data?.climate||null;climateUi.save.disabled=!(climate?.connected&&!busy&&status.online&&status.data?.phase==='world_ready'&&!status.simulation);
  if(!climate||!climate.connected){climateUi.state.textContent='Heizung, Pflanzenlicht und Körpertemperatur: nicht verfügbar';climateUi.detail.textContent=climate?'Nicht verbunden oder nach einem Fehler abgeschaltet.':status.online?'Der laufende Server hat dieses Modul nicht.':'Server ist offline.';climateUi.problem.textContent=climate?.problem||'';climateUi.view.replaceChildren();return;}
  const any=climate.light||climate.networks||climate.survival;climateUi.state.textContent='Heizung, Pflanzenlicht und Körpertemperatur: '+(climate.active?'AKTIV':any?'WARTET – Jahreszeiten sind aus':'AUS – wie im Spiel');climateUi.detail.textContent=climate.networkCount+' Netze · '+climate.lamps+' Lampen an Pflanzen · '+climate.bodies.length+' Spieler';climateUi.problem.textContent=climate.problem||'';
  if(!climateTouched)for(const [k] of extras)climateUi.boxes[k].checked=climate[k];const parts=[];
  if(climate.circuits.length)parts.push(rows('Heiz- und Luftnetze'+(climate.networkCount>climate.circuits.length?' (die ersten '+climate.circuits.length+')':''),['Ort','Zustand'],climate.circuits.map(n=>[n.x+' / '+n.y+' / '+n.z,n.text])));
  if(climate.bodies.length)parts.push(rows('Spieler',['Name','Zustand','Gefühlt','Nässe','Unterkühlung','Überhitzung'],climate.bodies.map(b=>[b.name,b.state,degrees(b.felt),percent(b.wet),percent(b.cold),percent(b.heat)])));climateUi.view.replaceChildren(...parts);
 }
 function rows(title,head,body){const box=el('div'),t=el('table'),h=el('tr');box.append(el('h3',title));for(const c of head)h.append(el('th',c));t.append(h);for(const r of body){const line=el('tr');for(const c of r)line.append(el('td',c??'—'));t.append(line);}const scroll=el('div',undefined,'table');scroll.append(t);box.append(scroll);return box;}
 function showFarm(status){
  if(!farmUi)return;farm=status.data?.farming||null;const ok=Boolean(farm?.connected)&&!busy&&Boolean(status.online)&&status.data?.phase==='world_ready'&&!status.simulation;farmUi.save.disabled=!ok;
  if(!farm||!farm.connected){farmUi.state.textContent='Anbau und Gewächshäuser: nicht verfügbar';farmUi.detail.textContent=farm?'Die Anbauregeln passen nicht zu dieser Spielversion.':status.online?'Der laufende Server hat kein Anbau-Modul.':'Server ist offline.';farmUi.problem.textContent=farm?.problem||'';farmUi.view.replaceChildren();return;}
  farmUi.state.textContent='Anbau und Gewächshäuser: '+(farm.active?'AKTIV':farm.enabled?'WARTET – Jahreszeiten sind aus':'AUS – Wachstum wie im Spiel');farmUi.detail.textContent=farm.plants+' Pflanzen unter den Regeln · '+farm.roomCount+' bekannte Räume';farmUi.problem.textContent=farm.problem||'';
  if(!farmTouched){for(const [k] of options)farmUi.boxes[k].checked=farm[k];farmUi.speed.value=farm.speed;}
  const parts=[];if(farm.biomes.length)parts.push(rows('Klima und Wachstum von Feldfrüchten im Freien',['Biom','Jetzt','Wachstum im Tagesmittel','Grund'],farm.biomes.map(b=>[b.name,degrees(b.temperature),percent(b.growth),b.reason])));
  if(farm.causes.length)parts.push(rows('Zustand der Pflanzen',['Grund','Anzahl'],farm.causes.map(c=>[c.text,String(c.count)])));
  if(farm.rooms.length)parts.push(rows('Gewächshäuser und Räume mit Pflanzen'+(farm.roomCount>farm.rooms.length?' (die ersten '+farm.rooms.length+')':''),['Ort','Zustand','Innen','Außen','Geräte','Blöcke'],farm.rooms.map(r=>[r.x+' / '+r.y+' / '+r.z,r.text,r.usable?degrees(r.inside):null,degrees(r.outside),r.devices,String(r.cells)])));
  farmUi.view.replaceChildren(...parts);
 }
 async function send(action,fields,other,note){
  const out=note||ui.message,base=other||{target:'IWE_seasons',seasonRevision:current?.revision};
  if(busy||!server.online||(!other&&!ready()))return;busy=true;ui.save.disabled=farmUi.save.disabled=climateUi.save.disabled=true;out.textContent='Wird an den Server gesendet …';
  try{const r=await api('actions',{action,...base,confirmed:true,...fields});for(let i=0;i<22;i++){await new Promise(resolve=>setTimeout(resolve,500));const result=await api('actions/'+r.id);if(result.status!=='pending'){out.textContent=(result.success?'':'Nicht angewendet: ')+result.message;if(result.success){if(other)other.target==='IWE_climate'?climateTouched=false:farmTouched=false;else touched=false;}return;}}out.textContent='Keine Bestätigung vom Server. Zustand oben prüfen, bevor du es wiederholst.';}
  catch(e){out.textContent=e.message;}finally{busy=false;}
 }
 return {mount,show};
})();
