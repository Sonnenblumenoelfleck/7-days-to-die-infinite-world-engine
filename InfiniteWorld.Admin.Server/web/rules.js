'use strict';
// Common part of the pages that send rules to the running world: one request at a time, and the answer of the server is shown, not assumed.
const IweRules=(()=>{
 const ready=status=>Boolean(status?.online)&&status.data?.phase==='world_ready'&&!status.simulation;
 function sender(){
  let busy=false;
  return {get busy(){return busy;},async send(out,body,done){
   if(busy)return;busy=true;write(out,'Wird an den Server gesendet …');
   try{const r=await api('actions',{confirmed:true,...body});
    for(let i=0;i<22;i++){await new Promise(resolve=>setTimeout(resolve,500));const result=await api('actions/'+r.id);if(result.status!=='pending'){write(out,(result.success?'':'Nicht angewendet: ')+result.message);if(result.success)done?.();return;}}
    write(out,'Keine Bestätigung vom Server. Zustand oben prüfen, bevor du es wiederholst.');}
   catch(e){write(out,'Nicht gesendet: '+e.message);}finally{busy=false;}}};
 }
 // Whole numbers only. What the user typed is never changed; a wrong value is named instead.
 function whole(text,name,min,max){const t=String(text).trim();if(!/^\d{1,9}$/.test(t)||Number(t)<min||Number(t)>max)throw Error(name+': eine ganze Zahl von '+min+' bis '+max+' eingeben.');return Number(t);}
 function field(text,input,help){const label=el('label',text+' ');if(help)label.title=help;label.append(input);return label;}
 function number(value,min,max){const i=el('input');i.type='number';i.min=min;i.max=max;i.step=1;i.value=value;return i;}
 return {ready,sender,whole,field,number};
})();
