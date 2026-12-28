'use strict';
// Optional seasons. The server decides; this page shows its state and sends requests that are applied without a restart.
const IweSeasons=(()=>{
 const names={Spring:'Frühling',Summer:'Sommer',Autumn:'Herbst',Winter:'Winter'},states={Active:'AKTIV',Off:'AUS – normales Klima',Faulted:'ABGESCHALTET NACH FEHLER – normales Klima',NotStarted:'startet',Stopped:'beendet'},presets=[14,28,56,112];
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
  root.append(form);ui={state,detail,problem,enabled,length,custom,message,save,reset,resync};touched=false;custom.hidden=true;
 }
 function show(status){
  if(!ui)return;server=status||{};current=server.data?.seasons||null;const ok=ready();for(const k of ['save','reset','resync'])ui[k].disabled=!ok;
  if(!current){ui.state.textContent='Jahreszeiten: nicht verfügbar';ui.detail.textContent=server.online?'Der laufende Server hat kein Jahreszeiten-Modul.':'Server ist offline. Einstellungen lassen sich nur bei laufender Welt ändern.';ui.problem.textContent='';return;}
  ui.state.textContent='Jahreszeiten: '+(states[current.state]||current.state);ui.detail.textContent=(current.enabled?'':'Angehalten bei: ')+names[current.season]+' · Tag '+current.dayOfCycle+' von '+current.cycleDays+' · Jahreszeit '+percent(current.seasonProgress)+' · Zyklus '+percent(current.progress)+(server.online?'':' · letzter bekannter Stand');ui.problem.textContent=current.problem||'';
  if(!touched){ui.enabled.checked=current.enabled;const known=presets.includes(current.cycleDays);ui.length.value=known?String(current.cycleDays):'custom';ui.custom.value=current.cycleDays;ui.custom.hidden=known;}
 }
 async function send(action,fields){
  if(!ready())return;busy=true;ui.save.disabled=true;ui.message.textContent='Wird an den Server gesendet …';
  try{const r=await api('actions',{action,target:'IWE_seasons',seasonRevision:current.revision,confirmed:true,...fields});for(let i=0;i<22;i++){await new Promise(resolve=>setTimeout(resolve,500));const result=await api('actions/'+r.id);if(result.status!=='pending'){ui.message.textContent=(result.success?'':'Nicht angewendet: ')+result.message;if(result.success)touched=false;return;}}ui.message.textContent='Keine Bestätigung vom Server. Zustand oben prüfen, bevor du es wiederholst.';}
  catch(e){ui.message.textContent=e.message;}finally{busy=false;}
 }
 return {mount,show};
})();
