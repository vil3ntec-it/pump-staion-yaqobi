// Node 24+. Execute only against a newly created synthetic SQLite file.
// Pass table DDL exported by the companion .NET harness, never a production DB.
const {DatabaseSync}=require('node:sqlite'),fs=require('node:fs'),path=require('node:path'),os=require('node:os'),assert=require('node:assert/strict');
const root=fs.mkdtempSync(path.join(os.tmpdir(),'pump-scale-'));
const report=(x)=>{const s=JSON.stringify(x);console.log(s);fs.appendFileSync(path.join(root,'results.ndjson'),s+'\n')};
const file=path.join(root,'synthetic.db'),db=new DatabaseSync(file);
const names=['RetailRows','Debtors','DebtAccounts','DebtRows','FuelPurchases','SyncOps'];
const ddl=JSON.parse(fs.readFileSync(process.argv[2],'utf8').replace(/^\uFEFF/,''));
const steps=(process.argv[3]||'10000,100000,1000000,5000000,10000000,36500000,50000000').split(',').map(Number);
assert(steps.every((x,i)=>Number.isSafeInteger(x)&&x%10000===0&&x>(steps[i-1]||0)));
const start=performance.now(),initial=process.cpuUsage();
const ms=()=>performance.now(),fixed=n=>Math.round(n*1000)/1000;
const one=q=>Object.values(db.prepare(q).get())[0];
function stats(a){const s=[...a].sort((a,b)=>a-b),at=p=>fixed(s[Math.ceil(s.length*p)-1]);return {n:s.length,avg:fixed(s.reduce((a,b)=>a+b,0)/s.length),p50:at(.50),p95:at(.95),p99:at(.99)}}
function metrics(){const c=process.cpuUsage(initial);return {elapsedSec:fixed((ms()-start)/1000),cpuSec:fixed((c.user+c.system)/1e6),rssMiB:fixed(process.memoryUsage().rss/1048576),peakMiB:fixed(process.resourceUsage().maxRSS/1024),bytes:one('PRAGMA page_count')*one('PRAGMA page_size')}}
db.exec('PRAGMA journal_mode=WAL;PRAGMA synchronous=FULL;PRAGMA foreign_keys=ON;PRAGMA cache_size=-32768;PRAGMA temp_store=FILE;PRAGMA busy_timeout=5000;');
for(const sql of ddl){
 assert(/^CREATE (UNIQUE )?(TABLE|INDEX) /i.test(sql));
 // Reconstruct the baseline even with a schema exported from the updated app.
 if(!/\bIX_(RetailRows_(SrcPrefix|Blanks)|Debtors_ActiveSearch)\b/i.test(sql))db.exec(sql)
}
for(const t of names)assert.equal(one("SELECT count(*) FROM sqlite_master WHERE type='table' AND name='"+t+"'"),1);
report({root,version:one('SELECT sqlite_version()'),node:process.version,steps,cpus:os.cpus().length,host:os.release(),table:'RetailRows',...metrics()});
const stamp="'2026-01-01 00:00:00'";
db.exec('CREATE TEMP TABLE seq(n INTEGER PRIMARY KEY);WITH RECURSIVE i(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM i WHERE x<10000) INSERT INTO seq SELECT x FROM i;');
function room(){const s=fs.statfsSync(root);if(s.bavail*s.bsize<8*1024**3)throw Error('reserve 8 GiB free space')}
function bench(label,sql,args,n=24){
 const stmt=db.prepare(sql),plan=db.prepare('EXPLAIN QUERY PLAN '+sql).all(...args).map(p=>p.detail);
 const a=[];let count;
 for(let k=0;k<n;k++){const t=ms();const result=stmt.all(...args);a.push(ms()-t);count=result.length}
 return {label,...stats(a),count,plan}
}
function block(count,sql){const q=db.prepare(sql);for(let i=0;i<count;i+=10000){room();db.exec('BEGIN IMMEDIATE');q.run(i);db.exec('COMMIT')}}
const series='(select n+? as i from seq)';
if(!process.env.SALES_ONLY){
 block(300000,`INSERT INTO Debtors(Id,LegacyId,Name,IsNoInvoice,NoAlerts,CreatedAt,UpdatedAt,SyncUid) SELECT i,'legacy'||i,printf('customer%06d',i),0,0,${stamp},${stamp},printf('d%031d',i) FROM ${series}`);
 block(300000,`INSERT INTO DebtAccounts(Id,MainOfDebtorId,Mode,RasidFuelPetrol,RasidFuelDiesel,RasidMoneyPetrol,RasidMoneyDiesel,ReceiptsMigrated,CreatedAt,UpdatedAt,SyncUid) SELECT i,i,0,'0.0','0.0','0.0','0.0',1,${stamp},${stamp},printf('a%031d',i) FROM ${series}`);
 block(50000,`INSERT INTO DebtRows(Id,FuelAccountId,SortIndex,DateKey,Fuel,Liters,Bardagi,Rasid,RasidFuel,Albaqi,ByMoney,CreatedAt,UpdatedAt,SyncUid) SELECT i,i,0,14050101,i%2,'10.0','600.0','0.0','0.0','600.0',0,${stamp},${stamp},printf('b%031d',i) FROM ${series}`);
 assert.equal(one('select count(*) from DebtRows where Albaqi=\'600.0\''),50000);
 report({debtors:300000,debts:50000,exact:bench('exactName','SELECT Id FROM Debtors WHERE DeletedAt IS NULL AND Name=? LIMIT 50',['customer299991'],100),partial:bench('contains','SELECT Id FROM Debtors WHERE DeletedAt IS NULL AND instr(Name,?)>0 LIMIT 50',['299991'],12),...metrics()});
}
const sale=db.prepare(`INSERT INTO RetailRows(Id,DateShamsi,DateKey,MonthKey,Name,Fuel,Liters,PricePerLiter,Rasid,ByMoney,Bardagi,SrcKey,CreatedAt,UpdatedAt,SyncUid)
 SELECT i,$date,$key,$month,'customer'||(i%100000),i%2,'10.0','60.0','0.0',0,'600.0',CASE WHEN i%100=0 THEN 'wq-'||i||'|day|1' END,${stamp},${stamp},printf('s%031d',i) FROM (SELECT n+CAST($base AS INTEGER) AS i FROM seq)`);
