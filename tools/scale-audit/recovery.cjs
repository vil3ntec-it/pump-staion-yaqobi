// Simulate an application process dying with an uncommitted update.
const { spawnSync } = require('node:child_process');
const { DatabaseSync } = require('node:sqlite');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'fuel-crash-'));
const file = path.join(root, 'synthetic.db');
const child = spawnSync(process.execPath, ['-e', `
  const db = new (require('node:sqlite').DatabaseSync)('synthetic.db');
  db.exec("PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL; PRAGMA cache_size=10;");
  db.exec("CREATE TABLE sales(id INTEGER PRIMARY KEY, ml INTEGER, cents INTEGER);");
  db.exec("BEGIN; INSERT INTO sales VALUES(1,10125,60750); COMMIT;");
  db.exec("BEGIN; UPDATE sales SET ml=0; WITH RECURSIVE r(x) AS (VALUES(2) UNION ALL SELECT x+1 FROM r WHERE x<100000) INSERT INTO sales SELECT x,1,1 FROM r;");
  process.exit(73);
`], {cwd:root, windowsHide:true});
assert.equal(child.status, 73, child.stderr?.toString());
const db = new DatabaseSync(file);
assert.equal(db.prepare('PRAGMA quick_check').get().quick_check,'ok');
const result = db.prepare('SELECT COUNT(*) AS rows, SUM(ml) AS ml, SUM(cents) AS cents FROM sales').get();
assert.deepEqual({...result}, {rows:1,ml:10125,cents:60750});
db.close();
console.log(JSON.stringify({exitCode:child.status, quickCheck:'ok', ...result}));
