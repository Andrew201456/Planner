using System;
using System.IO;
using System.Net;
using System.Text;

using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Markup;
using System.Reflection;
using System.Globalization;
using Microsoft.Win32;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Threading.Tasks;
[assembly:System.Reflection.AssemblyVersion("1.5.2.0")]
class Note {
 public string client,note,date,bookId;public bool[] checks;
 public bool done,pin,remind;
 public string eventTime;
 public int color;
 public long updated;
}
class Cloud {public string key,version;public Dictionary<string,object> value;}
class CloudPage {public Cloud[] records;public string next;}
class Row {public Dictionary<string,object> source;public string key,version;public Note value;}
class Reply {public string username,token,next;public Row[] records;}
class Release {public bool draft,prerelease;public string published_at;public string tag_name;public Asset[] assets;}
class Asset {public string name,digest,browser_download_url;public long size;}

// Keep the wire field "client" so previous versions share these notes.
sealed partial class Planner {
    const string Api="https://planner.asmylonas8.workers.dev/api/";
    const string Repo="Andrew201456/Planner";
    static readonly Version VersionNumber = Assembly.GetExecutingAssembly().GetName().Version;
    static readonly string Ver = VersionNumber.ToString(3);
    static readonly string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PlannerDesktop");
    static readonly string session=Path.Combine(dir,"session.bin");
    static readonly string[] ColorsHex={"#B29AFC","#FFCB79","#7BBBFF","#6DE0BF","#FF8E9E"};
    static readonly string[] ColorNames={"Λιλά","Κίτρινο","Μπλε","Μέντα","Κοραλλί"};
    static readonly string[] Sections={"Ενεργές","Καρφιτσωμένες","Σήμερα","Ολοκληρωμένες"};
    static readonly string[] Symbols={"notes","pin","calendar","check"};
    readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(10)};
    readonly Window window;
    string token="", user="";
    List<Row> rows=new List<Row>();
    bool busy, loading, loaded, listMode, updating, changed;
    int section, filter=-1, editColor;
    Row editing;
    T Get<T>(string name) where T:class {var control=window.FindName(name) as T;if(control==null)throw new InvalidOperationException("Missing control: "+name);return control;}
    Button Btn(string name){return Get<Button>(name);}
    TextBlock Label(string name){return Get<TextBlock>(name);}
    TextBox Input(string name){return Get<TextBox>(name);}
    void Show(string name,bool on){Get<UIElement>(name).Visibility=on?Visibility.Visible:Visibility.Collapsed;}
    bool Visible(string name){return Get<UIElement>(name).Visibility==Visibility.Visible;}
    static SolidColorBrush Ink(string hex){
        var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;
    }
    void Message(string s){MessageBox.Show(window,s,"Planner",MessageBoxButton.OK,MessageBoxImage.Information);}
    static void Fade(UIElement item){
        if(SystemParameters.ClientAreaAnimation)
            item.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(165)){FillBehavior=FillBehavior.Stop});
    }

    static void Enter(FrameworkElement item){
        if(!SystemParameters.ClientAreaAnimation)return;
        Fade(item);
        var move=new TranslateTransform();
        item.RenderTransform=move;
        move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(9,0,TimeSpan.FromMilliseconds(205)){
            EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }
    void Transition(){
        if(tab!=0)Enter(Get<StackPanel>("Page"));
        else if(Visible("Empty"))Enter(Get<Grid>("Empty"));
        else Enter(Get<WrapPanel>("Cards"));
    }
    static readonly Dictionary<string,string> Paths=new Dictionary<string,string>{
        {"undo","M9 4 L3 10 L9 16 M4 10 H14 Q21 10 21 18 V20"},
        {"plus","M12 5 V19 M5 12 H19"},
        {"search","M17.5 10.5 A7 7 0 1 1 3.5 10.5 A7 7 0 1 1 17.5 10.5 M16 16 L21 21"},
        {"notes","M6 3 H18 Q20 3 20 5 V15 L14 21 H6 Q4 21 4 19 V5 Q4 3 6 3 Z M14 21 V16 Q14 15 15 15 H20 M8 8 H16 M8 12 H13"},
        {"pin","M14 3 L21 10 L18 10 L14 15 L14 19 L5 10 L9 10 L14 6 Z M9.5 14.5 L3 21"},
        {"clock","M21 12 A9 9 0 1 1 3 12 A9 9 0 1 1 21 12 M12 7 V12 L15 14"},
        {"check","M21 12 A9 9 0 1 1 3 12 A9 9 0 1 1 21 12 M8 12 L11 15 L16.5 9.5"},
        {"tick","M5 12 L10 17 L19 7"},
        {"export","M12 3 V15 M7 10 L12 15 L17 10 M4 15 V19 Q4 21 6 21 H18 Q20 21 20 19 V15"},
        {"update","M3 10 A9 9 0 1 1 4.5 17 M3 5 V10 H8 M12 16 V8 M9 11 L12 8 L15 11"},
        {"refresh","M3 10 A9 9 0 0 1 19 6 L21 10 M21 5 V10 H16 M21 14 A9 9 0 0 1 5 18 L3 14 M3 19 V14 H8"},
        {"out","M10 4 H5 Q3 4 3 6 V18 Q3 20 5 20 H10 M10 12 H21 M17 8 L21 12 L17 16"},
        {"grid","M4 4 H10 V10 H4 Z M14 4 H20 V10 H14 Z M4 14 H10 V20 H4 Z M14 14 H20 V20 H14 Z"},
        {"list","M4 6 H5 M9 6 H20 M4 12 H5 M9 12 H20 M4 18 H5 M9 18 H20"},
        {"min","M5 12 H19"},{"max","M5 5 H19 V19 H5 Z"},{"restore","M5 9 H15 V19 H5 Z M9 6 V5 H19 V15 H18"},
        {"close","M5 5 L19 19 M5 19 L19 5"},
        {"user","M16 8 A4 4 0 1 1 8 8 A4 4 0 1 1 16 8 M4 20 Q4 14 12 14 Q20 14 20 20"},
        {"lock","M5 10 H19 V21 H5 Z M8 10 V7 A4 4 0 0 1 16 7 V10 M12 14 V17"},
        {"trash","M3 6 H21 M9 6 V3 H15 V6 M6 6 L7 21 H17 L18 6 M10 10 V17 M14 10 V17"}
    };
    static FrameworkElement Icon(string id,double size){
        var p=new System.Windows.Shapes.Path{
            Data=Geometry.Parse(Paths[id]),StrokeThickness=1.8,StrokeStartLineCap=PenLineCap.Round,
            StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round
        };
        p.SetBinding(System.Windows.Shapes.Shape.StrokeProperty,new System.Windows.Data.Binding("Foreground"){
            RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor,typeof(Control),1)});
        return new Viewbox{Width=size,Height=size,Child=new Grid{Width=24,Height=24,Children={p}}};
    }
    static FrameworkElement Caption(string icon,string title,double size=18){
        var line=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        line.Children.Add(Icon(icon,size));
        line.Children.Add(new TextBlock{Text=title,Margin=new Thickness(9,0,0,0),VerticalAlignment=VerticalAlignment.Center});
        return line;
    }
    void Click(string name, Action fn){
        var b=Btn(name);
        if(b.ToolTip!=null)System.Windows.Automation.AutomationProperties.SetName(b,b.ToolTip.ToString());
        b.Click+=(s,e)=>fn();
    }
    void Chrome(){
        var max=window.WindowState==WindowState.Maximized;
        Get<Border>("Root").Margin=max?new Thickness(7):new Thickness(0);
        Btn("Max").Content=Icon(max?"restore":"max",16);
        Btn("Max").ToolTip=max?"Επαναφορά":"Μεγιστοποίηση";
    }
    public Planner(){
        var asm=Assembly.GetExecutingAssembly();
        using(var stream=asm.GetManifestResourceStream("Planner.xaml"))window=(Window)XamlReader.Load(stream);
        using(var stream=asm.GetManifestResourceStream("Planner.png")){
            var bitmap=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            window.Icon=Get<Image>("Logo").Source=Get<Image>("LoginLogo").Source=bitmap;
        }
        window.Height=Math.Min(window.Height,SystemParameters.WorkArea.Height-20);
        window.Width=Math.Min(window.Width,SystemParameters.WorkArea.Width-20);
        Btn("Min").Content=Icon("min",17);Btn("Exit").Content=Icon("close",17);
        Btn("Exit").MouseEnter+=(s,e)=>Btn("Exit").Background=Ink("#C34459");
        Btn("Exit").MouseLeave+=(s,e)=>Btn("Exit").Background=Brushes.Transparent;
        Chrome();
        Click("Min",()=>window.WindowState=WindowState.Minimized);
        Click("Max",()=>window.WindowState=window.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized);
        Click("Exit",()=>window.Close());
        window.StateChanged+=(s,e)=>Chrome();
        window.Closing+=(s,e)=>{if(busy||updating||Visible("Confirm"))e.Cancel=true;
            else if(changed&&(Visible("Form")||Visible("Overlay"))){e.Cancel=true;AskDiscard(()=>window.Close());}};
        window.Closing+=(s,e)=>{
            if(e.Cancel||quit||!loaded||!rows.Any(r=>FutureAlarm(r.value,DateTime.UtcNow)))return;
            if(!EnsureTray())return;
            e.Cancel=true;
            if(Visible("ClockLayer"))CloseClock();
            if(Visible("DateLayer"))CloseDate();
            if(Visible("Overlay"))CloseEdit();
            if(Visible("Form"))CloseForm();
            window.Dispatcher.BeginInvoke(new Action(()=>{if(!quit&&loaded)window.Hide();}));
        };
        window.Closed+=(s,e)=>{timer.Stop();alarmTimer.Stop();DisposeTray();};
        window.PreviewKeyDown+=Keyboard;
        BindClock();
        Get<ContentControl>("SearchIcon").Content=Icon("search",19);
        Get<ContentControl>("UserIcon").Content=Icon("user",20);
        Get<ContentControl>("KeyIcon").Content=Icon("lock",20);
        Btn("ResetSearch").Content=Icon("close",16);
        Get<ContentControl>("NoteGlyph").Content=Icon("notes",19);
        Btn("Save").Content=Caption("tick","Αποθήκευση",16);
        Btn("CloseEdit").Content=Icon("close",18);
        Btn("Create").Content=Caption("plus","Νέα σημείωση",21);
        Btn("Create").ToolTip="Νέα σημείωση (Ctrl+N)";
        Btn("Delete").Content=Caption("trash","Διαγραφή");
        Btn("Logout").Content=Icon("out",19);
        Btn("Tiles").Content=Icon("grid",19);
        Btn("List").Content=Icon("list",19);
        Btn("Refresh").Content=Caption("refresh","Συγχρονισμός",16);
        Btn("Export").Content=Caption("export","Εξαγωγή");
        Btn("Updates").Content=Caption("refresh","Έλεγχος νέων εκδόσεων",15);
        Label("VersionStatus").Text="Εγκατεστημένη έκδοση (v"+Ver+")";
        Get<Image>("UpdateIcon").Source=Get<Image>("Logo").Source;
        InitViews();
        Btn("LoginUpdate").Content=Caption("update","Έλεγχος για ενημερώσεις   ·   v"+Ver,16);
        Click("Login",()=>Login(false));Click("Logout",Logout);
        Click("Export",Export);Click("Updates",UpdateApp);Click("LoginUpdate",UpdateApp);
        Click("Refresh",async ()=>await Sync());
        Click("Create",CreateItem);
        Click("Archive",()=>SelectSection(section==3?0:3));
        Click("Start",()=>{
            if(!loaded)Retry();
            else if(section==0&&filter<0&&Input("Search").Text.Trim()=="")Edit(null);
            else {
                if(filter<0&&Input("Search").Text.Trim()=="")section=0;
                filter=-1;Input("Search").Clear();Render();Transition();
            }
        });
        Click("Tiles",()=>SetMode(false));Click("List",()=>SetMode(true));
        Click("ResetSearch",()=>{Input("Search").Clear();Input("Search").Focus();});
        Click("Cancel",CloseEdit);Click("CloseEdit",CloseEdit);
        Click("Save",SaveEditor);Click("Delete",Delete);
        Input("Search").TextChanged+=(s,e)=>{
            var empty=Input("Search").Text.Length==0;
            Show("Hint",empty);Show("Shortcut",empty);Show("ResetSearch",!empty);
            Render();
        };
        foreach(string key in new[]{"Subject","Body"}){
            Input(key).TextChanged+=(s,e)=>{changed=true;Show(key=="Subject"?"TitleHint":"BodyHint",Input(key).Text.Length==0);};
        }
        foreach(string key in new[]{"Pin","Done"})Get<CheckBox>(key).Click+=(s,e)=>changed=true;
        Get<ScrollViewer>("Scroll").SizeChanged+=(s,e)=>{if(e.WidthChanged)Fit();};
        Get<Grid>("Empty").SizeChanged+=(s,e)=>{
            Get<Viewbox>("Art").Height=Math.Max(75,Math.Min(216,e.NewSize.Height-157));
        };
        timer.Tick+=async(s,e)=>{
            if(loaded&&tab==0&&lastDay!=Iso(DateTime.Today))Render(false);
            await Sync(true);
        };
        alarmTimer.Tick+=(s,e)=>CheckAlarms();
        window.Activated+=async(s,e)=>{if(loaded)await Sync(true);};
        SetMode(false);
        window.ContentRendered+=(s,e)=>{if(File.Exists(session))Login(true);else Input("Name").Focus();};
    }

    void BindClock(){
        var hours=Get<ListBox>("ClockHour");
        var minutes=Get<ListBox>("ClockMinute");
        for(int i=0;i<60;i++){
            string value=i.ToString("00",CultureInfo.InvariantCulture);
            if(i<24)hours.Items.Add(value);
            minutes.Items.Add(value);
        }
        SelectionChangedEventHandler refresh=(s,e)=>{
            Label("ClockValue").Text=hours.SelectedItem+":"+minutes.SelectedItem;
        };
        hours.SelectionChanged+=refresh;minutes.SelectionChanged+=refresh;
        Click("PickTime",OpenClock);
        Input("EventTime").PreviewMouseLeftButtonDown+=(s,e)=>{e.Handled=true;OpenClock();};
        var layer=Get<Grid>("ClockLayer");
        layer.MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==layer){e.Handled=true;CloseClock();}};
        Click("ClockCancel",CloseClock);
        Click("ClockApply",ApplyClock);
    }
    void OpenClock(){
        var hour=Get<ListBox>("ClockHour");
        var minute=Get<ListBox>("ClockMinute");
        string time=ClockText(Input("EventTime").Text);
        if(String.IsNullOrEmpty(time))time=DateTime.Now.ToString("HH:mm",CultureInfo.InvariantCulture);
        hour.SelectedItem=time.Substring(0,2);
        minute.SelectedItem=time.Substring(3,2);
        var layer=Get<Grid>("ClockLayer");
        Show("ClockLayer",true);Enter(layer);layer.UpdateLayout();
        hour.ScrollIntoView(hour.SelectedItem);minute.ScrollIntoView(minute.SelectedItem);
        hour.Focus();
    }
    void CloseClock(){
        Show("ClockLayer",false);
        Input("EventTime").Focus();Input("EventTime").SelectAll();
    }
    void ApplyClock(){
        var hour=Get<ListBox>("ClockHour");
        var minute=Get<ListBox>("ClockMinute");
        if(hour.SelectedIndex<0||minute.SelectedIndex<0)return;
        Input("EventTime").Text=hour.SelectedItem+":"+minute.SelectedItem;
        CloseClock();
    }
    void Keyboard(object sender,KeyEventArgs e){
        if(Visible("ClockLayer")){
            if(e.Key==Key.Escape){CloseClock();e.Handled=true;}
            else if(e.Key==Key.Enter&&!(e.OriginalSource is Button)){ApplyClock();e.Handled=true;}
            return;
        }
        if(Visible("DateLayer")){
            if(e.Key==Key.Escape){CloseDate();e.Handled=true;}
            else if(e.Key==Key.PageUp||e.Key==Key.PageDown){MoveMonth(e.Key==Key.PageUp?-1:1);e.Handled=true;}
            else if(e.Key==Key.Enter&&System.Windows.Input.Keyboard.Modifiers!=ModifierKeys.None)e.Handled=true;
            return;
        }
        if(Visible("Confirm")){if(e.Key==Key.Escape){Resolve(false);e.Handled=true;}return;}
        if(updating||busy||!Visible("Dashboard"))return;
        if(Get<ComboBox>("Notebook").IsDropDownOpen)return;
        bool ctrl=System.Windows.Input.Keyboard.Modifiers==ModifierKeys.Control;
        if(Visible("Form")){if(e.Key==Key.Escape)CancelForm();else return;}else if(Visible("Overlay")){
            if(e.Key==Key.Escape)CloseEdit();
            else if(ctrl&&e.Key==Key.Enter)SaveEditor();
            else return;
        }else if(ctrl&&e.Key==Key.N)CreateItem();
        else if(ctrl&&tab==0&&e.Key==Key.H)SelectSection(section==3?0:3);
        else if(ctrl&&(e.Key==Key.F||e.Key==Key.K)){Input("Search").Focus();Input("Search").SelectAll();}
        else if(e.Key==Key.Escape)Reset();
        else if(e.Key==Key.F5)Retry();
        else return;
        e.Handled=true;
    }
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
   
    void Alert(string name,string text){
        Label(name).Text=text;Show(name,text.Length>0);
    }
    void Logout(){
        if(busy||loading||updating)return;
        try{File.Delete(session);}catch(Exception ex){Message(ex.Message);return;}
        alarmTimer.Stop();scheduleCache=null;sent.Clear();DisposeTray();if(!window.IsVisible)RestorePlanner();
        timer.Stop();books.Clear();all.Clear();tab=0;bookFilter=null;day=DateTime.Today;Get<StackPanel>("Page").Children.Clear();legacyRead=DateTime.MinValue;token=user="";rows.Clear();loaded=false;
        Show("Dashboard",false);Show("SignIn",true);
        Label("Username").Text=Label("Avatar").Text="";
        Input("Name").Clear();Get<PasswordBox>("Pass").Clear();
        Get<CheckBox>("Remember").IsChecked=false;
        Reset();Input("Name").Focus();
    }
    async void Login(bool restore){
        if(!Visible("SignIn")||busy||updating)return;
        var name=Input("Name").Text.Trim();var pass=Get<PasswordBox>("Pass");
        if(!restore&&(name==""||pass.Password=="")){Alert("LoginError","Συμπλήρωσε όνομα χρήστη και κωδικό.");return;}
        busy=true;Alert("LoginError","");Get<Grid>("SignIn").IsEnabled=false;
        Btn("Login").Content="Σύνδεση…";
        try{
            if(restore){
                token=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(session),null,DataProtectionScope.CurrentUser));
                user=(await Call<Reply>("session")).username;
            }else{
                var result=await Call<Reply>("login",new{username=name,password=pass.Password,accountVersion=3});
                token=result.token;user=result.username;
                if(Get<CheckBox>("Remember").IsChecked==true)
                    File.WriteAllBytes(session,ProtectedData.Protect(Encoding.UTF8.GetBytes(token),null,DataProtectionScope.CurrentUser));
                else File.Delete(session);
            }
            pass.Clear();
        }catch(Exception ex){
            token=user="";
            Alert("LoginError",ex.Message);
            return;
        }finally{
            Get<Grid>("SignIn").IsEnabled=true;busy=false;Btn("Login").Content="Σύνδεση";
        }
        Home();await Sync();
    }
    void Home(){
        ReadSidebar();
        Label("Username").Text=user;Label("Username").ToolTip=user;
        Label("Avatar").Text=user.Substring(0,1).ToUpperInvariant();
        Show("SignIn",false);Show("Dashboard",true);Reset();Fade(Get<Grid>("Dashboard"));timer.Start();alarmTimer.Start();
    }
    void Status(string text,string color){
        Label("Status").Text=text;Label("Status").ToolTip=text;
        Get<System.Windows.Shapes.Ellipse>("StateDot").Fill=Ink(color);
    }
    void Synced(){Status("Συγχρονίστηκε στις "+DateTime.Now.ToString("HH:mm"),"#72DEC3");}
    async void Retry(){await Sync();}
    Dictionary<string,int> books=new Dictionary<string,int>();
    static long NowMs(){return (DateTime.UtcNow.Ticks-621355968000000000L)/10000;}
    static int BookColor(string name){
        switch(name){case "butter":case "apricot":return 1;case "sky":return 2;
            case "sage":return 3;case "rose":return 4;default:return 0;}
    }
    static IEnumerable<Dictionary<string,object>> Items(Dictionary<string,object> data){
        return ((System.Collections.IEnumerable)data["items"]).Cast<Dictionary<string,object>>();
    }
    static bool Checklist(Row r){return r!=null&&S(r.source,"kind")=="list";}
    static string ListText(Row r){return String.Join("\n",Items(r.source).Select(i=>(Yes(i,"done")?"[x] ":"[ ] ")+S(i,"label")));}
    static string Lines(string text){return text.Replace("\r\n","\n").Replace('\r','\n');}
    static Row FromCloud(Cloud c,Dictionary<string,int> colors){
        var d=c.value;
        int color;
        if(!colors.TryGetValue((string)d["bookId"],out color))color=2;
        if(d.ContainsKey("desktopColor") && d["desktopColor"] is int && (int)d["desktopColor"]>=0 && (int)d["desktopColor"]<5)
            color=(int)d["desktopColor"];
        var n=new Note{date=(string)d["date"],bookId=(string)d["bookId"],client=(string)d["title"],note=(string)d["text"],updated=Convert.ToInt64(d["updated"]),
            color=color,pin=d.ContainsKey("desktopPin")&&true.Equals(d["desktopPin"]),
            done=d.ContainsKey("completed")&&true.Equals(d["completed"])};
        n.eventTime=ClockText(S(d,"eventTime"));
        n.remind=n.eventTime!=""&&Yes(d,"remind30");
        if((string)d["kind"]=="list")n.note=String.Join("\n",Items(d).Select(i=>(string)i["label"]));
        return new Row{key=c.key,version=c.version,value=n,source=d};
    }
    static Dictionary<string,object> Payload(Row old,Note n,string id,long now,string book){
        if(n==null)return null;
        var d=old==null?new Dictionary<string,object>{{"id",id},{"kind","text"},{"date",""},{"bookId",book},
            {"items",new object[0]},{"text",""}}:new Dictionary<string,object>(old.source);
        if(n.date!=null)d["date"]=n.date;
        if(n.bookId!=null)d["bookId"]=n.bookId;
        // A pin or completion toggle has no editor fields. Keep its saved schedule.
        if(n.eventTime!=null){
            d["eventTime"]=n.eventTime;d["remind30"]=n.eventTime!=""&&n.remind;
        }
        d["title"]=n.client;d["updated"]=now;d["completed"]=n.done;
        d["desktopPin"]=n.pin;
        if(old==null||old.value.color!=n.color)d["desktopColor"]=n.color;
        if((string)d["kind"]=="list"){
            if(n.checks!=null||Lines(n.note)!=Lines(old.value.note)){
                // Preserve checked states, even for repeated labels and reordered rows.
                var groups=Items(d).GroupBy(i=>(string)i["label"]).ToDictionary(g=>g.Key,g=>new Queue<Dictionary<string,object>>(g));
                var items=new List<Dictionary<string,object>>();
                int lineIndex=-1;
                foreach(var label in Lines(n.note).Split('\n')){
                    lineIndex++;if(label.Length==0&&n.checks==null)continue;
                    Queue<Dictionary<string,object>> q;
                    var item=groups.TryGetValue(label,out q)&&q.Count>0?new Dictionary<string,object>(q.Dequeue()):
                        new Dictionary<string,object>{{"label",label},{"done",false}};
                    if(n.checks!=null)item["done"]=n.checks[lineIndex];
                    if(label!=""||groups.ContainsKey(label))items.Add(item);
                }
                d["items"]=items.ToArray();
            }
        }else if(old==null||Lines(n.note)!=Lines(old.value.note))d["text"]=Lines(n.note);
        return d;
    }
    async Task<Row> WriteCloud(Row old,Note n){
        string id=old==null?draftId:old.key.Substring(5);
        long now=NowMs();
        if(old!=null)now=Math.Max(now,Int64.Parse(old.version.Substring(0,16),CultureInfo.InvariantCulture)+1);
        string key="note:"+id, version=now.ToString("D16",CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString();
        var value=Payload(old,n,id,now,books.ContainsKey("personal")?"personal":"");
        var saved=await Call<Cloud>("planner",new{key,version,@base=old==null?null:old.version,value});
        if(saved.key!=key||saved.version!=version||(saved.value==null)!=(n==null))
            throw new Exception("Η σημείωση άλλαξε σε άλλη συσκευή. Κράτησε το κείμενό σου και άνοιξέ την ξανά.");
        all[key]=saved;return n==null?null:FromCloud(saved,books);
    }
    string draftId;
    DateTime fullRead=DateTime.MinValue;
    DateTime legacyRead=DateTime.MinValue;
    async Task Sync(bool automatic=false){
        if(token==""||busy||updating||loading||Visible("Form")||Visible("Overlay"))return;
        loading=true;Btn("Refresh").IsEnabled=Btn("Logout").IsEnabled=false;
        if(!automatic||!loaded)Status("Συγχρονισμός…","#80ACFF");
        if(!loaded)Render();
        try{
            bool full=!automatic||!loaded||tab!=0||DateTime.UtcNow-fullRead>=TimeSpan.FromMinutes(1);
            var next=new Dictionary<string,Cloud>();
            if(!full)foreach(var pair in all)if(!pair.Key.StartsWith("book:")&&!pair.Key.StartsWith("note:"))next[pair.Key]=pair.Value;var notes=new List<Cloud>();
            var colors=new Dictionary<string,int>();
            string after="";
            do{
                var page=await Call<CloudPage>((full?"planner?types=all&prefs=1&weights=1&sweets=2&recipes=1&after=":"planner?after=")+Uri.EscapeDataString(after));
                foreach(var c in page.records){
                    next[c.key]=c;if(c.value==null)continue;
                    if(c.key.StartsWith("book:"))colors[c.key.Substring(5)]=BookColor((string)c.value["color"]);
                    if(c.key.StartsWith("note:"))notes.Add(c);
                }
                if(!String.IsNullOrEmpty(page.next)&&String.CompareOrdinal(page.next,after)<=0)throw new InvalidDataException();
                after=page.next;
            }while(!String.IsNullOrEmpty(after));
            var result=notes.Select(c=>FromCloud(c,colors)).ToList();
            bool failed=false;
            if(!automatic||DateTime.UtcNow-legacyRead>TimeSpan.FromMinutes(2)){
                try{
                    var legacy=new List<Row>();
                    after="";
                    do{
                        var page=await Call<Reply>("work?after="+after);
                        legacy.AddRange(page.records);after=page.next;
                    }while(!String.IsNullOrEmpty(after));
                    result.AddRange(legacy);legacyRead=DateTime.UtcNow;
                }catch(UnauthorizedAccessException){throw;}
                catch(Exception){failed=true;result.AddRange(rows.Where(r=>r.source==null));}
            }else result.AddRange(rows.Where(r=>r.source==null));
            if(Visible("Overlay")||Visible("Form"))return;
            bool update=next.Count!=all.Count||next.Any(pair=>!all.ContainsKey(pair.Key)||all[pair.Key].version!=pair.Value.version)||!loaded||!result.Select(r=>r.key+":"+r.version+":"+r.value.color)
                .SequenceEqual(rows.Select(r=>r.key+":"+r.version+":"+r.value.color));
            RestoreSchedules(result);
            if(full)fullRead=DateTime.UtcNow;all=next;books=colors;rows=result;loaded=true;
            if(failed)Status("Δεν ανανεώθηκαν οι παλιές σημειώσεις EXE.","#FFCB79");else Synced();
            if(update||(tab==0&&lastDay!=Iso(DateTime.Today)))Render(false);
            CheckAlarms();
        }catch(UnauthorizedAccessException ex){
            if(!Visible("Overlay")&&!Visible("Form")){loading=false;Logout();Alert("LoginError",ex.Message);}
        }catch(Exception ex){
            Status(ex.Message,"#FF9F9F");
        }finally{
            loading=false;Btn("Refresh").IsEnabled=Btn("Logout").IsEnabled=true;
            if(!loaded)Render();
        }
    }
    void Export(){
        if(!loaded||busy)return;
        var file=new SaveFileDialog{FileName="Planner-"+user+".json",Filter="JSON|*.json"};
        if(file.ShowDialog(window)==true){
            try{File.WriteAllText(file.FileName,new JavaScriptSerializer{MaxJsonLength=int.MaxValue}
                .Serialize(rows.Select(x=>x.value).ToArray()),Encoding.UTF8);}
            catch(Exception ex){Message(ex.Message);}
        }
    }
    void Reset(){
        tab=0;bookFilter=null;section=0;filter=-1;
        if(Input("Search").Text.Length>0)Input("Search").Clear();else Render();
    }
    void SelectSection(int index){
        section=index;filter=-1;Render();Transition();
    }
    bool InSection(Note note,int index,string today){
        if(note.done)return index==3;
        return index==0||index==1&&note.pin||index==2&&note.date==today;
    }
    bool InBook(Note note){return bookFilter==null||(note.bookId??"")==bookFilter;}
    string lastDay;
    void Navigation(){
        var nav=Get<StackPanel>("Navigation");nav.Children.Clear();
        string today=Iso(DateTime.Today);
        lastDay=today;
        var counts=Enumerable.Range(0,Sections.Length).Select(i=>rows.Count(r=>InBook(r.value)&&InSection(r.value,i,today))).ToArray();
        bool archive=section==3;
        Btn("Archive").Content=Caption(archive?"prev":"check",archive?"Ενεργές":"Αρχείο",16);
        Btn("Archive").ToolTip=(archive?"Ενεργές":"Ολοκληρωμένες")+" · "+counts[archive?0:3]+" (Ctrl+H)";
        System.Windows.Automation.AutomationProperties.SetName(Btn("Archive"),Btn("Archive").ToolTip.ToString());
        Btn("Archive").Foreground=Ink(archive?"#CCD5FF":"#83E7CC");
        Get<Border>("CountBadge").Background=Ink(archive?"#21423F":"#303D69");
        Label("Count").Foreground=Ink(archive?"#93F0D8":"#CBD6FF");
        for(int i=0;i<Sections.Length;i++){
            if(hidden.Contains("filter"+i))continue;
            int index=i;
            var line=new DockPanel();
            var badge=new TextBlock{Text=counts[i].ToString(),FontSize=12,VerticalAlignment=VerticalAlignment.Center,
                Foreground=Ink(section==i?"#BFCBFF":"#93A0BD")};
            DockPanel.SetDock(badge,Dock.Right);line.Children.Add(badge);
            line.Children.Add(Caption(Symbols[i],Sections[i],19));
            var btn=new Button{Content=line,Height=33,Padding=new Thickness(11,0,13,0),
                HorizontalContentAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,1,0,1)};
            if(section==i){
                btn.Background=Ink("#2A3456");btn.Foreground=Ink("#C1D0FF");btn.BorderBrush=Ink("#35446D");
            }else btn.FontWeight=FontWeights.Normal;
            btn.Click+=(s,e)=>{SelectSection(index);};
            nav.Children.Add(btn);
        }
        Palette(false);
    }
    void Palette(bool editor){
        if(editor)Get<Border>("NoteAccent").Background=Ink(ColorsHex[editColor]);
        var panel=Get<StackPanel>(editor?"EditColors":"Palette");
        panel.Children.Clear();
        for(int i=0;i<ColorNames.Length;i++){
            int idx=i;
            bool chosen=(editor?editColor:filter)==i;
            var color=Ink(ColorsHex[i]);
            var dot=new Border{Background=color,CornerRadius=new CornerRadius(14),Width=editor?23:18,Height=editor?23:18};
            if(chosen){
                var mark=new ContentControl{Content=Icon("tick",16),Foreground=Ink("#131928"),
                    VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
                dot.Child=mark;
            }
            var b=new Button{Padding=new Thickness(0),Width=editor?34:31,Height=33,Content=dot,ToolTip=ColorNames[i],
                Background=chosen?Ink("#30394F"):Brushes.Transparent};
            System.Windows.Automation.AutomationProperties.SetName(b,ColorNames[i]);
            b.Click+=(s,e)=>{
                if(editor){changed=true;editColor=idx;Palette(true);}
                else{filter=filter==idx?-1:idx;Render();}
            };
            panel.Children.Add(b);
        }
        if(!editor){
            var clear=new Button{Content=Icon("close",16),ToolTip="Καθαρισμός χρώματος · Όλα τα χρώματα",
                Width=31,Height=33,Padding=new Thickness(0),IsEnabled=filter>=0};
            System.Windows.Automation.AutomationProperties.SetName(clear,"Όλα τα χρώματα");
            clear.Click+=(s,e)=>{filter=-1;Render();};
            panel.Children.Add(clear);
        }
    }
    void SetMode(bool list){
        listMode=list;
        foreach(string key in new[]{"Tiles","List"}){
            bool active=(key=="List")==list;
            Btn(key).Background=active?Ink("#303D64"):Brushes.Transparent;
            Btn(key).Foreground=Ink(active?"#BDCFFF":"#98A5BE");
        }
        Render();if(Visible("Dashboard"))Transition();
    }
    static int NoteDateGroup(Note n,DateTime today){
        DateTime date=String.IsNullOrEmpty(n.date)
            ?new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddMilliseconds(n.updated).ToLocalTime().Date
            :ParseDate(n.date).Date;
        DateTime week=today.AddDays(-((int)today.DayOfWeek+6)%7);
        if(date==today)return 0;
        if(date==today.AddDays(-1))return 1;
        if(date>today)return 2;
        if(date>=week)return 3;
        if(date>=week.AddDays(-7))return 4;
        return 5;
    }
    void Fit(){
        var panel=Get<WrapPanel>("Cards");
        double width=Get<ScrollViewer>("Scroll").ActualWidth-10;
        if(width<100)return;
        int n=listMode?1:Math.Max(1,(int)(width/240));
        panel.ItemWidth=Math.Floor(width);
        foreach(var group in panel.Children.OfType<StackPanel>()){
            var cards=group.Children.OfType<WrapPanel>().FirstOrDefault();
            if(cards!=null)cards.ItemWidth=Math.Floor(width/n);
        }
    }
    void Render(bool scrollTop=true){
        if(!Visible("Dashboard")){
            Get<WrapPanel>("Cards").Children.Clear();return;
        }
        RenderTabs();
        if(tab!=0){Show("Empty",false);Show("Scroll",false);DrawPage(scrollTop);return;}
        Navigation();
        var query=Input("Search").Text.Trim();
        string today=Iso(DateTime.Today);
        var results=rows.Where(r=>InBook(r.value)&&InSection(r.value,section,today)
             &&(filter<0||filter==r.value.color)&&Matches(r.value.client+" "+r.value.note+" "+BookName(r.value.bookId??"")))
            .OrderByDescending(r=>section!=3&&r.value.pin).ThenByDescending(r=>r.value.updated).ToList();
        Label("Heading").Text=section==0?(bookFilter==null?"Σημειώσεις":BookName(bookFilter)):Sections[section];
        Label("Heading").ToolTip=Label("Heading").Text;
        var context=new List<string>();
        if(bookFilter!=null&&section!=0)context.Add(BookName(bookFilter));
        if(query!="")context.Add("Αναζήτηση «"+query+"»");
        if(filter>=0)context.Add(ColorNames[filter]);
        if(context.Count==0)context.Add(section==3?"Επαναφορά με ένα κλικ":Greek.TextInfo.ToTitleCase(DateTime.Today.ToString("dddd d MMMM",Greek)));
        Label("ContextLine").Text=String.Join("   ·   ",context);
        Label("ContextLine").ToolTip=Label("ContextLine").Text;
        Label("Count").Text=results.Count.ToString();Show("CountBadge",results.Count>0);
        Btn("Export").IsEnabled=loaded&&rows.Count>0;Btn("Create").IsEnabled=loaded;
        var panel=Get<WrapPanel>("Cards");panel.Children.Clear();
        bool empty=results.Count==0;
        Show("Empty",empty);Show("Scroll",!empty);
        if(empty){
            bool filtered=query!=""||filter>=0;
            Label("EmptyTitle").Text=!loaded?(loading?"Συγχρονισμός…":"Δεν φορτώθηκαν οι σημειώσεις"):
                filtered?"Δεν βρέθηκαν σημειώσεις":section==3?"Το αρχείο είναι άδειο":section==2?"Καμία εκκρεμότητα για σήμερα":
                section==1?"Δεν υπάρχουν καρφιτσωμένες":rows.Count==0?"Η πρώτη σου σημείωση":"Καμία ενεργή σημείωση";
            Label("EmptyText").Text=!loaded?(loading?"":"Έλεγξε τη σύνδεσή σου και δοκίμασε ξανά."):
                filtered?"Δοκίμασε άλλη αναζήτηση ή άλλαξε φίλτρο.":section==3?"Εδώ θα βρίσκεις τις ολοκληρωμένες σημειώσεις.":
                section==0?"Οι ολοκληρωμένες σημειώσεις βρίσκονται στο Αρχείο.":"Δες όλες τις ενεργές σημειώσεις.";
            Show("Start",loaded||!loading);
            Btn("Start").Content=!loaded?Caption("refresh","Δοκιμή ξανά"):filtered?Caption("close","Καθαρισμός φίλτρων"):
                section==0?Caption("plus","Νέα σημείωση"):Caption("prev","Ενεργές σημειώσεις");
        }else{
            var groupDay=ParseDate(today);
            var labels=new[]{"Σήμερα","Χθες","Προσεχώς","Αυτή την εβδομάδα","Την προηγούμενη εβδομάδα","Παλαιότερες"};
            foreach(var group in results.GroupBy(r=>NoteDateGroup(r.value,groupDay)).OrderBy(g=>g.Key)){
                var block=new StackPanel();
                var heading=Txt(labels[group.Key]+"  ·  "+group.Count(),14,"#A6B1CF");
                heading.FontWeight=FontWeights.SemiBold;
                heading.Margin=new Thickness(9,12,9,3);
                block.Children.Add(heading);
                var cards=new WrapPanel();
                foreach(var r in group)cards.Children.Add(Card(r));
                block.Children.Add(cards);
                panel.Children.Add(block);
            }
            Fit();
            if(scrollTop)Get<ScrollViewer>("Scroll").ScrollToTop();
        }
    }
    FrameworkElement Card(Row row){
        var n=row.value;
        string tint=ColorsHex[n.color].Substring(1);
        var accent=Ink("#"+tint);
        var grid=new Grid{Margin=new Thickness(7),Height=listMode?86:211};
        var frame=new Border{CornerRadius=new CornerRadius(17),BorderThickness=new Thickness(1),
            BorderBrush=Ink("#47"+tint),Background=new LinearGradientBrush(Ink("#31"+tint).Color,Ink("#03"+tint).Color,32)};
        grid.Children.Add(new Border{Background=Ink("#171F34"),CornerRadius=new CornerRadius(17)});
        grid.Children.Add(frame);
        var content=new Grid();
        string date=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddMilliseconds(n.updated).ToLocalTime()
            .ToString("dd MMM  ·  HH:mm",CultureInfo.GetCultureInfo("el-GR"));
        if(!String.IsNullOrEmpty(n.date))date=ParseDate(n.date).ToString("dd MMM yyyy",Greek);
        var title=new TextBlock{ToolTip=n.client,Text=String.IsNullOrWhiteSpace(n.client)?"Χωρίς τίτλο":n.client,TextTrimming=TextTrimming.CharacterEllipsis,FontSize=listMode?17:19,
            FontWeight=FontWeights.SemiBold,Foreground=Ink(n.done?"#B7BFD6":"#F9FAFF"),
            VerticalAlignment=VerticalAlignment.Top,Margin=listMode?new Thickness(24,16,244,0):new Thickness(17,48,17,0)};
        if(n.done)title.TextDecorations=TextDecorations.Strikethrough;
        var body=new TextBlock{Text=Checklist(row)?ListText(row):n.note,TextWrapping=listMode?TextWrapping.NoWrap:TextWrapping.Wrap,FontSize=14,
            LineHeight=21,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=Ink("#C1C9DE"),
            Margin=listMode?new Thickness(24,45,244,0):new Thickness(17,83,17,46)};
        string stamp=String.IsNullOrEmpty(n.bookId)?date:BookName(n.bookId)+"  ·  "+date;
        bool tagged=listMode&&!String.IsNullOrEmpty(n.bookId);
        if(tagged){
            var tag=BookTag(n);tag.VerticalAlignment=VerticalAlignment.Top;tag.Margin=new Thickness(0,16,101,0);content.Children.Add(tag);
        }
        var time=new TextBlock{Text=row.source==null?"EXE · "+date:tagged?date:stamp,ToolTip=stamp,MaxWidth=listMode?132:155,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=Ink("#AEB9D2"),FontSize=12,
            HorizontalAlignment=listMode?HorizontalAlignment.Right:HorizontalAlignment.Left,
            VerticalAlignment=listMode?VerticalAlignment.Center:VerticalAlignment.Top,
            Margin=listMode?new Thickness(0,tagged?34:0,101,0):new Thickness(34,17,0,0)};
        if(n.date==Iso(DateTime.Today)&&!n.done){
            time.Text=tagged||String.IsNullOrEmpty(n.bookId)?"Σήμερα":BookName(n.bookId)+"  ·  Σήμερα";
            time.Foreground=Ink("#86E3CD");time.FontWeight=FontWeights.SemiBold;
        }
        if(!String.IsNullOrEmpty(n.eventTime)&&!String.IsNullOrEmpty(n.date)){
            time.Text=n.eventTime+"  ·  "+(n.date==Iso(DateTime.Today)?"Σήμερα":ParseDate(n.date).ToString("dd MMM",Greek));
            time.ToolTip=stamp+"  ·  "+n.eventTime+(n.remind?"  ·  Υπενθύμιση 30′ πριν":"");
        }
        var dot=new Border{CornerRadius=new CornerRadius(6),Background=accent,HorizontalAlignment=HorizontalAlignment.Left,
            VerticalAlignment=listMode?VerticalAlignment.Center:VerticalAlignment.Top,Width=listMode?4:9,Height=listMode?39:9,
            Margin=listMode?new Thickness(9,0,0,0):new Thickness(17,21,0,0)};
        content.Children.Add(dot);content.Children.Add(time);content.Children.Add(title);content.Children.Add(body);
        var open=new Button{Content=content,Padding=new Thickness(0),Height=grid.Height,
            HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
        content.Height=grid.Height-2;
        System.Windows.Automation.AutomationProperties.SetName(open,n.client);
        open.Click+=(s,e)=>Edit(row);grid.Children.Add(open);
        grid.MouseEnter+=(s,e)=>frame.BorderBrush=accent;
        grid.MouseLeave+=(s,e)=>frame.BorderBrush=Ink("#47"+tint);
        var pin=new Button{Content=Icon("pin",19),ToolTip=n.pin?"Ξεκαρφίτσωμα":"Καρφίτσωμα",Padding=new Thickness(0),
            Width=34,Height=34,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=listMode?VerticalAlignment.Center:VerticalAlignment.Top,
            Margin=listMode?new Thickness(0,0,53,0):new Thickness(0,8,10,0),
            Foreground=n.pin?accent:Ink("#98A3BF"),Background=n.pin?Ink("#20"+tint):Brushes.Transparent};
        pin.Click+=async(s,e)=>await Toggle(row,true);grid.Children.Add(pin);
        var check=new Button{Content=listMode?Icon(n.done?"undo":"check",20):Caption(n.done?"undo":"check",n.done?"Επαναφορά":"Ολοκλήρωση",17),
            Background=Ink(n.done?"#1927DEAC":"#0EFFFFFF"),
            VerticalAlignment=listMode?VerticalAlignment.Center:VerticalAlignment.Bottom,
            HorizontalAlignment=listMode?HorizontalAlignment.Right:HorizontalAlignment.Left,Height=32,FontSize=12,
            Padding=new Thickness(7,0,7,0),Margin=listMode?new Thickness(0,0,11,0):new Thickness(10,0,0,9),
            Foreground=n.done?Ink("#76E3C5"):Ink("#BAC3DB"),ToolTip=n.done?"Επαναφορά":"Ολοκλήρωση"};
        check.Click+=async(s,e)=>await Toggle(row,false);grid.Children.Add(check);
        return grid;
    }

    void Edit(Row row){
        if(!loaded||busy||updating||Visible("Overlay"))return;
        editing=row;
        draftId=Guid.NewGuid().ToString("N");
        Input("Subject").MaxLength=row!=null&&row.source==null?200:160;
        var n=row==null?new Note{color=filter<0?0:filter}:row.value;
        Label("EditTitle").Text=row==null?"Νέα σημείωση":"Επεξεργασία σημείωσης";
        if(row!=null && row.source==null)Label("EditTitle").Text="Παλιά σημείωση · μόνο EXE";
        if(row!=null && row.source!=null && (string)row.source["kind"]=="list")Label("EditTitle").Text="Λίστα · [x] έτοιμο, [ ] εκκρεμεί";
        Input("Subject").Text=n.client??"";Input("Body").MaxLength=Checklist(row)?80000:20000;Input("Body").Text=Checklist(row)?ListText(row):n.note??"";
        foreach(var box in new[]{Input("Subject"),Input("Body")}){box.IsUndoEnabled=false;box.IsUndoEnabled=true;}
        Input("Body").ScrollToHome();
        Get<CheckBox>("Pin").IsChecked=n.pin;Get<CheckBox>("Done").IsChecked=n.done;
        SetOptions(row);editColor=n.color;Palette(true);changed=false;
        Show("Delete",row!=null);Alert("EditError","");Show("Overlay",true);
        Get<Grid>("Dashboard").IsEnabled=false;
        Enter(Get<Grid>("Overlay"));
        Input("Subject").Focus();Input("Subject").CaretIndex=Input("Subject").Text.Length;
    }
    Action confirmed;
    void Ask(string title,string detail,string action,Action yes){
        if(Visible("Confirm"))return;
        confirmed=yes;Label("Question").Text=title;Label("Explain").Text=detail;
        Btn("Accept").Content=action;Btn("Reject").Content=action=="Διαγραφή"?"Ακύρωση":"Συνέχεια επεξεργασίας";
        Get<Grid>("Overlay").IsEnabled=Get<Grid>("Form").IsEnabled=false;
        Show("Confirm",true);Enter(Get<Grid>("Confirm"));Btn("Reject").Focus();
    }
    void Resolve(bool ok){
        var action=confirmed;confirmed=null;Show("Confirm",false);
        Get<Grid>("Overlay").IsEnabled=Get<Grid>("Form").IsEnabled=true;
        if(ok&&action!=null)action();
        else if(Visible("Overlay"))Input("Body").Focus();
        else if(Visible("Form"))Fields.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }
    void AskDiscard(Action close){
        Ask("Μη αποθηκευμένες αλλαγές","Αν κλείσεις τώρα, οι αλλαγές σου θα χαθούν.","Απόρριψη",()=>{changed=false;close();});
    }
    void CloseEdit(){
        if(busy)return;
        if(changed){AskDiscard(CloseEdit);return;}
        Show("Overlay",false);Get<Grid>("Dashboard").IsEnabled=true;
        Input("Body").Clear();Input("Subject").Clear();editing=null;changed=false;Btn("Create").Focus();
    }
    void Delete(){
        if(!busy&&editing!=null)Ask("Διαγραφή σημείωσης;","Η σημείωση θα διαγραφεί από όλες τις συνδεδεμένες συσκευές.","Διαγραφή",async()=>await Save(editing,null));
    }
    async void SaveEditor(){
        var n=new Note{client=Input("Subject").Text,note=Input("Body").Text,color=editColor,
            pin=Get<CheckBox>("Pin").IsChecked==true,done=Get<CheckBox>("Done").IsChecked==true};
        if(String.IsNullOrWhiteSpace(n.client)&&String.IsNullOrWhiteSpace(n.note)){
            Alert("EditError","Συμπλήρωσε τίτλο ή κείμενο.");return;}
        if(editing!=null&&editing.source==null&&(String.IsNullOrWhiteSpace(n.client)||String.IsNullOrWhiteSpace(n.note))){
            Alert("EditError","Συμπλήρωσε τίτλο και κείμενο.");return;}
        if(Checklist(editing)){
            var lines=Lines(n.note).Split('\n');
            n.checks=lines.Select(x=>x.StartsWith("[x] ",StringComparison.OrdinalIgnoreCase)).ToArray();
            n.note=String.Join("\n",lines.Select(x=>x.StartsWith("[x] ",StringComparison.OrdinalIgnoreCase)||x.StartsWith("[ ] ")?x.Substring(4):x));
            if(n.note.Length>20000||lines.Length>10000){Alert("EditError","Η λίστα είναι πολύ μεγάλη.");return;}
        }
        var chosen=eventDate;
        n.date=chosen.HasValue?Iso(chosen.Value):"";
        n.bookId=Get<ComboBox>("Notebook").SelectedValue as string;
        if(tab==1&&n.date==""&&editing==null){Alert("EditError","Επίλεξε ημερομηνία για το συμβάν.");return;}
        if(!ReadSchedule(n))return;
        await Save(editing,n);
    }
    async Task Toggle(Row row,bool pin){
        var n=row.value;
        await Save(row,new Note{client=n.client,note=n.note,color=n.color,pin=pin?!n.pin:n.pin,done=pin?n.done:!n.done});
    }
    async Task Save(Row old,Note value){
        if(busy||updating)return;
        if(loading){
            if(Visible("Overlay"))Alert("EditError","Γίνεται συγχρονισμός. Δοκίμασε ξανά σε λίγο.");
            else Status("Γίνεται συγχρονισμός. Δοκίμασε ξανά σε λίγο.","#FFCB79");
            return;
        }
        busy=true;
        bool edit=Visible("Overlay");
        Get<Grid>("Overlay").IsEnabled=false;
        Alert("EditError","");Status("Αποθήκευση…","#8C9AFF");
        try{
            Row row;
            if(old!=null&&old.source==null)
                row=await Call<Row>("work",new{key=old.key,@base=old.version,value});
            else row=await WriteCloud(old,value);
            if(old!=null)rows.RemoveAll(x=>x.key==old.key);
            if(value!=null)rows.Add(row);
            RestoreSchedules(rows);
            Synced();
        }catch(Exception ex){
            Status("Η αλλαγή δεν αποθηκεύτηκε.","#FF94AA");
            if(edit)Alert("EditError",ex.Message);else Message(ex.Message);
            return;
        }finally{busy=false;Get<Grid>("Overlay").IsEnabled=true;}
        if(edit){changed=false;CloseEdit();}
        CheckAlarms();
        if(tab==1&&value!=null&&!String.IsNullOrEmpty(value.date))day=ParseDate(value.date);
        if(tab==0&&old==null&&value!=null){
            section=value.done?3:0;filter=-1;
            if(bookFilter!=null&&value.bookId!=bookFilter)bookFilter=null;
            Input("Search").Clear();Render();
        }else Render(false);
        if(tab==0&&value!=null&&(old==null||old.value.done!=value.done)){
            if(value.done||old!=null){
                Status(value.done?"Μεταφέρθηκε στο Αρχείο":"Επέστρεψε στις ενεργές","#83E7CC");
                Fade(Label("Status"));
            }
            Transition();
        }
    }
    async void UpdateApp(){
        if(busy||updating||Visible("Overlay"))return;
        if(Visible("Form"))return;
        if(loading){Btn("Updates").IsEnabled=false;while(loading)await Task.Delay(100);Btn("Updates").IsEnabled=true;
            if(busy||updating||Visible("Form")||Visible("Overlay"))return;}
        updating=true;
        string path=Assembly.GetExecutingAssembly().Location;
        string temp=path+"."+Guid.NewGuid().ToString("N")+".download";
        var line=Label("UpdateLabel");var bar=Get<System.Windows.Controls.ProgressBar>("Bar");
        line.Text="Έλεγχος έκδοσης…";bar.Value=0;bar.IsIndeterminate=true;
        var spin=new RotateTransform();
        Get<FrameworkElement>("Spinner").RenderTransform=spin;
        spin.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(0,360,TimeSpan.FromMilliseconds(850)){RepeatBehavior=RepeatBehavior.Forever});
        Fade(Get<Grid>("Progress"));Show("Progress",true);Get<Grid>("Dashboard").IsEnabled=Get<Grid>("SignIn").IsEnabled=false;
        try{
            using(var web=new WebClient{Encoding=Encoding.UTF8}){
                web.Headers["User-Agent"]="PlannerDesktop/"+Ver;
                var releases=new JavaScriptSerializer{MaxJsonLength=8000000}.Deserialize<Release[]>(
                    await web.DownloadStringTaskAsync("https://api.github.com/repos/"+Repo+"/releases?per_page=100"));
                var rel=releases.Where(x=>!x.prerelease&&!x.draft&&System.Text.RegularExpressions.Regex.IsMatch(
                    x.tag_name,@"^desktop-v\d+\.\d+\.\d+$")).OrderByDescending(x=>new Version(x.tag_name.Substring(9))).FirstOrDefault();
                if(rel==null)throw new Exception("Δεν υπάρχει δημοσιευμένη έκδοση Desktop.");
                var v=new Version(rel.tag_name.Substring(9));
                if(v<=new Version(Ver)){
                    Label("VersionStatus").Text="Έχεις την τελευταία έκδοση (v"+Ver+")";
                    Btn("LoginUpdate").Content=Label("VersionStatus").Text;Fade(Label("VersionStatus"));return;}
                var asset=rel.assets.Single(a=>a.name=="Planner.exe");
                if(asset.browser_download_url!="https://github.com/"+Repo+"/releases/download/"+rel.tag_name+"/Planner.exe"
                    ||asset.size<1000||asset.size>50000000||String.IsNullOrEmpty(asset.digest))
                    throw new Exception("Αδυναμία επαλήθευσης έκδοσης.");
                line.Text="Λήψη v"+v+"   0%";Fade(line);
                bar.IsIndeterminate=false;
                web.DownloadProgressChanged+=(o,e)=>{
                    bar.Value=Math.Max(0,Math.Min(100,e.ProgressPercentage));
                    line.Text="Λήψη v"+v+"   "+bar.Value+"%";
                };
                await web.DownloadFileTaskAsync(asset.browser_download_url,temp);
                using(var sha=SHA256.Create()){
                    if(new FileInfo(temp).Length!=asset.size||
                        asset.digest!="sha256:"+BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(temp))).Replace("-","").ToLowerInvariant())
                        throw new Exception("Αποτυχία ελέγχου SHA-256.");
                }
                if(AssemblyName.GetAssemblyName(temp).Version.ToString(3)!=v.ToString())throw new Exception("Μη έγκυρη έκδοση.");
                bar.Value=100;line.Text="Εγκατάσταση v"+v+"…";Fade(line);await Task.Delay(650);
                string backup=path+"."+Guid.NewGuid().ToString("N")+".old";
                File.Move(path,backup);
                try{File.Move(temp,path);Process.Start(path);}
                catch{if(File.Exists(path))File.Move(path,temp);File.Move(backup,path);throw;}
                quit=true;updating=false;window.Close();
            }
        }catch(Exception ex){Message(ex.Message);}
        finally{
            spin.BeginAnimation(RotateTransform.AngleProperty,null);updating=false;Show("Progress",false);
            Get<Grid>("Dashboard").IsEnabled=Get<Grid>("SignIn").IsEnabled=true;
            try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }

    [STAThread] static void Main(){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        Directory.CreateDirectory(dir);
        var app=new Application();
        app.Run(new Planner().window);
    }
}