const cal=new Intl.DateTimeFormat('en-US-u-ca-persian',{year:'numeric',month:'2-digit',day:'2-digit',timeZone:'UTC'});
function day(k){const p=Object.fromEntries(cal.formatToParts(new Date(Date.UTC(2016,2,20+k))).map(v=>[v.type,v.value]));const {month:m,day:d,year:y}=p;const key=Number(y+m+d);assert(Number.isSafeInteger(key));return {date:y+'/'+m+'/'+d,month:y+'/'+m,key}}
const prefix="SELECT Id FROM RetailRows WHERE DeletedAt IS NULL AND SrcKey IS NOT NULL AND SrcKey LIKE ? ESCAPE '\\'";
const blanks="SELECT Id FROM RetailRows WHERE DeletedAt IS NULL AND MonthKey=? AND (SrcKey IS NULL OR SrcKey='') AND (Name IS NULL OR Name='') AND Liters='0.0' AND Bardagi='0.0' AND Rasid='0.0' AND (Note IS NULL OR Note='') ORDER BY DateKey,Id";
let base=0;
for(const target of steps){
 const t0=ms(),prev=base;
 for(;base<target;base+=10000){room();const date=day(base/10000);db.exec('BEGIN IMMEDIATE');sale.run({...date,base});db.exec('COMMIT');
 if((base+10000)%1000000===0)report({progress:base+10000,...metrics()})}
 const {month,key}=day(target/10000-1),rate=fixed((target-prev)*1000/(ms()-t0));
 const sample=target>1000000?3:12;
 const history=bench('history',"SELECT Id,DateKey,Liters,PricePerLiter FROM RetailRows WHERE DeletedAt IS NULL AND (DateKey,Id)<(?,?) ORDER BY DateKey DESC,Id DESC LIMIT 50",[key,target+1],60);
 const old=target<=1000000?bench('linkedBefore',prefix,['wq-'+target+'|%'],sample):null;
 const blank=target<=1000000?bench('blankBefore',blanks,[month],sample):null;
 const reports=[['day',key],['month',Math.floor(key/100)*100+1],['year',Math.floor(key/10000)*10000+101]].map(([label,k])=>bench(label,"SELECT Fuel,SUM(CAST(Liters AS INTEGER)) AS wholeLiters,COUNT(*) FROM RetailRows WHERE DeletedAt IS NULL AND DateKey BETWEEN ? AND ? GROUP BY Fuel",[k,key],sample));
 assert.equal(one('SELECT max(Id) FROM RetailRows'),target);
 const totals=db.prepare("SELECT count(*) n,SUM(CAST(Liters AS INTEGER)) vol FROM RetailRows WHERE DateKey=?").get(key);
 assert.equal(totals.n,10000);assert.equal(totals.vol,100000);
 report({target,rate,old,blank,history,reports,...metrics()});
 if(target===1000000||target===steps.at(-1)){
   const pos=ms();
   db.exec("CREATE INDEX IF NOT EXISTS IX_RetailRows_SrcPrefix ON RetailRows(SrcKey COLLATE NOCASE) WHERE SrcKey IS NOT NULL; CREATE INDEX IF NOT EXISTS IX_RetailRows_Blanks ON RetailRows(MonthKey,DateKey,Id) WHERE (SrcKey IS NULL OR SrcKey='') AND (Name IS NULL OR Name='') AND DeletedAt IS NULL;");
   const buildMs=fixed(ms()-pos);
   const linked=bench('linkedAfter',prefix,['wq-'+target+'|%'],48);
   assert.equal(linked.count,1);
   report({indexed:target,buildMs,linked,empty:bench('blankAfter',blanks,[month],48),...metrics()});
 }
}
assert.equal(one('SELECT COUNT(*) FROM RetailRows'),base);
assert.equal(db.prepare('pragma foreign_key_check').get(),undefined);
report({done:base,fk:'ok',...metrics()});
db.close();
