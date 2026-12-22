function g(o,l){return o.map(n=>{const t=n.rows??[],e=t.filter(r=>l.byId.get(r)?.done).length;return{...n,ids:t,done:e,total:t.length,complete:t.length>0&&e===t.length}})}export{g as r};
