using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Services.Data;
var limit = args.Length==0 ? 100000 : int.Parse(args[0]);
int[] sizes = [10000,100000,1000000,5000000,10000000,20000000];
if(!sizes.Contains(limit)) throw new ArgumentException("Use one of the documented sizes.");
var dir = Directory.CreateTempSubdirectory("only-fake-").FullName;
Console.WriteLine(dir);
var file=Path.Combine(dir,"work.db");
var factory=new PumpDbFactory(file);
factory.EnsureReady();
var session=new UserSession();
session.SignIn(UserRole.Admin,"Synthetic");
var permission=new PermissionService(session);
var service=new DebtorService(factory,permission,new TrashService(factory, permission, session));
var first=await service.AddDebtorAsync("Synthetic00000001",null,false);
if(first.Id!=1||first.MainAccount.Id!=1)throw new Exception();
await using var db=factory.Create();
await db.Database.OpenConnectionAsync();
var conn=db.Database.GetDbConnection();
var sw=Stopwatch.StartNew();
using var cmd=conn.CreateCommand();
cmd.CommandTimeout=600;
string Make<T>(string prefix){
 string table=db.Model.FindEntityType(typeof(T))!.GetTableName()!;
 cmd.CommandText=$"PRAGMA table_info([{table}])";
 var cols=new List<string>(); using(var rd=cmd.ExecuteReader())while(rd.Read())cols.Add(rd.GetString(1));
 string Col(string col)=>col switch{
 "Id" or "MainOfDebtorId"=>"v",
 "Name" when typeof(T)==typeof(Debtor)=>"printf('Synthetic%08d',v)",
 "SyncUid" or "LegacyId"=>$"'{prefix}'||v",
 _=>$"s.[{col}]"};
 return $"WITH RECURSIVE t(v) AS(VALUES($lo) UNION ALL SELECT v+1 FROM t WHERE v<$hi) INSERT INTO [{table}]({string.Join(",",cols.Select(x=>$"[{x}]"))}) SELECT {string.Join(",",cols.Select(Col))} FROM [{table}] s CROSS JOIN t WHERE s.Id=1;";
}
var sql=Make<Debtor>("p")+Make<DebtAccount>("a");

var lo=cmd.CreateParameter();lo.ParameterName="$lo";cmd.Parameters.Add(lo);
var hi=cmd.CreateParameter();hi.ParameterName="$hi";cmd.Parameters.Add(hi);
int count=1;
foreach(int n in sizes.Where(x=>x<=limit)){
 cmd.CommandText=sql;
 while(count<n){
  using var tx=conn.BeginTransaction();cmd.Transaction=tx;
  lo.Value=count+1;hi.Value=Math.Min(n,count+20000);
  if(cmd.ExecuteNonQuery()!=2*((int)hi.Value-count))throw new Exception("rows");
  tx.Commit();cmd.Transaction=null;count=(int)hi.Value;
  if(count%1000000==0)Console.WriteLine($"progress={count} t={sw.Elapsed.TotalSeconds:F1}s");
 }
 Console.WriteLine($"n={n} file={new FileInfo(file).Length} private={Process.GetCurrentProcess().PrivateMemorySize64}");
 var timer=Stopwatch.StartNew();
 if(await service.CountAsync()!=n||await db.DebtAccounts.CountAsync()!=n)throw new Exception("count");
 Console.WriteLine($"pair-count ms={timer.Elapsed.TotalMilliseconds:F2}");
 for(int i=0;i<2;i++){
  timer.Restart();
  var result=await service.ListAsync(search:$"Synthetic{n:D8}");
  if(result.Count!=1||result[0].Id!=n)throw new Exception("search");
  Console.WriteLine($"contains ms={timer.Elapsed.TotalMilliseconds:F2}");
 }
 var times=new List<double>();
 for(int i=-1;i<50;i++){
  int k=i<0?n:1+(int)((long)(n-1)*i/49);
  timer.Restart(); var item=await service.LoadFullAsync(k);
  if(item?.Name!=$"Synthetic{k:D8}"||item.MainAccount.MainOfDebtorId!=k||item.MainAccount.Id!=k)throw new Exception("mapping");
  if(i>=0)times.Add(timer.Elapsed.TotalMilliseconds);
 }
 times.Sort();Console.WriteLine($"load-full 50 p50={times[24]:F2} p95={times[47]:F2} max={times.Last():F2} ms");
}
cmd.Parameters.Clear();cmd.CommandText="PRAGMA foreign_key_check";if(cmd.ExecuteScalar()!=null)throw new Exception("foreign keys");
Console.WriteLine($"PASS FK and assertions at {sw.Elapsed.TotalSeconds:F1}s");
{
int n=limit;
var t=Stopwatch.StartNew();
var window=await service.PageAsync(false);
Console.WriteLine($"first {window.People.Count} cards {t.Elapsed.TotalMilliseconds:F2}");
{
t.Restart();
await service.PrepareSearchAsync();
Console.WriteLine($"index ms={t.Elapsed.TotalMilliseconds:F1} size={new FileInfo(file).Length}");
}
foreach(var k in new[]{"page","list","ui","partial","missing","common"}){
var times=new List<double>();
for(int i=0;i<11;i++){
 int id=i==0?n:1+(int)((long)(n-1)*(i-1)/9);var name=$"Synthetic{id:D8}";t.Restart();
 if(k=="list"){
 var list=await service.ListAsync(search:name);
 if(list.Count!=1||list[0].Id!=id)throw new Exception("list");
 }else{
 var query=k switch{"page"=>"","ui"=>name.ToLowerInvariant(),"partial"=>id.ToString("D8"),"missing"=>"absent123","common"=>"the",_=>throw new Exception()};
 var page=await service.PageAsync(false,query);
 if(k=="missing"?page.People.Count!=0:k=="page"||k=="common"?page.People.Count!=192:page.People.Count!=1||page.People[0].Id!=id||page.Accounts[id].Single().Id!=id)throw new Exception(k);
 }
 times.Add(t.Elapsed.TotalMilliseconds);
 if(i==0)Console.WriteLine($"{k} first {times[0]:F2} ms");
}
times.Sort();Console.WriteLine($"{k} median {times[5]:F2} max {times.Last():F2} ms");
}
Console.WriteLine("PASS");
if((await service.ActiveTotalsAsync()).All.Albaqi!=0)throw new Exception("unexpected balance");
}