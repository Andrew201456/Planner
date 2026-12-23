using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using Microsoft.Win32;
using Data=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Planner {
    Dictionary<string,Cloud> all=new Dictionary<string,Cloud>();
    int tab;
    DateTime day=DateTime.Today;
    string bookFilter;
    static readonly CultureInfo Greek=CultureInfo.GetCultureInfo("el-GR");
    static readonly string[] tabs={"Σημειώσεις","Ημερολόγιο","Τι τρώω","Συνταγές","Τετράδια","Προτιμήσεις"};
    static readonly string[] icons={"notes","calendar","meal","recipe","books","settings"};
    static readonly string[] actions={"Νέα σημείωση","Νέο συμβάν","Νέο γεύμα","Νέα συνταγή","Νέο τετράδιο","Ρυθμίσεις"};
    static readonly string[] meals={"breakfast","lunch","afternoon","dinner",""};
    static readonly string[] mealNames={"Πρωινό","Μεσημεριανό","Απογευματινό","Βραδινό","Άλλα γεύματα"};
    static readonly string[] colors={"lilac","butter","sky","sage","rose","apricot"};
    static readonly string[] colorNames={"Λιλά","Κίτρινο","Γαλάζιο","Πράσινο","Ροζ","Βερίκοκο"};
    static string Iso(DateTime d){return d.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
    static DateTime ParseDate(string d){return DateTime.ParseExact(d,"yyyy-MM-dd",CultureInfo.InvariantCulture);}
    static string S(Data d,string k){return d!=null&&d.ContainsKey(k)?Convert.ToString(d[k],Greek):"";}
    static bool Yes(Data d,string k){return d!=null&&d.ContainsKey(k)&&true.Equals(d[k]);}
    IEnumerable<Cloud> Records(string kind){return all.Values.Where(c=>c.value!=null&&c.key.StartsWith(kind+":",StringComparison.Ordinal));}
    Data Lookup(string key){return all.ContainsKey(key)?all[key].value:null;}
    bool Enabled(string key){var p=Lookup("pref:visibility");return p==null||Yes(p,key);}
    string BookName(string id){return id==""?"Χωρίς τετράδιο":Lookup("book:"+id)==null?"Παλιό τετράδιο":S(Lookup("book:"+id),"name");}
    bool Matches(string s){return Greek.CompareInfo.IndexOf(s,Input("Search").Text.Trim(),CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0;}
    void InitViews(){
        Paths["calendar"]="M4 5 H20 V21 H4 Z M8 3 V7 M16 3 V7 M4 10 H20 M8 14 H10 M14 14 H16 M8 17 H10";
        Paths["meal"]="M4 3 V9 Q4 13 10 9 V3 M7 3 V21 M18 3 Q13 9 15 13 H18 V21 Z";
        Paths["recipe"]="M6 14 C0 12 2 5 7 6 C9 1 15 1 17 6 C22 5 24 12 18 14 V21 H6 Z M6 17 H18";
        Paths["books"]="M4 4 H8 V20 H4 Z M11 4 V20 M14 5 L18 4 L21 19 L17 20 Z";
        Paths["settings"]="M3 7 H6 M10 7 H21 M3 17 H14 M18 17 H21 M6 7 A2 2 0 1 1 10 7 A2 2 0 1 1 6 7 M14 17 A2 2 0 1 1 18 17 A2 2 0 1 1 14 17";
        Get<ContentControl>("TimeIcon").Content=Icon("clock",16);
        Input("EventTime").TextChanged+=(s,e)=>{changed=true;PreviewAlarm();QueueDraft();};
        Input("EventTime").LostKeyboardFocus+=(s,e)=>{
            string time=ClockText(Input("EventTime").Text);
            if(time!="")Input("EventTime").Text=time;
        };
        Click("ClearTime",()=>{Input("EventTime").Clear();Get<CheckBox>("Remind").IsChecked=false;PreviewAlarm();});
        Get<CheckBox>("Remind").Click+=(s,e)=>{
            changed=true;PreviewAlarm();QueueDraft();
            if(Get<CheckBox>("Remind").IsChecked==true&&ClockText(Input("EventTime").Text)=="")Input("EventTime").Focus();
        };
        Click("Reject",()=>Resolve(false));Click("Accept",()=>Resolve(true));
        Paths["prev"]="M15 5 L8 12 L15 19";
        Paths["next"]="M9 5 L16 12 L9 19";
        Btn("DatePrev").Content=Icon("prev",18);Btn("DateNext").Content=Icon("next",18);
        Btn("DateToday").Content=Caption("calendar","Σήμερα",16);
        Btn("DateClose").Content=Icon("close",17);
        Click("DatePrev",()=>MoveMonth(-1));Click("DateNext",()=>MoveMonth(1));
        Click("DateToday",()=>ChooseDate(DateTime.Today));
        Click("DateClear",()=>ChooseDate(null));Click("DateClose",CloseDate);
        var layer=Get<Grid>("DateLayer");
        layer.MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==layer){e.Handled=true;CloseDate();}};
        Click("PickDate",()=>OpenDate(Btn("PickDate"),eventDate,OptionalDate(),SetEventDate));
        Click("NoDate",()=>SetEventDate(null));
        Get<ComboBox>("Notebook").SelectionChanged+=(s,e)=>{changed=true;QueueDraft();};
        Click("CancelRecord",CancelForm);Click("SubmitRecord",()=>StoreRecord(false));Click("RemoveRecord",()=>StoreRecord(true));
    }
    DateTime? eventDate,selectedDate;
    DateTime dateMonth;
    Button dateAnchor;
    Action<DateTime?> applyDate;
    bool OptionalDate(){return tab!=1||editing!=null;}
    void SetEventDate(DateTime? value){
        if(eventDate!=value){eventDate=value;changed=true;DateCaption();QueueDraft();}
    }
    void OpenDate(Button anchor,DateTime? value,bool optional,Action<DateTime?> apply){
        dateAnchor=anchor;selectedDate=value;applyDate=apply;
        var start=value??DateTime.Today;
        dateMonth=new DateTime(start.Year,start.Month,1);
        Label("DateSummary").Text=value.HasValue?value.Value.ToString("dddd d MMM yyyy",Greek):"Χωρίς ημερομηνία";
        Show("DateClear",optional&&value.HasValue);
        Show("DateLayer",true);DrawDates();Enter(Get<Grid>("DateLayer"));
    }
    void CloseDate(){
        Show("DateLayer",false);applyDate=null;
        if(dateAnchor!=null)dateAnchor.Focus();
        dateAnchor=null;
    }
    void ChooseDate(DateTime? value){
        var apply=applyDate;
        if(apply==null||(!value.HasValue&&!Visible("DateClear")))return;
        CloseDate();apply(value);
    }
    void MoveMonth(int offset){
        if(offset<0&&!Btn("DatePrev").IsEnabled||offset>0&&!Btn("DateNext").IsEnabled)return;
        dateMonth=dateMonth.AddMonths(offset);DrawDates();
    }
    void DrawDates(){
        Label("DateMonth").Text=Greek.TextInfo.ToTitleCase(dateMonth.ToString("MMMM yyyy",Greek));
        Btn("DatePrev").IsEnabled=dateMonth>DateTime.MinValue;
        Btn("DateNext").IsEnabled=dateMonth<new DateTime(9999,12,1);
        var grid=Get<UniformGrid>("DateGrid");grid.Children.Clear();
        foreach(var name in new[]{"Δε","Τρ","Τε","Πε","Πα","Σα","Κυ"}){
            var label=Txt(name,13,"#9BAAD0");label.HorizontalAlignment=HorizontalAlignment.Center;
            grid.Children.Add(label);
        }
        int first=((int)dateMonth.DayOfWeek+6)%7;
        int count=DateTime.DaysInMonth(dateMonth.Year,dateMonth.Month);
        Button focus=null;
        for(int i=0;i<42;i++){
            int index=i-first;
            if(index<0||index>=count){grid.Children.Add(new Border());continue;}
            var d=dateMonth.AddDays(index);
            var b=Act(d.Day.ToString(),()=>ChooseDate(d));
            b.Tag=d;b.Height=36;b.Padding=new Thickness(0);b.FontSize=15;
            b.ToolTip=d.ToString("D",Greek);
            System.Windows.Automation.AutomationProperties.SetName(b,(string)b.ToolTip);
            b.Foreground=Ink(i%7>=5?"#B3BFFF":"#ECF0FF");
            if(d==selectedDate){b.Background=(Brush)window.FindResource("primary");b.Foreground=Brushes.White;}
            else if(d==DateTime.Today){b.BorderBrush=Ink("#74CFFF");b.Foreground=Ink("#85DBFF");}
            if(focus==null||d==(selectedDate??DateTime.Today))focus=b;
            grid.Children.Add(b);
        }
        focus.Focus();Fade(grid);
    }
    void DateCaption(){
        var d=eventDate;
        Btn("PickDate").Content=Caption("calendar",d.HasValue?d.Value.ToString("dd MMM yyyy",Greek):"Χωρίς ημερομηνία",15);
        Show("NoDate",d.HasValue&&OptionalDate());
        Show("TimeOptions",d.HasValue&&Visible("EventOptions"));PreviewAlarm();
    }
    void SetOptions(Row r){
        Show("EventOptions",r==null||r.source!=null);
        if(r==null)eventDate=tab==1?day:DateTime.Today;
        else eventDate=String.IsNullOrEmpty(r.value.date)?(DateTime?)null:ParseDate(r.value.date);
        Input("EventTime").Text=r==null?"":r.value.eventTime??"";
        Get<CheckBox>("Remind").IsChecked=r!=null&&r.value.remind;
        DateCaption();var combo=Get<ComboBox>("Notebook");
        string id=r!=null?r.value.bookId??"":bookFilter??(books.ContainsKey("personal")?"personal":"");
        combo.ItemsSource=null;combo.DisplayMemberPath="Value";combo.SelectedValuePath="Key";
        combo.ItemsSource=books.Keys.Concat(new[]{"",id}).Distinct().Select(k=>new KeyValuePair<string,string>(k,BookName(k))).ToList();
        combo.SelectedValue=id;
        bool isEvent=tab==1&&(r==null||eventDate.HasValue);
        Get<ContentControl>("NoteGlyph").Content=Icon(isEvent?"calendar":"notes",19);
        Label("TitleHint").Text=isEvent?"Τίτλος συμβάντος":"Τίτλος σημείωσης";
        Label("BodyHint").Text=isEvent?"Πρόσθεσε λεπτομέρειες…":"Γράψε τη σημείωσή σου…";
        if(isEvent&&!Checklist(r))Label("EditTitle").Text=r==null?"Νέο συμβάν":"Επεξεργασία συμβάντος";
    }
    static TextBlock Txt(string s,double size=14,string color="#DAE2FA"){
        return new TextBlock{Text=s,Foreground=Ink(color),FontSize=size,FontWeight=size>=16?FontWeights.SemiBold:FontWeights.Normal,
            TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(2,4,2,4)};
    }
    static Button Act(string s,Action action){
        var b=new Button{Content=s,Padding=new Thickness(10,2,10,2),Height=34,Margin=new Thickness(1,2,1,2),FontSize=13};
        b.Click+=(sender,e)=>action();return b;
    }
    static void Right(DockPanel p,UIElement b){DockPanel.SetDock(b,Dock.Right);p.Children.Add(b);}
    static StackPanel Box(Panel p){
        var x=new StackPanel();
        p.Children.Add(new Border{CornerRadius=new CornerRadius(17),Background=Ink("#1C242C"),BorderBrush=Ink("#34404B"),
            BorderThickness=new Thickness(1),Padding=new Thickness(15,10,15,12),Margin=new Thickness(0,5,0,6),Child=x});
        return x;
    }
    void Go(int index){
        tab=index;bookFilter=null;section=0;filter=-1;Input("Search").Clear();Render();Transition();
    }
    HashSet<string> hidden=new HashSet<string>();
    string SidebarPath(){
        using(var sha=System.Security.Cryptography.SHA256.Create()){
            return Path.Combine(dir,"sidebar-"+BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(user)))+".txt");
        }
    }
    void ReadSidebar(){
        hidden.Clear();
        if(user=="demo"&&token=="")return;
        try{if(File.Exists(SidebarPath()))hidden=new HashSet<string>(File.ReadAllLines(SidebarPath()));}
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void ChangeSidebar(string key,bool show){
        var next=new HashSet<string>(hidden);
        if(key==null)next.RemoveWhere(k=>k.StartsWith("tab")||k.StartsWith("filter")||k=="colors"||k=="export");else if(show)next.Remove(key);else next.Add(key);
        try{
            Directory.CreateDirectory(dir);
            File.WriteAllLines(SidebarPath(),next.ToArray());
            hidden=next;
        }catch(Exception ex){Message("Δεν αποθηκεύτηκαν οι επιλογές. "+ex.Message);}
        Render(false);
    }
    void Option(Panel panel,string key,string title){
        var check=new CheckBox{Content=title,IsChecked=!hidden.Contains(key),Margin=new Thickness(5,6,0,6)};
        check.Click+=(s,e)=>ChangeSidebar(key,check.IsChecked==true);
        panel.Children.Add(check);
    }
    bool Available(int i){
        return i==5||(!hidden.Contains("tab"+i)&&(i!=1||Enabled("calendar"))&&(i!=2||Enabled("food")));
    }
    void SidebarOptions(Panel page){
        var box=Box(page);
        PaletteOptions(page);
        var motion=new CheckBox{Content="Μείωση κίνησης",IsChecked=reduced,Margin=new Thickness(4,8,0,14)};
        motion.Click+=(s,e)=>{reduced=motion.IsChecked==true;ApplyMotion();ChangeSidebar("motion",!reduced);};
        box.Children.Add(motion);
        var line=new DockPanel();box.Children.Add(line);
        Right(line,Act("Εμφάνιση όλων",()=>ChangeSidebar(null,true)));
        line.Children.Add(Txt("Πλαϊνή μπάρα",18));
        box.Children.Add(Txt("Αυτόματη αποθήκευση μόνο σε αυτό το PC για τον λογαριασμό σου.",12,"#A6B1CF"));
        var grid=new UniformGrid{Columns=2};box.Children.Add(grid);
        var left=new StackPanel();var right=new StackPanel();grid.Children.Add(left);grid.Children.Add(right);
        left.Children.Add(Txt("Ενότητες",14,"#9DBBFF"));
        foreach(int i in new[]{1,0,4,2,3})Option(left,"tab"+i,tabs[i]);
        right.Children.Add(Txt("Φίλτρα σημειώσεων",14,"#9DBBFF"));
        for(int i=0;i<4;i++)Option(right,"filter"+i,Sections[i]);
        Option(right,"colors","Χρώματα");Option(left,"export","Εξαγωγή");
        if(!Enabled("calendar")||!Enabled("food"))box.Children.Add(Txt("Οι ενότητες που έχεις απενεργοποιήσει στον λογαριασμό παραμένουν κρυφές.",12,"#FFCB79"));
    }
    void RenderTabs(){
        if(!Available(tab)&&!(tab==0&&bookFilter!=null))tab=new[]{0,1,4,2,3,5}.First(Available);
        if(hidden.Contains("colors"))filter=-1;
        Show("ColorGroup",!hidden.Contains("colors"));Show("Export",!hidden.Contains("export"));
        var nav=Get<StackPanel>("Tabs");nav.Children.Clear();
        foreach(int i in new[]{1,0,4,2,3,5}){
            if(!Available(i))continue;
            int k=i;
            var b=Act("",()=>Go(k));b.Content=Caption(icons[i],tabs[i],17);
            b.Margin=new Thickness(0,2,0,2);b.Padding=new Thickness(12,0,10,0);
            b.HorizontalContentAlignment=HorizontalAlignment.Left;
            if(tab==i){b.Background=Ink("#203631");b.Foreground=Brushes.White;b.BorderBrush=Ink("#29463F");}
            nav.Children.Add(b);
        }
        NavigationExtras();Show("NotesHeader",tab==0);Show("NoteFilters",tab==0);Show("Details",tab!=0);
        Btn("Create").Content=Caption(tab==5?"settings":"plus",actions[tab],18);
        Btn("Create").ToolTip=actions[tab]+" (Ctrl+N)";Btn("Create").IsEnabled=loaded;
        Btn("Export").IsEnabled=loaded;Btn("Export").ToolTip="Εξαγωγή σημειώσεων";
        Label("Hint").Text="Αναζήτηση · "+(tab==0&&section==3?"Αρχείο":tabs[tab]);
        Input("Search").IsEnabled=tab!=5;
    }
    void CreateItem(){
        if(!loaded||busy||updating||Visible("Form")||Visible("Overlay"))return;
        if(tab<2)Edit(null);else OpenForm(new[]{"","","food","recipe","book","pref"}[tab],null);
    }
    Button MonthArrow(int step){
        int units=tab==1?calendarMode:0;
        int offset=step*(units==1?7:1);
        var b=Act("",()=>SelectDay(units==0?day.AddMonths(step):day.AddDays(offset)));
        b.Content=Icon(step<0?"prev":"next",18);b.Width=34;b.Padding=new Thickness(0);
        b.Background=Ink("#252E49");b.ToolTip=step<0?"Προηγούμενος μήνας":"Επόμενος μήνας";
        b.IsEnabled=step<0?day.Year>1||day.Month>1:day.Year<9999||day.Month<12;
        if(units>0){
            b.ToolTip=(step<0?"Προηγούμενη ":"Επόμενη ")+(units==1?"εβδομάδα":"ημέρα");
            b.IsEnabled=step<0?day>=DateTime.MinValue.AddDays(-offset):day<=DateTime.MaxValue.AddDays(-offset);
        }
        return b;
    }
    void SelectDay(DateTime d){day=d;Render(false);Fade(Get<StackPanel>("Page"));}
    void OpenNotebook(string id,int target){
        tab=0;bookFilter=id;section=target;filter=-1;Input("Search").Clear();Render();Transition();
    }
    void DrawPage(bool top){
        var page=Get<StackPanel>("Page");page.Children.Clear();
        if(top)Get<ScrollViewer>("Details").ScrollToTop();
        if(!loaded){page.Children.Add(Txt(loading?"Συγχρονισμός…":"Δεν φορτώθηκαν τα δεδομένα. Πάτησε Συγχρονισμός."));return;}
        var header=new DockPanel();page.Children.Add(header);
        if(tab<=2){
            Right(header,MonthArrow(1));
            Right(header,Act("Σήμερα",()=>SelectDay(DateTime.Today)));
            Right(header,MonthArrow(-1));
            string calendarTitle=tab==2?Greek.TextInfo.ToTitleCase(day.ToString("dddd d MMMM yyyy",Greek)):
                tab==1&&calendarMode==2?Greek.TextInfo.ToTitleCase(day.ToString("dddd d MMMM yyyy",Greek)):
                tab==1&&calendarMode==1?day.AddDays(-(((int)day.DayOfWeek+6)%7)).ToString("d MMM",Greek)+" – "+day.AddDays(Math.Min((DateTime.MaxValue.Date-day).Days,6-(((int)day.DayOfWeek+6)%7))).ToString("d MMM yyyy",Greek):
                Greek.TextInfo.ToTitleCase(day.ToString("MMMM yyyy",Greek));
            header.Children.Add(Txt(calendarTitle,24));
            if(tab==1)CalendarTools(page);
            if(tab!=1||calendarMode!=2)CalendarView(page);
            page.Children.Add(Txt(day.ToString("dddd d MMMM",Greek),19));
            if(tab==1){Events(page);Agenda(page);}
            if(ShowMeals())Meals(page);
            return;
        }
        header.Children.Add(Txt(tabs[tab],25));
        if(tab==5){
            var calendar=Box(page);
            calendar.Children.Add(Txt("Ημερολόγιο",17));
            var work=new CheckBox{Content="Μόνο δουλειά",IsChecked=hidden.Contains("calendarFood"),Margin=new Thickness(3,8,0,4)};
            work.Click+=(s,e)=>ChangeSidebar("calendarFood",work.IsChecked!=true);
            calendar.Children.Add(work);
            calendar.Children.Add(Txt("Κρύβει γεύματα, γλυκά και βάρος μόνο στο ημερολόγιο αυτού του PC.",13,"#A6B1CF"));
            SidebarOptions(page);
            var box=Box(page);box.Children.Add(Txt("Λογαριασμός · όλες οι συσκευές",16));
            foreach(string k in new[]{"calendar","food","miniCalendar"})
                box.Children.Add(Txt(PrefLabel(k)+(Enabled(k)?"   ·   Ενεργό":"   ·   Ανενεργό"),15,Enabled(k)?"#80E3BE":"#ACB4CA"));
            box.Children.Add(Act("Επεξεργασία προτιμήσεων",()=>OpenForm("pref",null)));return;
        }
        if(tab==4){
            foreach(string id in books.Keys.OrderBy(k=>BookName(k)).Concat(new[]{""})){
                string key=id;
                if(!Matches(BookName(key)))continue;
                var box=Box(page);var line=new DockPanel();box.Children.Add(line);
                if(key!="")Right(line,Act("Επεξεργασία",()=>OpenForm("book",all["book:"+key])));
                var members=rows.Where(r=>(r.value.bookId??"")==key).ToList();
                int done=members.Count(r=>r.value.done);
                var archived=Act("Αρχείο  "+done,()=>OpenNotebook(key,3));
                archived.Foreground=Ink("#89E7CD");archived.Background=Ink("#163FC7AE");Right(line,archived);
                var count=Txt((members.Count-done)+" ενεργές",13,"#BBCFFF");count.Margin=new Thickness(10,0,14,0);Right(line,count);
                var open=Act("",()=>OpenNotebook(key,0));open.Foreground=Ink(ColorsHex[key==""?2:books[key]]);
                var title=Txt(BookName(key),16,ColorsHex[key==""?2:books[key]]);
                title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
                open.Content=title;open.ToolTip=BookName(key);open.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                line.Children.Add(open);
                if(members.Count>0){
                    var progress=new Grid{Height=4,Margin=new Thickness(10,8,7,3)};
                    progress.Children.Add(new Border{Background=Ink("#35405F"),CornerRadius=new CornerRadius(2)});
                    var fill=new Border{Background=Ink("#72DFBF"),CornerRadius=new CornerRadius(2)};
                    fill.RenderTransform=new ScaleTransform((double)done/members.Count,1);
                    progress.Children.Add(fill);progress.ToolTip=done+" / "+members.Count+" ολοκληρωμένες";box.Children.Add(progress);
                }
            }
        }else{
            foreach(var c in Records("recipe").OrderByDescending(x=>Convert.ToInt64(x.value["updated"]))){
                var r=c;var d=r.value;
                if(!Matches(S(d,"title")+" "+S(d,"ingredients")+" "+S(d,"instructions")+" "+S(d,"notes")))continue;
                var box=Box(page);var line=new DockPanel();box.Children.Add(line);
                Right(line,Act("Επεξεργασία",()=>OpenForm("recipe",r)));line.Children.Add(Txt(S(d,"title"),18,"#BFA9FF"));
                foreach(string k in new[]{"ingredients","instructions","notes"})if(S(d,k)!=""){
                    box.Children.Add(Txt(k=="ingredients"?"Υλικά":k=="instructions"?"Εκτέλεση":"Σημειώσεις",13,"#89BFFF"));
                    var body=Txt(S(d,k));box.Children.Add(body);
                }
            }
        }
        if(page.Children.Count==1)page.Children.Add(Txt("Δεν υπάρχουν καταχωρήσεις.",14,"#9BA6C3"));
    }
    bool ShowMeals(){return Enabled("food")&&(tab==2||!hidden.Contains("calendarFood"));}
    void CalendarView(Panel page){
        var box=Box(page);
        string month=Iso(day).Substring(0,7);
        var events=rows.Where(r=>r.value.date!=null&&r.value.date.StartsWith(month)&&Matches(r.value.client+" "+r.value.note+" "+BookName(r.value.bookId??""))).ToList();
        var dates=new HashSet<string>(Records("food").Select(c=>S(c.value,"date")));
        var sweets=new HashSet<string>(Records("sweet").Where(c=>Yes(c.value,"ate")).Select(c=>S(c.value,"id")));
        var grid=new UniformGrid{Columns=7};box.Children.Add(grid);
        foreach(string name in new[]{"Δε","Τρ","Τε","Πε","Πα","Σα","Κυ"}){
            var t=Txt(name,12,"#A6B1CF");t.HorizontalAlignment=HorizontalAlignment.Center;grid.Children.Add(t);
        }
        if(tab==1&&calendarMode==1){
            var monday=day.AddDays(-(((int)day.DayOfWeek+6)%7));
            for(int j=0;j<7&&monday<=DateTime.MaxValue.AddDays(-j);j++){
                var d=monday.AddDays(j);
                CalendarDay(grid,d,dates,sweets,rows.Where(r=>r.value.date==Iso(d)&&Matches(Title(r)+" "+r.value.note+" "+BookName(r.value.bookId??""))).ToList());
            }
            return;
        }
        var first=new DateTime(day.Year,day.Month,1);
        for(int i=0;i<((int)first.DayOfWeek+6)%7;i++)grid.Children.Add(new Border());
        for(int i=1;i<=DateTime.DaysInMonth(day.Year,day.Month);i++){
            DateTime d=first.AddDays(i-1);string id=Iso(d);
            var list=events.Where(r=>r.value.date==id).ToList();
            if(tab==1){CalendarDay(grid,d,dates,sweets,list);continue;}
            var b=Act("",()=>SelectDay(d));b.Padding=new Thickness(0);b.Height=39;
            var stack=new StackPanel();b.Content=stack;
            var title=Txt(i+(list.Count>0&&list.All(r=>r.value.done)?" ✓":""),14,d==day?"#FFFFFF":d==DateTime.Today?"#87D9FF":"#DCE2FB");
            title.HorizontalAlignment=HorizontalAlignment.Center;title.Margin=new Thickness(0);stack.Children.Add(title);
            var dots=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Height=9};stack.Children.Add(dots);
            var hues=list.Select(r=>ColorsHex[r.value.color]).Distinct().Take(3).ToList();
            if(ShowMeals()){
                if(dates.Contains(id))hues.Add("#61D8B6");
                if(sweets.Contains(id))hues.Add("#FF86B5");
                if(Lookup("weight:"+id)!=null)hues.Add("#80CFFF");
            }
            foreach(string hue in hues)dots.Children.Add(new Border{Width=5,Height=5,CornerRadius=new CornerRadius(3),Margin=new Thickness(1),Background=Ink(hue)});
            if(d==day)b.Background=(Brush)window.FindResource("primary");else if(d==DateTime.Today)b.BorderBrush=Ink("#6EAFFF");
            b.ToolTip=d.ToString("D",Greek);grid.Children.Add(b);
        }
        var stats=new WrapPanel();box.Children.Add(stats);
        var pending=Act("Ολοκληρωμένα  "+events.Count(r=>r.value.done)+" / "+events.Count,()=>{});
        stats.Children.Add(pending);
        var detail=new StackPanel{Visibility=Visibility.Collapsed};box.Children.Add(detail);
        pending.Click+=(s,e)=>{
            detail.Children.Clear();detail.Visibility=Visibility.Visible;
            foreach(var r in events.Where(x=>!x.value.done).OrderBy(x=>x.value.date)){
                var entry=r;detail.Children.Add(Act(entry.value.date.Substring(8)+"   "+entry.value.eventTime+"   "+Title(entry),()=>SelectDay(ParseDate(entry.value.date))));
            }
            if(detail.Children.Count==0)detail.Children.Add(Txt("Δεν υπάρχουν εκκρεμή συμβάντα."));
        };
        if(ShowMeals()){
            var hits=sweets.Where(x=>x.StartsWith(month)).OrderBy(x=>x).ToList();
            stats.Children.Add(Act("Ημέρες με γλυκό  "+hits.Count,()=>{
                detail.Children.Clear();detail.Visibility=Visibility.Visible;
                foreach(string x in hits){string id=x;detail.Children.Add(Act(id.Substring(8)+"   "+S(Lookup("sweet:"+id),"description"),()=>SelectDay(ParseDate(id))));}
                if(hits.Count==0)detail.Children.Add(Txt("Δεν υπάρχουν γλυκά αυτόν τον μήνα."));
            }));
        }
    }
    static string Title(Row r){return String.IsNullOrEmpty(r.value.client)?(r.value.note??"").Split('\n')[0]:r.value.client;}
    Border BookTag(Note n){
        string name=BookName(n.bookId??"");
        int idx;
        if(!books.TryGetValue(n.bookId??"",out idx))idx=n.color;
        var hex=ColorsHex[idx];
        var line=new StackPanel{Orientation=Orientation.Horizontal};
        var icon=new ContentControl{Content=Icon("books",13),Foreground=Ink(hex),VerticalAlignment=VerticalAlignment.Center};
        line.Children.Add(icon);
        line.Children.Add(new TextBlock{Text=name,FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=Ink(hex),
            Margin=new Thickness(6,0,0,0),MaxWidth=93,TextTrimming=TextTrimming.CharacterEllipsis});
        return new Border{Child=line,ToolTip=name,CornerRadius=new CornerRadius(10),Padding=new Thickness(9,4,9,4),
            Background=Ink("#19"+hex.Substring(1)),BorderBrush=Ink("#48"+hex.Substring(1)),BorderThickness=new Thickness(1),
            HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
    }
    void Events(Panel page){
        var items=rows.Where(x=>x.value.date==Iso(day)&&Matches(x.value.client+" "+x.value.note+" "+BookName(x.value.bookId??"")))
            .OrderBy(x=>x.value.done).ThenBy(x=>String.IsNullOrEmpty(x.value.eventTime)?"99:99":x.value.eventTime,StringComparer.Ordinal).ThenByDescending(x=>x.value.pin).ThenByDescending(x=>x.value.updated).ToList();
        var line=new DockPanel();page.Children.Add(line);
        var add=Act("",()=>Edit(null));add.Content=Caption("plus","Νέο συμβάν",16);add.Background=Ink("#343D72");Right(line,add);
        int completed=items.Count(x=>x.value.done);
        line.Children.Add(Txt("Ενεργά συμβάντα   ·   "+(items.Count-completed),15,"#B1BDDC"));
        var history=new StackPanel{Visibility=Visibility.Collapsed};
        if(items.Count==0)Box(page).Children.Add(Txt("Δεν υπάρχουν συμβάντα για αυτή τη μέρα.",14,"#99A8C6"));
        foreach(var entry in items){
            var n=entry.value;
            var hex=n.done?"#76E3C5":ColorsHex[n.color];
            var row=new DockPanel();
            (n.done?history:page).Children.Add(new Border{Child=row,Margin=new Thickness(0,5,0,4),Padding=new Thickness(12,9,14,9),
                BorderBrush=Ink("#42"+hex.Substring(1)),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(15),
                Background=Ink("#1C242C")});
            var check=Act("",()=>{});check.Content=Icon(n.done?"undo":"check",21);check.Foreground=Ink(hex);
            check.ToolTip=n.done?"Επαναφορά":"Ολοκλήρωση";check.VerticalAlignment=VerticalAlignment.Center;
            check.Click+=async(s,e)=>await Toggle(entry,false);row.Children.Add(check);
            var meta=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            if(!String.IsNullOrEmpty(n.eventTime)){
                var when=Txt(n.eventTime,17,"#C5D6FF");when.HorizontalAlignment=HorizontalAlignment.Right;meta.Children.Add(when);
            }
            if(!String.IsNullOrEmpty(n.bookId))meta.Children.Add(BookTag(n));
            DateTime instant;
            bool overdue=!n.done&&(day<DateTime.Today||StartUtc(n.date,n.eventTime,out instant)&&instant<DateTime.UtcNow);
            var state=Txt(n.done?"Ολοκληρώθηκε":overdue?"Εκπρόθεσμο":n.remind?"Υπενθύμιση "+LeadFor(entry)+"′":"Σε εκκρεμότητα",12,overdue?"#FFAA96":hex);state.HorizontalAlignment=HorizontalAlignment.Right;meta.Children.Add(state);
            Right(row,meta);
            var edit=Act("",()=>Edit(entry));if(entry.source!=null)Draggable(edit,entry);edit.ToolTip=n.note;var body=new StackPanel();
            var heading=new DockPanel();
            if(n.pin){var pin=Icon("pin",16);pin.Margin=new Thickness(0,0,6,0);heading.Children.Add(pin);}
            var title=Txt(Title(entry),16,n.done?"#AAB5D0":"#F5F7FF");
            if(n.done)title.TextDecorations=TextDecorations.Strikethrough;
            heading.Children.Add(title);body.Children.Add(heading);
            string preview=Checklist(entry)?ListText(entry):n.note;
            if(String.IsNullOrEmpty(n.client))preview=String.Join("\n",preview.Split('\n').Skip(1));
            if(!String.IsNullOrWhiteSpace(preview)){
                var desc=Txt(preview,14,"#B9C4DE");desc.MaxHeight=40;desc.TextTrimming=TextTrimming.CharacterEllipsis;body.Children.Add(desc);
            }
            edit.Height=Double.NaN;edit.Content=body;edit.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.Children.Add(edit);
        }
        if(completed>0){
            var toggle=Act("",()=>{
                bool expand=history.Visibility!=Visibility.Visible;
                history.Visibility=expand?Visibility.Visible:Visibility.Collapsed;
                if(expand)Enter(history);
            });
            toggle.Content=Caption("check","Ολοκληρωμένα  ·  "+completed+"    ▾",16);
            toggle.Foreground=Ink("#89E7CD");toggle.HorizontalAlignment=HorizontalAlignment.Left;
            toggle.Click+=(s,e)=>toggle.Content=Caption("check","Ολοκληρωμένα  ·  "+completed+(history.Visibility==Visibility.Visible?"    ▴":"    ▾"),16);
            page.Children.Add(toggle);page.Children.Add(history);
        }
    }
    static Image Photo(string url){
        var img=new Image{Height=64,Width=80,Margin=new Thickness(0,4,10,4),Stretch=Stretch.Uniform};
        if(!String.IsNullOrEmpty(url)&&url.StartsWith("data:image/jpeg;base64,"))try{
            using(var ms=new MemoryStream(Convert.FromBase64String(url.Substring(23)))){
                var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.DecodePixelWidth=240;bmp.StreamSource=ms;bmp.EndInit();img.Source=bmp;
            }
        }catch(Exception){img.ToolTip="Η φωτογραφία δεν διαβάζεται.";}
        return img;
    }
    void Meals(Panel page){
        string id=Iso(day);
        var sweet=Lookup("sweet:"+id);var weight=Lookup("weight:"+id);
        var daily=Box(page);
        var quick=new WrapPanel();daily.Children.Add(quick);
        quick.Children.Add(Act(weight==null?"+ Βάρος":S(weight,"kg")+" kg",()=>OpenForm("weight",null)));
        quick.Children.Add(Act(sweet==null?"+ Γλυκό":Yes(sweet,"ate")?"✓ Έφαγα γλυκό":"Χωρίς γλυκό",()=>OpenForm("sweet",null)));
        if(Yes(sweet,"ate"))daily.Children.Add(Txt(S(sweet,"description"),14,"#FFA4C3"));
        var entries=Records("food").Where(r=>S(r.value,"date")==id&&Matches(S(r.value,"name"))).ToList();
        for(int i=0;i<meals.Length;i++){
            int index=i;
            var group=entries.Where(r=>S(r.value,"meal")==meals[index]).ToList();
            if(group.Count==0&&index==4)continue;
            var box=Box(page);var line=new DockPanel();box.Children.Add(line);
            if(index<4)Right(line,Act("+ Προσθήκη",()=>OpenForm("food",null,index)));
            line.Children.Add(Txt(mealNames[index],16,"#B9C9FF"));
            foreach(var item in group){
                var r=item;var row=new DockPanel();box.Children.Add(row);
                if(S(r.value,"photo")!="")row.Children.Add(Photo(S(r.value,"photo")));
                string kcal=S(r.value,"calories");
                var edit=Act("",()=>OpenForm("food",r));edit.Content=Txt(S(r.value,"name")+(kcal==""?"":" · "+kcal+" kcal"));
                edit.HorizontalContentAlignment=HorizontalAlignment.Left;edit.Height=Double.NaN;row.Children.Add(edit);
            }
        }
        if(tab!=2)return;
        var history=Records("weight").OrderBy(x=>x.key).ToList();
        if(history.Count==0)return;
        var chart=Box(page);chart.Children.Add(Txt("Ιστορικό βάρους",17));
        var sample=history.Skip(Math.Max(0,history.Count-30)).ToList();
        if(sample.Count>1){
            var kg=sample.Select(r=>Convert.ToDouble(r.value["kg"])).ToArray();
            double min=kg.Min(),span=Math.Max(.1,kg.Max()-min);
            var plot=new Canvas{Width=460,Height=105};chart.Children.Add(new Viewbox{Height=114,Child=plot});
            var graph=new System.Windows.Shapes.Polyline{Stroke=Ink("#80DABB"),StrokeThickness=2};plot.Children.Add(graph);
            for(int j=0;j<kg.Length;j++){
                double x=6+448.0*j/(kg.Length-1),y=96-86*(kg[j]-min)/span;
                graph.Points.Add(new Point(x,y));var dot=new Border{Width=8,Height=8,CornerRadius=new CornerRadius(4),Background=Ink("#A5F1D9"),ToolTip=S(sample[j].value,"date")+" · "+kg[j]+" kg"};
                Canvas.SetLeft(dot,x-4);Canvas.SetTop(dot,y-4);plot.Children.Add(dot);
            }
            chart.Children.Add(Txt("Τελευταίες "+kg.Length+" μετρήσεις    ·    Μεταβολή "+(kg.Last()-kg.First()).ToString("+0.0;-0.0;0.0",Greek)+" kg",13));
        }
        history.Reverse();
        foreach(var item in history){
            var r=item;chart.Children.Add(Act(ParseDate(S(r.value,"date")).ToString("dd MMM yyyy",Greek)+"     "+S(r.value,"kg")+" kg",()=>OpenForm("weight",r)));
        }
    }

    string formKind,formKey,photo;
    Cloud original;
    readonly Dictionary<string,Control> fields=new Dictionary<string,Control>();
    StackPanel Fields{get{return Get<StackPanel>("Fields");}}
    string PrefLabel(string key){return key=="calendar"?"Ημερολόγιο":key=="food"?"Τι τρώω":"Μικρό ημερολόγιο στις σημειώσεις web";}
    void Field(string key,string label,int max,bool multi=false){
        Fields.Children.Add(Txt(label,13,"#ADC0DF"));
        var box=new TextBox{Text=S(original.value,key),MaxLength=max,AcceptsReturn=multi,TextWrapping=TextWrapping.Wrap,
            Height=multi?96:36,Padding=new Thickness(9,5,9,5),Background=Ink("#101526"),VerticalContentAlignment=multi?VerticalAlignment.Top:VerticalAlignment.Center,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        box.TextChanged+=(s,e)=>changed=true;fields[key]=box;Fields.Children.Add(box);
    }
    void Choice(string key,string label,string[] options,int idx){
        Fields.Children.Add(Txt(label,13,"#ADC0DF"));
        var combo=new ComboBox{ItemsSource=options,SelectedIndex=idx,Height=30,VerticalContentAlignment=VerticalAlignment.Center};
        combo.SelectionChanged+=(s,e)=>{changed=true;QueueDraft();};fields[key]=combo;Fields.Children.Add(combo);
    }
    void Flag(string key,string text,bool on){
        var check=new CheckBox{Content=text,IsChecked=on,Margin=new Thickness(2,10,0,10)};
        check.Click+=(s,e)=>changed=true;fields[key]=check;Fields.Children.Add(check);
    }
    void OpenForm(string kind,Cloud record,int mealIndex=0){
        if(busy||updating||!loaded||Visible("Form")||Visible("Overlay"))return;
        formKind=kind;
        formKey=record!=null?record.key:kind+":"+(kind=="pref"?"visibility":kind=="weight"||kind=="sweet"?Iso(day):Guid.NewGuid().ToString("N"));
        original=record??(all.ContainsKey(formKey)?all[formKey]:new Cloud{key=formKey});
        var d=original.value;
        fields.Clear();Fields.Children.Clear();Alert("FormError","");
        Fields.Children.Add(Txt(kind=="recipe"?"Συνταγή":kind=="book"?"Τετράδιο":kind=="food"?"Γεύμα":kind=="pref"?"Προτιμήσεις εμφάνισης":
            (kind=="weight"?"Βάρος":"Γλυκό")+"  ·  "+ParseDate(formKey.Split(':')[1]).ToString("d MMMM yyyy",Greek),21));
        if(kind=="recipe"){
            Field("title","Τίτλος",160);Field("ingredients","Υλικά",8000,true);Field("instructions","Εκτέλεση",16000,true);Field("notes","Σημειώσεις",4000,true);
        }else if(kind=="book"){
            Field("name","Όνομα τετραδίου",45);Choice("color","Χρώμα",colorNames,Math.Max(0,Array.IndexOf(colors,S(d,"color"))));
        }else if(kind=="pref"){
            foreach(string k in new[]{"calendar","food","miniCalendar"})Flag(k,PrefLabel(k),Enabled(k));
        }else if(kind=="weight")Field("kg","Κιλά (π.χ. 72,5)",8);
        else if(kind=="sweet"){
            Flag("ate","Έφαγα γλυκό",d==null||Yes(d,"ate"));Field("description","Τι γλυκό έφαγες;",160);
            fields["description"].IsEnabled=Checked("ate");
            ((CheckBox)fields["ate"]).Click+=(s,e)=>fields["description"].IsEnabled=Checked("ate");
        }else{
            Field("name","Τι έφαγες;",300);
            Choice("meal","Κατηγορία",mealNames,d==null?mealIndex:Array.IndexOf(meals,S(d,"meal")));
            Fields.Children.Add(Txt("Ημερομηνία",13));
            var initial=d==null?day:ParseDate(S(d,"date"));
            var date=new Button{Tag=initial,Background=Ink("#11172A"),BorderBrush=Ink("#384461"),
                HorizontalContentAlignment=HorizontalAlignment.Left,Content=Caption("calendar",initial.ToString("D",Greek),16)};
            date.Click+=(sender,args)=>OpenDate(date,(DateTime)date.Tag,false,value=>{
                if(value.Value!=(DateTime)date.Tag)changed=true;
                date.Tag=value.Value;date.Content=Caption("calendar",value.Value.ToString("D",Greek),16);
            });
            fields["date"]=date;Fields.Children.Add(date);
            photo=S(d,"photo");var line=new StackPanel{Orientation=Orientation.Horizontal};
            var preview=Photo(photo);line.Children.Add(preview);
            line.Children.Add(Act("Επιλογή φωτογραφίας",()=>{
                var file=new OpenFileDialog{Filter="Εικόνες|*.jpg;*.jpeg;*.png;*.bmp"};
                if(file.ShowDialog(window)!=true)return;
                try{
                    var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.DecodePixelWidth=200;bmp.UriSource=new Uri(file.FileName);bmp.EndInit();
                    if(bmp.PixelHeight>1500)throw new Exception("Μη υποστηριζόμενες διαστάσεις.");
                    for(int quality=80;quality>=10;quality-=10){
                        var enc=new JpegBitmapEncoder{QualityLevel=quality};enc.Frames.Add(BitmapFrame.Create(bmp));
                        using(var ms=new MemoryStream()){
                            enc.Save(ms);if(ms.Length>8192)continue;
                            photo="data:image/jpeg;base64,"+Convert.ToBase64String(ms.ToArray());preview.Source=bmp;changed=true;Alert("FormError","");return;
                        }
                    }
                    throw new Exception("Η φωτογραφία είναι πολύ μεγάλη.");
                }catch(Exception ex){Alert("FormError",ex.Message);}
            }));
            line.Children.Add(Act("Αφαίρεση",()=>{preview.Source=null;photo="";changed=true;}));Fields.Children.Add(line);
        }
        Show("RemoveRecord",d!=null&&kind!="pref");Show("Form",true);Get<Grid>("Dashboard").IsEnabled=false;
        changed=false;Get<ScrollViewer>("FormScroll").ScrollToTop();Enter(Fields);fields.Values.First().Focus();
    }
    void CancelForm(){if(busy)return;if(changed)AskDiscard(CloseForm);else CloseForm();}
    void CloseForm(){
        Show("Form",false);Get<Grid>("Dashboard").IsEnabled=true;
        Fields.Children.Clear();fields.Clear();changed=false;original=null;photo=null;
    }
    bool Checked(string key){return ((CheckBox)fields[key]).IsChecked==true;}
    Data BuildRecord(){
        long now=NowMs();var d=original.value==null?new Data():new Data(original.value);
        d["id"]=formKey.Split(':')[1];
        foreach(var pair in fields)if(pair.Value is TextBox)d[pair.Key]=Lines(((TextBox)pair.Value).Text);
        if(formKind=="pref"){
            foreach(string k in fields.Keys)d[k]=Checked(k);
            return d;
        }
        if(formKind!="book")d["updated"]=now;
        if(!d.ContainsKey("created")&&(formKind=="book"||formKind=="food"||formKind=="recipe"))d["created"]=now;
        if((formKind=="food"||formKind=="book")&&String.IsNullOrWhiteSpace(S(d,"name"))||
            formKind=="recipe"&&String.IsNullOrWhiteSpace(S(d,"title")))throw new Exception("Συμπλήρωσε όνομα ή τίτλο.");
        if(formKind=="book")d["color"]=colors[((ComboBox)fields["color"]).SelectedIndex];
        if(formKind=="sweet"){
            d["ate"]=Checked("ate");if(!Checked("ate"))d["description"]="";
        }
        if(formKind=="weight"){
            decimal kg;
            if(!Decimal.TryParse(S(d,"kg").Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out kg)||kg<1||kg>700||kg*10!=Decimal.Truncate(kg*10))
                throw new Exception("Βάλε βάρος από 1 έως 700 κιλά, με έως ένα δεκαδικό.");
            d["kg"]=kg;d["date"]=d["id"];
        }
        if(formKind=="food"){
            var date=(DateTime?)fields["date"].Tag;if(!date.HasValue)throw new Exception("Επίλεξε ημερομηνία.");
            d["date"]=Iso(date.Value);if(!d.ContainsKey("calories"))d["calories"]=null;
            var meal=meals[((ComboBox)fields["meal"]).SelectedIndex];
            if(meal=="")d.Remove("meal");else d["meal"]=meal;
            if(photo=="")d.Remove("photo");else d["photo"]=photo;
        }
        return d;
    }
    async void StoreRecord(bool remove,bool approved=false){
        if(busy||!Visible("Form"))return;
        if(loading){Alert("FormError","Ο συγχρονισμός είναι σε εξέλιξη. Δοκίμασε ξανά.");return;}
        if(remove&&formKind=="book"&&rows.Any(r=>r.value.bookId==S(original.value,"id"))){
            Alert("FormError","Μετέφερε πρώτα τις σημειώσεις σε άλλο τετράδιο.");return;}
        if(remove&&!approved){Ask("Διαγραφή εγγραφής;","Η εγγραφή θα διαγραφεί από όλες τις συσκευές.","Διαγραφή",()=>StoreRecord(true,true));return;}
        busy=true;Get<Grid>("Form").IsEnabled=false;
        try{
            var value=remove?null:BuildRecord();
            long now=NowMs();
            if(original.version!=null)now=Math.Max(now,Int64.Parse(original.version.Substring(0,16),CultureInfo.InvariantCulture)+1);
            string version=now.ToString("D16",CultureInfo.InvariantCulture)+"-"+Guid.NewGuid();
            var saved=await Call<Cloud>("planner?sweets=2",new{key=formKey,version,@base=original.version,value});
            if(saved.key!=formKey||saved.version!=version||(saved.value==null)!=remove)
                throw new Exception("Η εγγραφή άλλαξε αλλού. Κράτησε τις αλλαγές σου και άνοιξέ την ξανά.");
            all[formKey]=saved;
            if(formKind=="book"){
                string id=formKey.Substring(5);if(remove)books.Remove(id);else books[id]=BookColor(S(value,"color"));
                rows=rows.Select(r=>r.source==null?r:FromCloud(new Cloud{key=r.key,version=r.version,value=r.source},books)).ToList();
            }
            if(formKind=="food"&&!remove)day=ParseDate(S(value,"date"));
            CloseForm();Synced();Render(false);
        }catch(Exception ex){Alert("FormError",ex.Message);}
        finally{busy=false;Get<Grid>("Form").IsEnabled=true;}
    }
}
