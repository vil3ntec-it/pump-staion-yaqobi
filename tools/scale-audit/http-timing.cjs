// Preload only in the disposable loopback test. Keep no URLs, headers or bodies.
const fs = require('node:fs');
const path = require('node:path');
const routes = new Map(['/api/pump','/api/pump/device/bind','/api/sync/v1/push','/api/sync/v1/pull','/api/pump/me']
  .map(p=>[p,{samples:[],errors:0}]));
const original = globalThis.fetch;
globalThis.fetch = async function(input, ...rest){
  const url = new URL(typeof input === 'string' ? input : input.url ?? input);
  const route = url.hostname === '127.0.0.1' && routes.get(url.pathname);
  if(!route) return original(input, ...rest);
  const t = performance.now();
  try {
    const response = await original(input, ...rest);
    if(!response.ok) route.errors++;
    return response;
  } catch(error) {
    route.errors++;
    throw error;
  } finally {
    route.samples.push(performance.now() - t);
  }
};
process.on('exit',()=>{
  const results=[];
  for(const [route,{samples,errors}] of routes){
    if(!samples.length) continue;
    const a=samples.sort((x,y)=>x-y);
    const q=p=>+a[Math.ceil(a.length*p)-1].toFixed(3);
    results.push({route,n:a.length,errors,avg:+(a.reduce((s,v)=>s+v,0)/a.length).toFixed(3),
      p50:q(.50),p95:q(.95),p99:q(.99),max:q(1)});
  }
  if(results.length) fs.appendFileSync(path.join(process.env.PUMP_TEST_METRICS,'http.ndjson'),JSON.stringify(results)+'\n');
});
