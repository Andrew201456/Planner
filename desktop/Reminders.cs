using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

sealed partial class Planner {
    readonly DispatcherTimer alarmTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};
    readonly HashSet<string> sent=new HashSet<string>();
    Forms.NotifyIcon tray;
    bool quit;

    static string ClockText(string input){
        DateTime clock;
        return DateTime.TryParseExact((input??"").Trim(),new[]{"H:mm","HH:mm","HHmm","Hmm"},
            CultureInfo.InvariantCulture,DateTimeStyles.None,out clock)
            ?clock.ToString("HH:mm",CultureInfo.InvariantCulture):"";
    }
    static bool StartUtc(string date,string time,out DateTime utc){
        utc=DateTime.MinValue;
        DateTime local;
        if(!DateTime.TryParseExact(date+" "+time,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,
            DateTimeStyles.None,out local)||TimeZoneInfo.Local.IsInvalidTime(local))return false;
        utc=TimeZoneInfo.ConvertTimeToUtc(local);
        return true;
    }
    void PreviewAlarm(){
        var text=Input("EventTime").Text;
        Show("TimeHint",text=="");Show("ClearTime",text!="");
        string preview="";
        if(eventDate.HasValue&&Get<CheckBox>("Remind").IsChecked==true){
            DateTime start;
            if(!StartUtc(Iso(eventDate.Value),ClockText(text),out start))preview="Βάλε ώρα, π.χ. 14:30";
            else if(start<=DateTime.UtcNow)preview="Η ώρα έχει περάσει";
            else if(start<=DateTime.UtcNow.AddMinutes(SelectedLead()))preview="Άμεση ειδοποίηση";
            else preview="Ειδοποίηση  ·  "+start.AddMinutes(-SelectedLead()).ToLocalTime().ToString("dd MMM HH:mm",Greek);
        }
        Label("AlarmPreview").Text=preview;
    }
    bool ReadSchedule(Note n){
        string raw=Input("EventTime").Text.Trim();
        n.eventTime=n.date==""?"":ClockText(raw);
        n.remind=n.date!=""&&Get<CheckBox>("Remind").IsChecked==true;
        DateTime start;
        if(n.date!=""&&(raw!=""||n.remind)&&!StartUtc(n.date,n.eventTime,out start)){
            Alert("EditError","Βάλε έγκυρη ώρα, π.χ. 14:30.");Input("EventTime").Focus();return false;
        }
        if(n.remind&&!n.done&&StartUtc(n.date,n.eventTime,out start)&&start<=DateTime.UtcNow&&
           (editing==null||!editing.value.remind||editing.value.date!=n.date||editing.value.eventTime!=n.eventTime)){
            Alert("EditError","Για υπενθύμιση διάλεξε μελλοντική ημερομηνία και ώρα.");return false;
        }
        return true;
    }
    static bool FutureAlarm(Note n,DateTime now){
        DateTime start;
        return n.remind&&!n.done&&StartUtc(n.date,n.eventTime,out start)&&start>now;
    }
    static bool Due(Note n,DateTime now,int minutes=30){
        DateTime start;
        return n.remind&&!n.done&&StartUtc(n.date,n.eventTime,out start)&&start>now&&start-now<=TimeSpan.FromMinutes(minutes);
    }
    void RestorePlanner(){
        window.Show();
        if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;
        window.Activate();
    }
    void DisposeTray(){
        if(tray==null)return;
        tray.Visible=false;
        if(tray.ContextMenuStrip!=null)tray.ContextMenuStrip.Dispose();
        if(tray.Icon!=null)tray.Icon.Dispose();
        tray.Dispose();tray=null;
    }
    bool EnsureTray(){
        if(tray!=null)return true;
        try{
            tray=new Forms.NotifyIcon();
            tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(AssemblyPath());
            if(tray.Icon==null)throw new InvalidOperationException();
            tray.Text="Planner · Υπενθυμίσεις";
            tray.ContextMenuStrip=new Forms.ContextMenuStrip();
            tray.ContextMenuStrip.Items.Add("Άνοιγμα Planner",null,(s,e)=>RestorePlanner());
            tray.ContextMenuStrip.Items.Add("Έξοδος και διακοπή ειδοποιήσεων",null,(s,e)=>{
                if(busy||updating||Visible("Confirm")||Visible("Form")||Visible("Overlay")){RestorePlanner();return;}
                quit=true;window.Close();
            });
            tray.DoubleClick+=(s,e)=>RestorePlanner();
            tray.BalloonTipClicked+=(s,e)=>RestorePlanner();
            tray.Visible=true;
            return true;
        }catch(Exception){DisposeTray();Status("Δεν ενεργοποιήθηκαν οι ειδοποιήσεις Windows.","#FFCB79");return false;}
    }
    static string AssemblyPath(){return System.Reflection.Assembly.GetExecutingAssembly().Location;}
    // Older web editors rebuild notes without desktop fields. Only recover
    // an omitted schedule for the same account, record and calendar day.
    Dictionary<string,string> scheduleCache;
    void RestoreSchedules(List<Row> records){
        string path=Path.ChangeExtension(SidebarPath(),"times");
        if(scheduleCache==null){
            scheduleCache=new Dictionary<string,string>();
            try{
                if(File.Exists(path))foreach(string line in File.ReadAllLines(path)){
                    var pair=line.Split('|');
                    if(pair.Length==2)scheduleCache[pair[0]]=pair[1];
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        var next=new Dictionary<string,string>();
        foreach(var r in records){
            if(r.source==null||String.IsNullOrEmpty(r.value.date))continue;
            string saved;
            if(!r.source.ContainsKey("eventTime")&&scheduleCache.TryGetValue(r.key,out saved)&&
                saved.Length==17&&saved.StartsWith(r.value.date+" ",StringComparison.Ordinal)){
                r.value.eventTime=ClockText(saved.Substring(11,5));
                r.value.remind=r.value.eventTime!=""&&saved.EndsWith("1",StringComparison.Ordinal);
                r.source["eventTime"]=r.value.eventTime;r.source["remind30"]=r.value.remind;
            }
            if(!String.IsNullOrEmpty(r.value.eventTime))
                next[r.key]=r.value.date+" "+r.value.eventTime+(r.value.remind?"1":"0");
        }
        if(next.Count==scheduleCache.Count&&next.All(x=>scheduleCache.ContainsKey(x.Key)&&scheduleCache[x.Key]==x.Value))return;
        scheduleCache=next;
        try{File.WriteAllLines(path,next.Select(x=>x.Key+"|"+x.Value));}
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
    // Atomic per-user receipts also prevent duplicate alerts from two open copies.
    string Receipt(Row r){
        using(var sha=SHA256.Create()){
            var key=user+"|"+r.key+"|"+r.value.date+"|"+r.value.eventTime;
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-","");
        }
    }
    bool Claim(string id){
        if(!sent.Add(id))return false;
        string folder=Path.Combine(dir,"reminders"),path=Path.Combine(folder,id+".sent");
        try{
            Directory.CreateDirectory(folder);
            using(File.Open(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){}
        }catch(IOException){return !File.Exists(path);}
        catch(UnauthorizedAccessException){return true;}
        return true;
    }
    void CheckAlarms(){
        if(!loaded||busy||updating||quit||token=="")return;
        DateTime now=DateTime.UtcNow;
        var due=rows.Where(r=>Due(r.value,now,LeadFor(r))&&!sent.Contains(Receipt(r))).OrderBy(r=>r.value.date).ThenBy(r=>r.value.eventTime).ToList();
        if(due.Count==0||!EnsureTray())return;
        var batch=due.Where(r=>Claim(Receipt(r))).ToList();
        if(batch.Count==0)return;
        string message=String.Join(Environment.NewLine,batch.Take(3).Select(r=>{
            string title=Title(r).Trim();
            if(title=="")title="Συμβάν";
            return r.value.eventTime+"   "+(title.Length>55?title.Substring(0,54)+"…":title);
        }));
        if(batch.Count>3)message+=Environment.NewLine+"+"+(batch.Count-3)+" ακόμη";
        try{tray.ShowBalloonTip(10000,"Planner · Υπενθύμιση",message,Forms.ToolTipIcon.Info);}
        catch(Exception){Status("Αποτυχία ειδοποίησης Windows.","#FFCB79");}
    }
}
