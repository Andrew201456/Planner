import app from '../worker/index.mjs';
import {DatabaseSync} from 'node:sqlite';
import assert from 'node:assert/strict';
const db=new DatabaseSync(':memory:');
const env={PASSWORD:'test',DB:{batch:list=>list.map(x=>x.batchResult()),prepare(sql){
 let p=db.prepare(sql),a=[];
 return {batchResult(){return p.columns().length?this.all():this.run()},bind(...v){a=v;return this},run(){return {meta:p.run(...a)}},all(){return {results:p.all(...a)}},first(k){let r=p.get(...a);return k?r?.[k]:r??null}}
}}};
let token="";
async function call(path,body,status=200){
 const r=await app.fetch(new Request("https://test/api/"+path,{method:body?(path==="login"?"POST":"PUT"):"GET",body:JSON.stringify(body),headers:{Authorization:"Bearer "+token,"Content-Type":"application/json"}}),env);
 const data=await r.json();assert.equal(r.status,status,JSON.stringify(data));return data;
}
await call("work",undefined,401);
token=(await call("login",{username:"markarv",password:"test",accountVersion:3})).token;
const entry={key:"a".repeat(32),base:null,value:{client:"Δοκιμή",note:"Test",done:false,pin:true,color:2}};
let saved=await call("work",entry);
await call("work",entry,409);
assert.equal((await call("work")).records.length,1);
assert.equal((await call("planner")).records.length,0);
db.exec("INSERT INTO planner_accounts(username,session_key,created_at) VALUES('tester','key',1)");
const firstToken=token;
const {createHmac}=await import("node:crypto");
const msg="v3.tester."+(Date.now()+60000)+"."+"b".repeat(64);
token=msg+"."+createHmac("sha256","key").update("planner-account-v1:"+msg).digest("hex");
assert.equal((await call("work")).records.length,0);
await call("work",entry);
token=firstToken;
entry.base=saved.version;
entry.value.done=true;
saved=await call("work",entry);
await call("work",entry,409);
await call("work",{...entry,base:saved.version,value:null});
assert.equal((await call("work")).records.length,0);
console.log("PASS");

const version=n=>String(1800000000000+n).padStart(16,"0")+"-"+crypto.randomUUID();
const key="note:sync";
const value={id:"sync",title:"Λίστα",kind:"list",text:"",items:[{label:"Α",done:true}],bookId:"personal",date:"2026-12-17",completed:false,updated:1800000000000,desktopPin:true,desktopColor:3,eventTime:"00:15",remind30:true};
const created=await call("planner",{key,value,base:null,version:version(1)});
assert.equal(created.value.eventTime,"00:15");assert.equal(created.value.remind30,true);
assert.deepEqual((await call("planner?after=")).records,[created]);
const edited=await call("planner",{key,value:{...value,title:"Web"},base:created.version,version:version(2)});
assert.equal(edited.value.title,"Web");
assert.deepEqual(await call("planner",{key,value,base:created.version,version:version(3)}),edited);
assert.deepEqual(await call("planner",{key,value:null,base:created.version,version:version(4)}),edited);
const deleted=await call("planner",{key,value:null,base:edited.version,version:version(5)});
assert.equal(deleted.value,null);
assert.deepEqual(await call("planner",{key,value,base:edited.version,version:version(6)}),deleted);
console.log("Shared notes PASS");
const day="2026-12-17", full="planner?types=all&prefs=1&weights=1&sweets=2&recipes=1";
const cases=[
 ["book:personal",{id:"personal",name:"Προσωπικά",color:"lilac",created:0}],
 ["pref:visibility",{id:"visibility",calendar:true,food:true,miniCalendar:false}],
 ["weight:"+day,{id:day,date:day,kg:72.5,updated:1}],
 ["sweet:"+day,{id:day,ate:true,description:"Τάρτα",updated:1}],
 ["recipe:test",{id:"test",title:"Τάρτα",ingredients:"Μήλα",instructions:"Ψήσιμο",notes:"",created:1,updated:1}],
 ["food:photo",{id:"photo",date:day,name:"Τάρτα",meal:"lunch",calories:null,photo:"data:image/jpeg;base64,/9j/2Q==",created:1,updated:1}],
 ...Array.from({length:14},(_,i)=>["note:event"+i,{...value,id:"event"+i}])
];
for(const [i,[key,value]] of cases.entries()){
 const result=await call(full,{key,value,base:null,version:version(20+i)});
 assert.deepEqual(result.value,value);
}
let cursor="", combined=new Map();
do{
 const page=await call(full+"&after="+encodeURIComponent(cursor));
 for(const item of page.records)combined.set(item.key,item);
 cursor=page.next;
}while(cursor);
for(const [key,value] of cases)assert.deepEqual(combined.get(key).value,value);
const kgKey="weight:"+day;
const tomb=await call(full,{key:kgKey,value:null,base:combined.get(kgKey).version,version:version(70)});
assert.equal(tomb.value,null);
assert.equal((await call(full,{key:kgKey,value:cases[2][1],base:tomb.version,version:version(71)})).value.kg,72.5);
console.log("Calendar, notebooks, meals, photo, sweets, weight, recipes, preferences, pagination PASS");
