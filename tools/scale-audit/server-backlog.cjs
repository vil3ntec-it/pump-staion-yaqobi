// Invoked by server.ps1 -Backlog in a fresh, local, test-only cluster.
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const { randomUUID } = require('node:crypto');
const { createRequire } = require('node:module');
const load = createRequire(path.join(process.cwd(), 'package.json'));
const { Client } = load('pg');
const expected = process.env.PUMP_FRESH_CLUSTER;
const connectionString = process.env.TEST_DATABASE_URL;
assert.equal(process.env.NODE_ENV, 'test');
assert.match(connectionString, /^postgresql:\/\/pumpqa:[a-f0-9]{32}@127\.0\.0\.1:5\d{4}\/pump_test$/);
assert.equal(connectionString, process.env.DATABASE_URL);
assert.match(path.basename(path.dirname(expected)), /^station-pg-/);
const log = data => fs.appendFileSync(path.join(path.dirname(expected),'summary.ndjson'), JSON.stringify({
  ...data, rss: process.memoryUsage().rss, peakKiB:process.resourceUsage().maxRSS,
  cpuSec: (process.cpuUsage().user + process.cpuUsage().system)/1e6
})+'\n');
function stats(a) {
  const s=a.slice().sort((x,y)=>x-y);
  const q=p=>+s[Math.ceil(p*s.length)-1].toFixed(3);
  return {n:s.length,avg:+(s.reduce((a,b)=>a+b,0)/s.length).toFixed(3),p50:q(.5),p95:q(.95),p99:q(.99),max:q(1)};
}
async function run(){
  const pg = new Client({connectionString});
  await pg.connect();
  try {
    const dir=(await pg.query('SHOW data_directory')).rows[0].data_directory;
    assert.equal(path.resolve(dir),path.resolve(expected));
    const tables=await pg.query("SELECT count(*) FROM information_schema.tables WHERE table_schema='public'");
    assert.equal(Number(tables.rows[0].count),0);
  } finally { await pg.end(); }
  const h=load('./test/helpers');
  const headers={'x-app-id':'tohid-pump-app','x-app-version':'3.1.311','x-app-platform':'windows'};
  const total=300000;
  await h.start();
  try {
    const user=await h.newUser('synthetic station','pump');
    const auth={token:user.accessToken,headers};
    assert.equal((await h.post('/api/pump',{name:'Synthetic',code:'qa-sync'},auth)).status,201);
    const bind=await h.post('/api/pump/device/bind',{device:{uid:'qa-'+randomUUID(), name:'Synthetic',platform:'windows'}},auth);
    assert.ok(bind.body.deviceToken);
    const device={token:bind.body.deviceToken,headers};
    const start=performance.now(), pushes=[],pulls=[];
    let replayed=0;
    for(let base=0;base<total;base+=200){
      const body={device_id:'qa-push',schema_version:1,queued:total-base,ops:Array.from({length:200},(_,j)=>{
        const i=base+j;
        return {op_id:randomUUID(),row_id:'RETAIL'+String(i).padStart(12,'0'),type:'insert',table:'RetailRow',
          ts:Date.now(),fields:{Name:'station'+i,Liters:'10.125',PricePerLiter:'60.0',DateKey:14050101+Math.floor(i/10000),Fuel:i%2+1}};
      })};
      const t=performance.now();
      const sent=await h.post('/api/sync/v1/push',body,device);
      pushes.push(performance.now()-t);
      assert.equal(sent.status,200);
      assert.equal(sent.body.applied,200);
      if(base%20000===0){
        const retry=await h.post('/api/sync/v1/push',body,device);
        assert.equal(retry.status,200);
        assert.equal(retry.body.applied,0);
        assert.equal(retry.body.results.filter(r=>r.status==='duplicate').length,200);
        replayed+=200;
        log({pushed:base+200,replayed,seconds:(performance.now()-start)/1000});
      }
    }
    const middle=performance.now();
    let received=0,cursor=0;
    const seen=new Uint8Array(total);
    for(;;){
      const t=performance.now();
      const got=await h.get('/api/sync/v1/pull?device_id=qa-read&since='+cursor+'&limit=500',device);
      pulls.push(performance.now()-t);
      assert.equal(got.status,200);
      for(const op of got.body.ops){
        assert.equal(op.table,'RetailRow');
        assert.match(op.row_id,/^RETAIL\d{12}$/);
        const i=Number(op.row_id.slice(6));
        assert.ok(i<total && !seen[i]);
        assert.equal(op.fields.Name,'station'+i);
        assert.equal(op.fields.Liters,'10.125');
        assert.equal(op.fields.PricePerLiter,'60.0');
        assert.equal(Number(op.fields.DateKey),14050101+Math.floor(i/10000));
        assert.equal(Number(op.fields.Fuel),i%2+1);
        seen[i]=1;
        received++;
      }
      if(!got.body.has_more) break;
      assert.ok(Number(got.body.cursor)>cursor);
      cursor=Number(got.body.cursor);
    }
    assert.equal(received,total);
    const finish=performance.now();
    const {one}=load('./src/db');
    const size=await one('SELECT pg_database_size(current_database()) AS bytes');
    log({received,replayed,liters:received*10125/1000,gross:received*60750/100,
      pushMs:stats(pushes),pullMs:stats(pulls),pushSec:(middle-start)/1000,pullSec:(finish-middle)/1000,bytes:Number(size.bytes)});
  } finally { await h.stop(); }
}
run().catch(e=>{console.error(e.name,e.code||'failure',e.stack?.split('\n').filter(s=>s.includes('server-backlog.cjs')).slice(-2));process.exitCode=1});
