import app from '../worker/index.mjs';
import {DatabaseSync} from 'node:sqlite';
import assert from 'node:assert/strict';
const db=new DatabaseSync(':memory:');
const env={PASSWORD:'test',DB:{batch:list=>list.map(x=>x.run()),prepare(sql){
 let p=db.prepare(sql),a=[];
 return {bind(...v){a=v;return this},run(){return {meta:p.run(...a)}},all(){return {results:p.all(...a)}},first(k){let r=p.get(...a);return k?r?.[k]:r??null}}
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
