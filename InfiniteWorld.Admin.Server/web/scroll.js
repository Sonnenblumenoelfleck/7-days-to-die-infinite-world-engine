'use strict';
// Restore synchronously around unavoidable table replacement. There is no
// delayed scroll writer that could race a user's next wheel/pointer action.
window.IweScroll={capture(root){return [...root.querySelectorAll('.panel,.log,[data-scroll-key]')].map((node,i)=>({key:node.dataset.scrollKey||String(i),x:node.scrollLeft,y:node.scrollTop}));},restore(root,saved){const nodes=[...root.querySelectorAll('.panel,.log,[data-scroll-key]')];for(const row of saved){const node=nodes.find((n,i)=>(n.dataset.scrollKey||String(i))===row.key);if(node){node.scrollLeft=row.x;node.scrollTop=row.y;}}},replace(root,fn){const saved=this.capture(root);fn();this.restore(root,saved);}};
