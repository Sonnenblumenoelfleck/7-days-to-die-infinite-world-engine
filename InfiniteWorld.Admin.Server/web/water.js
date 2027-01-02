'use strict';
// Rain, moisture and irrigation: switches, what has fallen in each biome, and the water networks. Nothing here looks at plants one by one.
const IweWater=(()=>{
 const line=IweRules.sender(),number=(v,digits=0)=>Number(v).toLocaleString('de-DE',{minimumFractionDigits:digits,maximumFractionDigits:digits});
 let ui=null,water=null,status={},touched=false;
 function rain(text){const t=String(text).trim().replace(',','.');if(!/^\d{1,2}(\.\d)?$/.test(t)||Number(t)<.1||Number(t)>50)throw Error('Wirksamer Regen: eine Zahl von 0,1 bis 50 mit höchstens einer Nachkommastelle eingeben.');return Number(t);}
 function read(){return {enabled:ui.enabled.checked,drought:ui.drought.checked,use:IweRules.whole(ui.use.value,'Wasserverbrauch',10,500),rain:rain(ui.rain.value)};}
 function check(){try{read();write(ui.wrong,'');ui.valid=true;}catch(e){write(ui.wrong,e.message);ui.valid=false;}ui.save.disabled=!(water&&IweRules.ready(status)&&ui.valid&&!line.busy);}
 function tick(text,help){const i=el('input');i.type='checkbox';const label=el('label');label.title=help;label.append(i,' '+text);return [i,label];}
 function mount(root){
  const box=el('section',undefined,'panel wide season-form'),head=el('h2','Regen und Bewässerung'),live=el('div'),[enabled,l1]=tick('Regen und Bewässerung zählen','Aus: Alle Pflanzen gelten wie bisher als bewässert'),[drought,l2]=tick('Trockenstress','Aus: Trockenheit bremst nur das Wachstum'),use=IweRules.number(100,10,500),amount=el('input'),wrong=el('p',undefined,'error'),message=el('p'),bar=el('div',undefined,'toolbar'),bar2=el('div',undefined,'toolbar');
  amount.inputMode='decimal';amount.size=5;amount.value='3';message.setAttribute('role','status');wrong.setAttribute('role','status');
  const save=button('Regeln speichern',async()=>{const v=read();await line.send(message,{action:'water_configure',target:'IWE_water',waterEnabled:v.enabled,waterDrought:v.drought,waterUse:v.use,waterRain:v.rain,waterRevision:water?.revision},()=>{touched=false;});show(status);});
  bar.append(l1,l2,save);bar2.append(IweRules.field('Wasserverbrauch der Pflanzen in %',use),IweRules.field('Regen zählt ab mm',amount,'1 mm ist ein Liter je Block. Leichter Regen bringt etwa 4, starker 10 mm je Spielstunde'));
  for(const i of [enabled,drought])i.onchange=()=>{touched=true;check();};for(const i of [use,amount])i.oninput=()=>{touched=true;check();};
  box.append(head,bar,bar2,wrong,message,el('p','Im Freien zählt der letzte ausreichende Regen: bis 3 Spieltage volles Wachstum, dann 75 %, ab 4 Tagen 50 %, ab 5 Tagen 25 %. Darunter fällt es nie. Unter einem Dach zählt nur das Wasser im Boden; es kommt von Sprinklern. Regen und Sprinkler werden nicht addiert. Die Regeln wirken nur mit eingeschalteten Jahreszeiten und saisonalem Anbau.','muted'),live);
  root.append(box);ui={head,live,enabled,drought,use,rain:amount,wrong,message,save,valid:true};touched=false;check();
 }
 function show(s){
  if(!ui)return;status=s||{};water=status.data?.water||null;check();
  if(!water){write(ui.head,'Regen und Bewässerung: nicht verfügbar');IweDom.update(ui.live,el('p',status.online?'Der laufende Server hat keine Bewässerung, oder sie passt nicht zu dieser Spielversion.':'Server ist offline.','muted'));return;}
  write(ui.head,'Regen und Bewässerung: '+(water.active?'aktiv':water.enabled?'vorgemerkt':'aus'));const live=[];if(water.problem)live.push(el('p',water.problem,'error'));
  if(water.active){
   live.push(el('h3','Regen'),table('rain',['Biom','Letzter wirksamer Regen','Wasserfaktor im Freien','Letzter bekannter Regen'],water.biomes.map(b=>({...b,key:b.name})),b=>[b.name,b.raining?'es regnet':b.days<1?'vor weniger als einem Tag':'vor '+number(b.days,1)+' Tagen',number(b.factor,2)+' ×',b.hours?number(b.amount,1)+' mm in '+number(b.hours,1)+' h':'keiner seit dem Einschalten']));
   live.push(el('h3','Wassernetze'),el('p',water.networkCount+' Netze · '+water.sprinklers+' Sprinkler · '+number(water.litres)+' von '+number(water.capacity)+' Litern gespeichert · Bodenfeuchte von '+water.soils+' Pflanzen','muted'));
   live.push(water.circuits.length?table('water',['Ort','Zustand'],water.circuits.map(c=>({...c,key:c.x+'/'+c.y+'/'+c.z})),c=>[c.x+' / '+c.y+' / '+c.z,el('span',c.text,c.working?undefined:'error')]):el('p','Keine geladenen Wassernetze.','muted'));
  }
  const d=el('details');d.dataset.key='species';d.append(el('summary','Pflanzenarten'),table('species',['Pflanze','Wächst im Freien in','Volles Wachstum','Am besten','Schaden unter','Wasserbedarf'],water.species.map(p=>({...p,key:p.name})),p=>[p.name,p.biomes,p.range,p.best,p.frost+' °C',number(p.water,1)+' ×']),el('p','In einem geschlossenen Gewächshaus zählt das Biom nicht. Aufbau mit Kapazitäten: kleiner Tank 200 l, großer Tank 2000 l, Regenwassersammler 60 l auf 9 m², Pumpe 120 l/h, Wasserentnahme 60 l/h, Sprinkler 5 × 5 Blöcke.','muted'));live.push(d);
  IweDom.update(ui.live,...live);if(!touched){ui.enabled.checked=water.enabled;ui.drought.checked=water.drought;ui.use.value=water.use;ui.rain.value=String(water.rain).replace('.',',');check();}
 }
 return {mount,show};
})();
