using System;
using System.IO;
using System.Net;
using System.Text;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Threading.Tasks;
[assembly:System.Reflection.AssemblyVersion("1.0.0.0")]
class Note {
 public string client,note;
 public bool done,pin;
 public int color;
 public long updated;
}
class Row {public string key,version;public Note value;}
class Reply {public string username,token,next;public Row[] records;}
class Release {public bool draft,prerelease;public string published_at;public string tag_name;public Asset[] assets;}
class Asset {public string name,digest,browser_download_url;public long size;}
class Planner:Form {
 const string Api="https://planner.asmylonas8.workers.dev/api/";
 const string Repo="Andrew201456/Planner";
 const string Ver="1.0.0";
 static Color bg=Color.FromArgb(16,18,28),panel=Color.FromArgb(32,35,51),purple=Color.FromArgb(101,74,216),muted=Color.FromArgb(175,181,205);
 static Color[] colors={Color.FromArgb(189,163,255),Color.Gold,Color.LightSkyBlue,Color.Aquamarine,Color.LightCoral};
 static string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PlannerDesktop");
 static string session=Path.Combine(dir,"session.bin");
 string token="",user="";
 List<Row> rows=new List<Row>();
 FlowLayoutPanel cards;
 TextBox search;
 ComboBox filter;
 Label status;
 Timer timer=new Timer{Interval=60000};
 bool busy=false;
 static void Style(Form f,int w,int h){
 f.Font=new Font("Segoe UI",10);f.BackColor=bg;f.ForeColor=Color.WhiteSmoke;f.Text="Planner  ·  Πελάτες";f.StartPosition=FormStartPosition.CenterScreen;f.ClientSize=new Size(w,h);f.AutoScaleMode=AutoScaleMode.Dpi;f.AutoScroll=true;
 }
 static T Add<T>(Control parent,T c,int x,int y,int w,int h,string text) where T:Control{
 c.SetBounds(x,y,w,h);c.Text=text;parent.Controls.Add(c);return c;
 }
 static Label L(Control p,string s,int x,int y,int w,int h,float size=10,bool bold=false){
 return Add(p,new Label{Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false},x,y,w,h,s);
 }
 static Button B(Control p,string s,int x,int y,int w,Action action,bool primary=false){
 var b=Add(p,new Button{FlatStyle=FlatStyle.Flat,BackColor=primary?purple:Color.FromArgb(47,51,73),Cursor=Cursors.Hand,UseMnemonic=false},x,y,w,36,s);
 b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>action();return b;
 }
 static TextBox Box(Control p,int x,int y,int w,string s=""){
 return Add(p,new TextBox{BackColor=panel,ForeColor=Color.White,Font=new Font("Segoe UI",12),BorderStyle=BorderStyle.FixedSingle},x,y,w,32,s);
 }
 static ComboBox SelectBox(Control p,int x,int y,int w,params string[] items){
 var c=Add(p,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=panel,ForeColor=Color.White},x,y,w,30,"");c.Items.AddRange(items);c.SelectedIndex=0;return c;
 }
 static void Clear(Control p){while(p.Controls.Count>0)p.Controls[0].Dispose();}
 static void Error(Exception e){MessageBox.Show(e.Message,"Planner",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
 async Task<T> Call<T>(string path,object body=null){
 using(var web=new WebClient{Encoding=Encoding.UTF8}){
 web.Headers["Content-Type"]="application/json";
 if(token!="")web.Headers["Authorization"]="Bearer "+token;
 var json=new JavaScriptSerializer{MaxJsonLength=8000000};
 try{
 string data=body==null?await web.DownloadStringTaskAsync(Api+path):await web.UploadStringTaskAsync(Api+path,path=="login"?"POST":"PUT",json.Serialize(body));
 return json.Deserialize<T>(data);
 }catch(WebException e){
 var r=e.Response as HttpWebResponse;
 int code=r==null?0:(int)r.StatusCode;
 if(code==401)throw new UnauthorizedAccessException(path=="login"?"Έλεγξε το όνομα και τον κωδικό.":"Η σύνδεση έληξε. Συνδέσου ξανά.");
 if(code==409)throw new Exception("Η σημείωση άλλαξε σε άλλο PC. Αντέγραψε το κείμενό σου και κάνε ανανέωση.");
 if(code==404)throw new Exception("Η υπηρεσία σημειώσεων δεν έχει ενεργοποιηθεί ακόμη στο Planner.");
 if(code==429)throw new Exception("Πολλές προσπάθειες. Δοκίμασε αργότερα.");
 throw new Exception("Αδυναμία επικοινωνίας με το Planner. "+e.Message);
 }
 }}
 void Forget(){token=user="";rows.Clear();if(File.Exists(session))File.Delete(session);}
 void Header(){
 L(this,"Planner",26,15,134,45,21,true);
 L(this,"v"+Ver,162,25,70,30).ForeColor=muted;
 B(this,"Έλεγχος για ενημερώσεις",ClientSize.Width-245,21,209,UpdateApp).Anchor=AnchorStyles.Top|AnchorStyles.Right;
 }
 void Login(){
 timer.Stop();Clear(this);Header();
 var box=Add(this,new Panel{BackColor=panel},(ClientSize.Width-420)/2,(ClientSize.Height-410)/2,420,410,"");box.Anchor=AnchorStyles.None;
 L(box,"Σημειώσεις πελατών",32,24,360,46,19,true);
 L(box,"Συνδέσου με τον λογαριασμό σου στο Planner.",34,73,365,30).ForeColor=muted;
 L(box,"Όνομα χρήστη",34,119,330,24);var name=Box(box,35,146,350);
 L(box,"Κωδικός",34,193,330,24);var pass=Box(box,35,221,350);pass.UseSystemPasswordChar=true;
 var remember=Add(box,new CheckBox(),35,270,330,28,"Να με θυμάσαι");
 AcceptButton=B(box,"Σύνδεση",35,330,350,async ()=>{
 if(busy||name.Text.Trim()==""||pass.Text=="")return;
 Enabled=false;busy=true;
 try{
 var r=await Call<Reply>("login",new{username=name.Text.Trim(),password=pass.Text,accountVersion=3});
 token=r.token;user=r.username;
 if(remember.Checked)File.WriteAllBytes(session,ProtectedData.Protect(Encoding.UTF8.GetBytes(token),null,DataProtectionScope.CurrentUser));
 else File.Delete(session);
 Home();
 }catch(Exception e){token="";Error(e);}
 finally{busy=false;Enabled=true;}
 if(token!="")await RefreshNotes();
 },true);name.Select();
 }
 void Home(){
 Clear(this);Header();AcceptButton=null;
 L(this,"ΠΕΛΑΤΕΣ    /    "+user,244,23,265,34,10,true).ForeColor=colors[0];
 B(this,"Αποσύνδεση",ClientSize.Width-375,21,116,()=>{if(!busy){Forget();Login();}}).Anchor=AnchorStyles.Top|AnchorStyles.Right;
 L(this,"Αναζήτηση",26,87,95,30).ForeColor=muted;
 search=Box(this,124,87,280);filter=SelectBox(this,416,88,174,"Όλες","Εκκρεμότητες","Ολοκληρωμένες");
 B(this,"Ανανέωση",604,83,100,async ()=>await RefreshNotes());
 B(this,"＋ Νέα σημείωση",ClientSize.Width-201,83,168,()=>Edit(null),true).Anchor=AnchorStyles.Top|AnchorStyles.Right;
 B(this,"Εξαγωγή",ClientSize.Width-133,128,100,()=>{
 if(busy)return;
 using(var save=new SaveFileDialog{FileName="Planner-"+user+".json",Filter="JSON|*.json"}){
 if(save.ShowDialog(this)==DialogResult.OK){
 try{File.WriteAllText(save.FileName,new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Serialize(rows.Select(x=>x.value).ToArray()),Encoding.UTF8);}catch(Exception ex){Error(ex);}
 }
 }
 }).Anchor=AnchorStyles.Top|AnchorStyles.Right;
 status=L(this,"Συγχρονισμός…",26,134,740,28);status.ForeColor=muted;
 cards=Add(this,new FlowLayoutPanel{AutoScroll=true},20,174,ClientSize.Width-40,ClientSize.Height-190,"");cards.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
 search.TextChanged+=(o,e)=>Render();filter.SelectedIndexChanged+=(o,e)=>Render();timer.Start();
 }
 void Render(){
 cards.SuspendLayout();Clear(cards);
 foreach(var r in rows.OrderByDescending(x=>x.value.pin).ThenBy(x=>x.value.done).ThenByDescending(x=>x.value.updated)){
 var n=r.value;
 if((filter.SelectedIndex==1&&n.done)||(filter.SelectedIndex==2&&!n.done)||(n.client+" "+n.note).IndexOf(search.Text.Trim(),StringComparison.CurrentCultureIgnoreCase)<0)continue;
 var card=new Panel{Width=292,Height=222,Margin=new Padding(8),BackColor=panel};cards.Controls.Add(card);
 var accent=colors[n.color];
 L(card,"",0,0,292,4).BackColor=accent;
 L(card,(n.pin?"★   ":"")+(n.done?"Ολοκληρώθηκε":"Εκκρεμότητα")+"   ·   "+new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddMilliseconds(n.updated).ToLocalTime().ToString("dd/MM  HH:mm"),14,12,270,23,9,true).ForeColor=accent;
 var title=L(card,n.client,14,39,265,34,14,true);
 var body=L(card,n.note,15,79,261,83);body.TextAlign=ContentAlignment.TopLeft;body.ForeColor=muted;
 foreach(var c in new[]{title,body}){c.Cursor=Cursors.Hand;c.Click+=(o,e)=>Edit(r);}
 B(card,n.pin?"★":"☆",14,173,42,async ()=>await Change(r,true)).ForeColor=accent;
 B(card,n.done?"Επαναφορά":"Ολοκλήρωση",62,173,119,async ()=>await Change(r,false));
 B(card,"Άνοιγμα",187,173,90,()=>Edit(r));
 }
 if(cards.Controls.Count==0)L(cards,rows.Count==0?"Δεν υπάρχουν σημειώσεις. Πάτησε «Νέα σημείωση» για να ξεκινήσεις.":"Δεν βρέθηκαν σημειώσεις.",0,0,650,55).ForeColor=muted;
 cards.ResumeLayout();
 }
 async Task RefreshNotes(){
 if(busy||token=="")return;busy=true;
 try{
 var result=new List<Row>();string after="";
 do{var page=await Call<Reply>("work?after="+after);result.AddRange(page.records);after=page.next;}while(!String.IsNullOrEmpty(after));
 rows=result;Render();Synced();
 }catch(UnauthorizedAccessException e){Forget();Login();Error(e);}
 catch(Exception e){status.Text=e.Message;}
 finally{busy=false;}
 }
 void Synced(){status.Text=rows.Count(x=>!x.value.done)+" εκκρεμότητες    ·    "+rows.Count+" σημειώσεις    ·    Αποθηκευμένα στο Planner    "+DateTime.Now.ToString("HH:mm");}
 async Task<bool> Save(Row old,Note value){
 if(busy)return false;busy=true;
 try{
 var row=await Call<Row>("work",new{key=old==null?Guid.NewGuid().ToString("N"):old.key,@base=old==null?null:old.version,value});
 if(old==null){search.Clear();filter.SelectedIndex=0;}if(old!=null)rows.Remove(old);if(value!=null)rows.Add(row);
 Render();Synced();return true;
 }catch(Exception e){status.Text="Η αλλαγή δεν αποθηκεύτηκε.";Error(e);return false;}
 finally{busy=false;}
 }
 async Task Change(Row r,bool pin){
 var n=r.value;
 await Save(r,new Note{client=n.client,note=n.note,color=n.color,pin=pin?!n.pin:n.pin,done=pin?n.done:!n.done});
 }
 void Edit(Row r){
 if(busy){status.Text="Συγχρονισμός… Δοκίμασε σε λίγο.";return;}
 timer.Stop();
 using(var f=new Form()){
 Style(f,520,490);f.StartPosition=FormStartPosition.CenterParent;f.FormBorderStyle=FormBorderStyle.FixedDialog;f.MaximizeBox=false;
 var n=r==null?new Note():r.value;
 L(f,"Πελάτης ή εταιρεία",24,14,450,30,12,true);var name=Box(f,26,52,466,n.client);name.MaxLength=200;
 L(f,"Τι ζήτησε ο πελάτης;",24,101,450,30);
 var body=Box(f,26,136,466,n.note);body.Multiline=true;body.Height=214;body.ScrollBars=ScrollBars.Vertical;body.MaxLength=20000;
 var color=SelectBox(f,26,371,170,"Λιλά","Κίτρινο","Μπλε","Μέντα","Κοραλλί");color.SelectedIndex=n.color;
 var pin=Add(f,new CheckBox{Checked=n.pin},218,369,140,30,"Καρφίτσωμα");
 var done=Add(f,new CheckBox{Checked=n.done},359,369,150,30,"Ολοκληρώθηκε");
 f.FormClosing+=(o,e)=>{if(busy)e.Cancel=true;};
 if(r!=null)B(f,"Διαγραφή",26,430,105,async ()=>{
 if(MessageBox.Show("Να διαγραφεί η σημείωση;","Planner",MessageBoxButtons.YesNo)==DialogResult.Yes){f.Enabled=false;if(await Save(r,null))f.Close();else f.Enabled=true;}
 }).ForeColor=colors[4];
 B(f,"Ακύρωση",232,430,108,()=>f.Close());
 B(f,"Αποθήκευση",350,430,142,async ()=>{
 if(name.Text.Trim()==""||body.Text.Trim()==""){MessageBox.Show("Συμπλήρωσε πελάτη και σημείωση.");return;}
 f.Enabled=false;
 if(await Save(r,new Note{client=name.Text.Trim(),note=body.Text.Trim(),color=color.SelectedIndex,pin=pin.Checked,done=done.Checked}))f.Close();else f.Enabled=true;
 },true);
 f.ShowDialog(this);
 }timer.Start();
 }

 async void UpdateApp(){
 if(busy)return;busy=true;Enabled=false;
 string path=Application.ExecutablePath,temp=path+"."+Guid.NewGuid().ToString("N")+".download";
 using(var progress=new Form()){
 Style(progress,420,108);progress.ControlBox=false;progress.StartPosition=FormStartPosition.CenterParent;
 var line=L(progress,"Έλεγχος έκδοσης…",15,10,380,36);
 var bar=Add(progress,new ProgressBar(),17,58,380,18,"");progress.Show(this);
 try{
 using(var web=new WebClient{Encoding=Encoding.UTF8}){
 web.Headers["User-Agent"]="PlannerDesktop/"+Ver;
 var releases=new JavaScriptSerializer().Deserialize<Release[]>(await web.DownloadStringTaskAsync("https://api.github.com/repos/"+Repo+"/releases?per_page=100"));
 var rel=releases.OrderByDescending(x=>x.published_at).FirstOrDefault(x=>x.tag_name.StartsWith("desktop-v",StringComparison.Ordinal)&&System.Text.RegularExpressions.Regex.IsMatch(x.tag_name,@"^desktop-v\d+\.\d+\.\d+$")&&!x.prerelease&&!x.draft);
 if(rel==null)throw new Exception("Δεν υπάρχει ακόμη δημοσιευμένη έκδοση Desktop.");
 var v=new Version(rel.tag_name.Substring(9));
 if(v<=new Version(Ver)){MessageBox.Show("Έχεις την τελευταία έκδοση, v"+Ver);return;}
 var asset=rel.assets.Single(a=>a.name=="Planner.exe");
 if(asset.browser_download_url!="https://github.com/"+Repo+"/releases/download/"+rel.tag_name+"/Planner.exe"||asset.size<1000||asset.size>50000000||String.IsNullOrEmpty(asset.digest))throw new Exception("Αδυναμία επαλήθευσης έκδοσης.");
 if(MessageBox.Show("Να εγκατασταθεί η έκδοση "+v+";","Planner",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
 web.DownloadProgressChanged+=(o,e)=>{if(!progress.IsDisposed){bar.Value=Math.Max(0,Math.Min(100,e.ProgressPercentage));line.Text="Λήψη v"+v+"   "+bar.Value+"%";}};
 await web.DownloadFileTaskAsync(asset.browser_download_url,temp);
 using(var sha=SHA256.Create()){
 if(new FileInfo(temp).Length!=asset.size||asset.digest!="sha256:"+BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(temp))).Replace("-","").ToLowerInvariant())throw new Exception("Αποτυχία ελέγχου SHA-256.");
 }
 line.Text="Εγκατάσταση…";
 string backup=path+"."+Guid.NewGuid().ToString("N")+".old";
 File.Move(path,backup);
 try{File.Move(temp,path);Process.Start(path);}
 catch{if(File.Exists(path))File.Move(path,temp);File.Move(backup,path);throw;}
 busy=false;Application.Exit();
 }
 }catch(Exception e){Error(e);}
 finally{busy=false;if(!IsDisposed)Enabled=true;try{File.Delete(temp);}catch(IOException){}}
 }}
 Planner(){
 Style(this,1010,690);MinimumSize=new Size(942,590);
 FormClosing+=(o,e)=>{if(busy&&e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
 timer.Tick+=async(o,e)=>{if(WindowState!=FormWindowState.Minimized)await RefreshNotes();};
 Shown+=async(o,e)=>{
 Login();
 if(!File.Exists(session))return;
 busy=true;Enabled=false;
 try{
 token=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(session),null,DataProtectionScope.CurrentUser));
 user=(await Call<Reply>("session")).username;Home();
 }catch(UnauthorizedAccessException){Forget();}
 catch(Exception ex){token="";Error(ex);}
 finally{busy=false;Enabled=true;}
 if(token!="")await RefreshNotes();
 };
 }
 [STAThread] static void Main(){
 ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
 Directory.CreateDirectory(dir);Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
 Application.Run(new Planner());
 }
}
