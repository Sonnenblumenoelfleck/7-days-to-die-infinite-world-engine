'use strict';
// Updates a page in place. A page describes what it wants to show; only what differs is written to the document. Elements keep their identity, and with
// it scroll position, focus, selection and running gestures. Nothing here reads or writes a scroll position during an update.
window.IweDom=(()=>{
 const own=node=>node.nodeType===1&&node.hasAttribute('data-own');
 const key=node=>node.nodeType===1?node.getAttribute('data-key'):null;
 const same=(a,b)=>a.nodeType===b.nodeType&&a.nodeName===b.nodeName&&key(a)===key(b)&&(a.type||'')===(b.type||'');
 const handlers=['onclick','onchange','oninput','onsubmit','_draw'];
 function attributes(live,next){
  for(const a of [...live.attributes])if(!next.hasAttribute(a.name)&&a.name!=='open')live.removeAttribute(a.name);
  for(const a of next.attributes)if(live.getAttribute(a.name)!==a.value)live.setAttribute(a.name,a.value);
 }
 function node(live,next){
  if(live.nodeType!==1){if(live.data!==next.data)live.data=next.data;return;}
  // A widget that looks after itself, for example a map. It gets its new data and is otherwise left alone.
  if(own(live)){if(next._draw)live._update?.(next);return;}
  attributes(live,next);for(const h of handlers)if(live[h]!==next[h])live[h]=next[h]??null;
  if('disabled' in live&&live.disabled!==next.disabled)live.disabled=next.disabled;
  children(live,[...next.childNodes]);
 }
 function children(parent,wanted){
  const keyed=new Map();for(const c of parent.childNodes){const k=key(c);if(k!==null)keyed.set(k,c);}
  let at=parent.firstChild;
  for(const next of wanted){
   const k=key(next);let live=k===null?at:keyed.get(k);
   if(k===null)while(live&&key(live)!==null&&!same(live,next))live=live.nextSibling;
   if(live&&live.parentNode===parent&&same(live,next)){
    if(live===at)at=at.nextSibling;
    // Moving an element makes the browser forget its scroll position, so what stands between is removed first, if it is no longer wanted.
    else{const names=new Set(wanted.map(key));while(at&&at!==live&&!(key(at)!==null&&names.has(key(at)))){const gone=at;at=at.nextSibling;gone.remove();}if(at===live)at=at.nextSibling;else parent.insertBefore(live,at);}
    node(live,next);
   }else{parent.insertBefore(next,at);}
  }
  while(at){const gone=at;at=at.nextSibling;gone.remove();}
 }
 return {update(root,...wanted){children(root,wanted.flat().filter(Boolean));}};
})();
