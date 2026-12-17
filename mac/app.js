'use strict';
const $=id=>document.getElementById(id), E=x=>String(x==null?'':x).replace(/[&<>"']/g,c=>'&#'+c.charCodeAt(0)+';');
let seq=0,pending={},rows={},user='',tab='note',book='',filter='',color=-1,hidden=[],busy=false,loading=false,loaded=false,epoch=0;
const names={note:'Σημειώσεις',calendar:'Ημερολόγιο',book:'Τετράδια',food:'Τι τρώω',recipe:'Συνταγές',pref:'Προτιμήσεις'};
const titles={note:'Σημείωση',work:'Σημείωση EXE',food:'Γεύμα',sweet:'Γλυκό',weight:'Βάρος',recipe:'Συνταγή',book:'Τετράδιο',pref:'Προτιμήσεις'};
const palette=['lilac','butter','sky','sage','rose','apricot'],hues=['#b29afc','#ffcb79','#7bbbff','#6de0bf','#ff8e9e','#ffad77'],colors=['Λιλά','Κίτρινο','Μπλε','Μέντα','Ροζ','Βερίκοκο'];
const meals={breakfast:'Πρωινό',lunch:'Μεσημεριανό',afternoon:'Απογευματινό',dinner:'Βραδινό'};
const api='planner?types=all&prefs=1&weights=1&sweets=2&recipes=1';
function call(path,body,remember){return new Promise((ok,no)=>{let id=++seq;pending[id]={ok,no};let msg={id,path};if(body)msg.body=body;if(remember)msg.remember=true;window.webkit.messageHandlers.planner.postMessage(msg)})}
function receive(s){let a=JSON.parse(decodeURIComponent(escape(atob(s)))),p=pending[a[0]];delete pending[a[0]];if(a[1])p.no(a[1]);else p.ok(a[2])}
const pad=n=>('0'+n).slice(-2),iso=d=>d.getFullYear()+'-'+pad(d.getMonth()+1)+'-'+pad(d.getDate()),today=()=>iso(new Date());
let day=today(),version='';
function uuid(){let b=crypto.getRandomValues(new Uint8Array(16));b[6]=b[6]&15|64;b[8]=b[8]&63|128;return Array.from(b,(v,i)=>([4,6,8,10].indexOf(i)>=0?'-':'')+('0'+v.toString(16)).slice(-2)).join('')}
function modal(html){$('mask').style.display='flex';$('box').innerHTML=html+'<div id="err"></div>';$('box').scrollTop=0}
function closeBox(){$('mask').style.display='none';$('box').innerHTML=''}
function login(error){
 epoch++;rows={};user='';loaded=false;tab='note';book=filter='';color=-1;day=today();
 ['page','tabs','status','logout'].forEach(k=>$(k).innerHTML='');$('search').value='';
 modal('<h2><img src="icon-512.png" width="38">Planner</h2><form id="login"><label>Όνομα χρήστη<input required id="user" autocomplete="username"></label><label>Κωδικός<input required type="password" id="pass" autocomplete="current-password"></label><label><input type="checkbox" id="remember">Να με θυμάσαι</label><button class="primary" style="float:right">Σύνδεση</button></form>');
 $('err').textContent=error||'';
 $('login').onsubmit=async e=>{e.preventDefault();if(busy)return;busy=true;try{let account=await call('login',{username:$('user').value.trim(),password:$('pass').value,accountVersion:3},$('remember').checked);busy=false;enter(account)}catch(x){$('err').textContent=x}finally{busy=false}};
}
function enter(r){user=r.username;$('logout').textContent='↪  '+user+' · Έξοδος';try{hidden=JSON.parse(localStorage.getItem('sidebar:'+user)||'[]')}catch(e){hidden=[]}closeBox();sync()}
async function sync(){
 if(!user||loading||busy||$('mask').style.display!=='none')return;
 loading=true;let generation=epoch,next={};if(!loaded)$('status').textContent='Συγχρονισμός…';
 try{
 for(let base of [api,'work?']){
 let cursor='';do{let page=await call(base+'&after='+encodeURIComponent(cursor));if(generation!==epoch)return;
 page.records.forEach(r=>{if(base==='work?')r.key='work:'+r.key;next[r.key]=r});
 if(page.next&&page.next<=cursor)throw 'Σφάλμα σελίδας';cursor=page.next}while(cursor)}
 if($('mask').style.display!=='none')return;
 let changed=!loaded||Object.keys(next).length!==Object.keys(rows).length||Object.keys(next).some(k=>!rows[k]||rows[k].version!==next[k].version);
 rows=next;loaded=true;if(changed)draw();$('status').textContent='●  Συγχρονίστηκε στις '+new Date().toLocaleTimeString('el-GR');
 }catch(x){if(generation===epoch){if(x==='login')login('Συνδέσου ξανά.');else $('status').textContent='Εκτός σύνδεσης · '+x}}finally{loading=false}
}
const get=k=>rows[k]&&rows[k].value, list=t=>Object.keys(rows).filter(k=>k.indexOf(t+':')===0&&get(k)).map(k=>rows[k]), notes=()=>list('note').concat(list('work'));
const button=(a,t,c='')=>'<button type="button" class="'+c+'" data-a="'+E(a)+'">'+E(t)+'</button>';
const text=v=>v.kind==='list'?v.items.map(i=>(i.done?'[x] ':'[ ] ')+i.label).join('\n'):v.text||v.note||v.ingredients||v.description||'';
const title=v=>v.title||v.client||v.name||text(v).split('\n')[0]||'Χωρίς τίτλο';
function hue(v){let b=get('book:'+v.bookId);return v.desktopColor!=null?v.desktopColor:typeof v.color==='number'?v.color:Math.max(0,palette.indexOf(b?b.color:v.color||'sky'))}
function cards(records){
 let q=$('search').value.toLowerCase(),html='';
 records.filter(r=>[title(r.value),text(r.value),r.value.instructions,r.value.notes].join(' ').toLowerCase().indexOf(q)>=0).sort((a,b)=>Number(!!(b.value.pin||b.value.desktopPin))-Number(!!(a.value.pin||a.value.desktopPin))||(b.value.updated||0)-(a.value.updated||0)).forEach(r=>{
 let v=r.value,b=get('book:'+v.bookId),label=r.key.indexOf('work:')===0?'EXE':b?b.name:meals[v.meal]||'';
 html+='<article data-a="edit:'+E(r.key)+'" style="border-color:'+hues[hue(v)]+'"><small>'+E([label,v.date].filter(Boolean).join(' · '))+'</small><h3>'+E((v.pin||v.desktopPin?'◆ ':'')+(v.completed||v.done?'✓ ':'')+title(v))+'</h3>'+(v.photo&&/^data:image\/jpeg;base64,[a-z0-9+/=]+$/i.test(v.photo)?'<img width="80" src="'+v.photo+'">':'')+'<p>'+E(text(v))+'</p>'+(r.key.indexOf('book:')===0?button('book:'+v.id,'Άνοιγμα →'):'')+'</article>'
 });return '<div id="cards">'+(html||'<small>Δεν υπάρχουν καταχωρήσεις.</small>')+'</div>'
}
function draw(){
 let prefs=get('pref:visibility')||{},tabs=Object.keys(names).filter(k=>k==='pref'||(hidden.indexOf(k)<0&&prefs[k]!==false));
 if(tabs.indexOf(tab)<0&&!(tab==='note'&&book))tab=tabs[0];
 $('tabs').innerHTML=tabs.map(k=>button('tab:'+k,names[k],tab===k?'on':'')).join('');
 let kind=tab==='calendar'?'note':tab;
 $('create').textContent=tab==='pref'?'Ρυθμίσεις':tab==='calendar'?'＋ Νέο συμβάν':'＋ '+titles[kind];
 let h='<h1>'+E(book&&get('book:'+book)?get('book:'+book).name:names[tab])+'</h1>';
 if(tab==='note'){
 h+=['Όλες','Καρφιτσωμένες','Εκκρεμότητες','Ολοκληρωμένες'].map((t,i)=>button('filter:'+i,t,'chip '+(+filter===i?'on':''))).join('')+'<div style="margin:10px 0">'+hues.map((c,i)=>'<button data-a="color:'+i+'" class="chip '+(color===i?'on':'')+'" style="color:'+c+'">●</button>').join('')+button('color:-1','×')+'</div>';
 h+=cards(notes().filter(r=>{let v=r.value;return (!book||v.bookId===book)&&(color<0||hue(v)===color)&&(!+filter||(+filter===1?v.pin||v.desktopPin:+filter===2?!(v.done||v.completed):v.done||v.completed))}))
 }else if(tab==='calendar'||tab==='food'){
 let month=day.slice(0,7),d=new Date(month+'-01T12:00:00'),events=list('note').filter(r=>r.value.date.slice(0,7)===month),sweets=list('sweet').filter(r=>r.value.ate&&r.value.id.slice(0,7)===month);
 h+='<div class="box" style="width:100%"><div class="row">'+button('month:-1','‹')+E(d.toLocaleDateString('el-GR',{month:'long',year:'numeric'}))+button('today','Σήμερα')+button('month:1','›')+'</div><div class="week">'+['Δε','Τρ','Τε','Πε','Πα','Σα','Κυ'].map(t=>'<small>'+t+'</small>').join('')+'<span></span>'.repeat((d.getDay()+6)%7);
 while(iso(d).slice(0,7)===month){let id=iso(d),ev=events.filter(r=>r.value.date===id);h+=button('day:'+id,d.getDate()+(ev.length?(ev.every(r=>r.value.completed)?' ✓':' •'):'')+(prefs.food!==false&&sweets.some(r=>r.value.id===id)?' ♥':''),(day===id?'on ':'')+(id===today()?'today':''));d.setDate(d.getDate()+1)}
 h+='</div>'+button('pending','Ολοκληρωμένα '+events.filter(r=>r.value.completed).length+'/'+events.length)+(prefs.food!==false?button('sweets','Ημέρες με γλυκό '+sweets.length):'')+'</div><h2>'+day.split('-').reverse().join('/')+'</h2>';
 if(tab==='calendar')h+=cards(events.filter(r=>r.value.date===day));
 if(prefs.food!==false){let w=get('weight:'+day),s=get('sweet:'+day);h+='<div style="margin:12px 0">'+button('edit:weight:'+day,w?w.kg+' kg':'+ Βάρος')+button('edit:sweet:'+day,s&&s.ate?'♥ '+(s.description||'Γλυκό'):'+ Γλυκό')+button('new:food','＋ Γεύμα')+button('history','Ιστορικό βάρους')+'</div>'+cards(list('food').filter(r=>r.value.date===day))}
 }else if(tab==='pref'){
 h+='<div class="box"><h3>Πλαϊνή μπάρα · μόνο στο Mac</h3>'+Object.keys(names).filter(k=>k!=='pref').map(k=>'<label style="display:block"><input type="checkbox" data-hide="'+k+'" '+(hidden.indexOf(k)<0?'checked':'')+'>'+names[k]+'</label>').join('')+'</div>'+button('new:pref','Προτιμήσεις όλων των συσκευών','on')
 }else h+=cards(list(tab));
 $('page').innerHTML=h;
}
function edit(t,id){
 let key=t+':'+(id||(t==='pref'?'visibility':uuid())),old=rows[key],v=get(key)||{id:key.split(':')[1]},now=Date.now(),photo=v.photo;
 let h='<h2>'+titles[t]+'</h2><form id="edit">';
 function field(k,name,val,multi=false){h+='<label>'+name+(multi?'<textarea name="'+k+'">'+E(val)+'</textarea>':'<input name="'+k+'" value="'+E(val)+'">')+'</label>'}
 function check(k,name,on){h+='<label><input type="checkbox" name="'+k+'" '+(on?'checked':'')+'>'+name+'</label> '}
 function select(k,name,opts,val){h+='<label>'+name+'<select name="'+k+'">'+Object.keys(opts).map(x=>'<option value="'+E(x)+'" '+(x===val?'selected':'')+'>'+E(opts[x])+'</option>').join('')+'</select></label>'}
 if(t==='note'||t==='work'){
 if(t==='note'){let opts={'':'Χωρίς τετράδιο'};list('book').forEach(r=>opts[r.value.id]=r.value.name);if(v.bookId&&!opts[v.bookId])opts[v.bookId]='Παλιό τετράδιο';
 select('bookId','Τετράδιο',opts,v.bookId!=null?v.bookId:book||(opts.personal?'personal':''));field('date','Ημερομηνία · ΕΕΕΕ-ΜΜ-ΗΗ',v.date!=null?v.date:tab==='calendar'?day:'')}
 field('title','Τίτλος',v.title||v.client);field('body','Κείμενο',text(v),true);
 select('color','Χρώμα',colors.slice(0,5),String(Math.min(hue(v),4)));
 check('pin','Καρφίτσωμα',v.pin||v.desktopPin);check('done','Ολοκληρώθηκε',v.done||v.completed);if(t==='note')check('list','Λίστα [x]',v.kind==='list')
 }else if(t==='book'){field('name','Όνομα',v.name);select('color','Χρώμα',colors,String(palette.indexOf(v.color)))}
 else if(t==='recipe'){field('title','Τίτλος',v.title);field('ingredients','Υλικά',v.ingredients,true);field('instructions','Εκτέλεση',v.instructions,true);field('notes','Σημειώσεις',v.notes,true)}
 else if(t==='food'){field('name','Τι έφαγες;',v.name);select('meal','Κατηγορία',Object.assign({'':'Άλλο'},meals),v.meal||'breakfast');field('date','Ημερομηνία · ΕΕΕΕ-ΜΜ-ΗΗ',v.date||day);h+='<input type="file" id="image" accept="image/jpeg,image/png">';if(photo)check('remove','Αφαίρεση φωτογραφίας',false)}
 else if(t==='weight')field('kg',v.id+' · Κιλά',v.kg);
 else if(t==='sweet'){check('ate','Έφαγα γλυκό',v.ate!==false);field('description','Περιγραφή',v.description)}
 else {check('calendar','Ημερολόγιο',v.calendar!==false);check('food','Τι τρώω',v.food!==false);check('miniCalendar','Μικρό ημερολόγιο web',v.miniCalendar!==false)}
 modal(h+'<div class="row" style="margin-top:20px">'+(get(key)&&t!=='pref'?button('delete','Διαγραφή','danger'):'')+button('cancel','Ακύρωση')+'<button class="primary">Αποθήκευση</button></div></form><div id="confirm"></div>');
 let form=$('edit'),f=form.elements,dirty=false;
 form.oninput=form.onchange=()=>dirty=true;
 async function save(value){
 if(busy)return;busy=true;epoch++;$('err').textContent='Αποθήκευση…';
 try{
 let base=old?old.version:null,version=('0000000000000000'+Math.max(Date.now(),base&&t!=='work'?Number(base.slice(0,16))+1:0)).slice(-16)+'-'+uuid();
 let r=t==='work'?await call('work?',{key:v.id||key.slice(5),base,value}):await call(api,{key,version,base,value});
 if(t!=='work'&&(r.version!==version||r.key!==key))throw 'Η εγγραφή άλλαξε αλλού. Αντέγραψε τις αλλαγές σου και κάνε συγχρονισμό.';
 r.key=key;rows[key]=r;closeBox();draw();$('status').textContent='●  Αποθηκεύτηκε';
 }catch(e){$('err').textContent=e==='login'?'Έληξε η σύνδεση. Κράτησε το κείμενό σου και συνδέσου ξανά.':e}finally{busy=false}
 }
 form.onsubmit=async e=>{
 e.preventDefault();if(busy)return;let d=Object.assign({},v,{updated:Date.now()}),val=k=>f.namedItem(k).value,on=k=>f.namedItem(k).checked;
 if(t==='work')d={client:val('title'),note:val('body'),color:+val('color'),done:on('done'),pin:on('pin')};
 if(t==='note'){
 let body=val('body');if(!body.trim()&&!val('title').trim())return $('err').textContent='Γράψε τίτλο ή κείμενο.';
 Object.assign(d,{bookId:val('bookId'),date:val('date'),title:val('title'),kind:on('list')?'list':'text',completed:on('done'),desktopPin:on('pin'),text:on('list')?'':body,items:on('list')?body.split('\n').filter(Boolean).map(x=>({done:/^\[x\] /i.test(x),label:x.replace(/^\[[x ]\] /i,'')})):[]});
 if(!old||+val('color')!==Math.min(hue(v),4))d.desktopColor=+val('color')
 }
 if(['recipe','food','book'].indexOf(t)>=0&&!old)d.created=now;
 if(t==='recipe')Object.assign(d,{title:val('title'),ingredients:val('ingredients'),instructions:val('instructions'),notes:val('notes')});
 if(t==='food'){
 d.name=val('name');d.date=val('date');if(!old)d.calories=null;if(val('meal'))d.meal=val('meal');else delete d.meal;
 if(photo&&on('remove'))delete d.photo;
 if($('image').files.length){busy=true;try{d.photo=await resize($('image').files[0])}catch(x){$('err').textContent='Αποτυχία φόρτωσης φωτογραφίας.';return}finally{busy=false}}
 }
 if(t==='book'){delete d.updated;d.name=val('name');d.color=palette[+val('color')]}
 if(t==='sweet'){d.ate=on('ate');d.description=d.ate?val('description'):''}
 if(t==='weight'){d.date=v.id;d.kg=Number(val('kg').replace(',','.'))}
 if(t==='pref')d={id:'visibility',calendar:on('calendar'),miniCalendar:on('miniCalendar'),food:on('food')};
 await save(d)
 };
 $('box').onclick=e=>{let b=e.target.closest('[data-a]');if(!b||busy)return;let action=b.dataset.a;
 if(action==='cancel'&&!dirty||action==='discard')return closeBox();
 if(action==='delete'&&t==='book'&&list('note').some(r=>r.value.bookId===v.id))return $('err').textContent='Μετέφερε πρώτα τις σημειώσεις.';
 if(action==='remove')return save(null);
 $('confirm').innerHTML=action==='cancel'?'Απόρριψη αλλαγών; '+button('discard','Απόρριψη','danger'):action==='delete'?'Διαγραφή από όλες τις συσκευές; '+button('remove','Διαγραφή','danger'):'';
 $('box').scrollTop=$('box').scrollHeight}
}
function resize(file){return new Promise((ok,no)=>{let img=new Image(),url=URL.createObjectURL(file);img.onerror=no;img.onload=()=>{URL.revokeObjectURL(url);let c=document.createElement('canvas');for(let size of [200,140,96,60]){let scale=Math.min(1,size/Math.max(img.width,img.height));c.width=Math.max(1,img.width*scale);c.height=Math.max(1,img.height*scale);c.getContext('2d').drawImage(img,0,0,c.width,c.height);let s=c.toDataURL('image/jpeg',.68);if(s.length<10940)return ok(s)}no()};img.src=url})}
function act(a){
 let p=a.split(':'),k=p[1];if(!loaded&&p[0]!=='tab')return;
 if(p[0]==='tab'){tab=k;book=filter='';color=-1;$('search').value='';document.querySelector('main').scrollTop=0}
 if(p[0]==='book'){book=k;tab='note';filter='';color=-1;$('search').value=''}
 if(p[0]==='filter')filter=k;if(p[0]==='color')color=+k;
 if(p[0]==='month'){let d=new Date(day.slice(0,7)+'-01T12:00:00');d.setMonth(d.getMonth()+Number(k));day=iso(d)}
 if(p[0]==='today')day=today();if(p[0]==='day')day=k;
 if(p[0]==='edit'||p[0]==='new')return edit(k,p[2]);
 if(['pending','sweets','history'].indexOf(a)>=0){
 let month=day.slice(0,7),items=a==='pending'?list('note').filter(r=>r.value.date.slice(0,7)===month&&!r.value.completed):a==='sweets'?list('sweet').filter(r=>r.value.ate&&r.value.id.slice(0,7)===month):list('weight');
 let lines=items.map(r=>{let v=r.value,id=v.date||v.id;return button('day:'+id,id+'   '+(v.kg?v.kg+' kg':v.description||title(v)))}).sort().join('<br>');
 modal(button('back','← Επιστροφή')+'<hr>'+(lines||'Καμία καταχώριση'));$('box').onclick=e=>{if(e.target.dataset.a){closeBox();act(e.target.dataset.a)}};return
 }
 draw()
}
document.body.onclick=e=>{let b=e.target.closest('[data-a]');if(b&&!$('box').contains(b)&&b.isConnected)act(b.dataset.a)};
$('page').onchange=e=>{let k=e.target.dataset.hide;if(!k)return;hidden=hidden.filter(x=>x!==k);if(!e.target.checked)hidden.push(k);try{localStorage.setItem('sidebar:'+user,JSON.stringify(hidden))}catch(x){}draw()};
$('create').onclick=()=>act('new:'+(tab==='calendar'?'note':tab));$('search').oninput=draw;$('sync').onclick=sync;
$('logout').onclick=async()=>{if(busy)return;login();await call('logout')};
function phase(s){modal('<div class="spin"></div><h3 style="text-align:center;margin-top:16px">'+E(s)+'</h3>')}
$('update').onclick=async()=>{if(busy)return;busy=true;phase('Έλεγχος έκδοσης…');try{$('ver').textContent=await call('update')+' (v'+version+')'}catch(e){$('ver').textContent=e}finally{closeBox();busy=false}};
setInterval(sync,20000);window.onfocus=()=>{if(loaded)sync()};
call('version').then(v=>{version=v;$('ver').textContent='Planner Mac v'+v});
call('session').then(enter).catch(()=>login());
