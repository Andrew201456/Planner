using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
sealed partial class Planner {
    void Snap(string name,int w=1010,int h=690) {
        var root=Get<Border>("Root");
        var size=new Size(w,h);
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var file=File.Create(name+".png"))encoder.Save(file);
    }
    void CheckSidebar(bool scroll){
        var wide=Get<Grid>("Wide");
        var view=Get<ScrollViewer>("SideScroll");
        if((view.ScrollableHeight>0)!=scroll||view.ScrollableWidth>0||
            Math.Abs(wide.ActualWidth-(Get<Border>("Side").ActualWidth-33))>.5)
            throw new Exception("Sidebar viewport "+view.ExtentHeight+" / "+view.ViewportHeight);
        foreach(string name in new[]{"Create","Updates"}){
            var button=Btn(name);
            if(Math.Abs(button.ActualWidth-wide.ActualWidth)>.5)
                throw new Exception("Clipped sidebar action: "+name);
        }
        double counterRight=-1;
        foreach(string name in new[]{"Tabs","Navigation","BookLinks"}){
            foreach(UIElement item in Get<StackPanel>(name).Children){
                var button=item as Button;
                if(button==null)continue;
                double x=button.TranslatePoint(new Point(),wide).X;
                if(Math.Abs(x)>.5||Math.Abs(button.ActualWidth-view.ViewportWidth)>.5)
                    throw new Exception("Sidebar row outside viewport: "+name);
                if(name=="Tabs")continue;
                var badge=(Border)((DockPanel)button.Content).Children[0];
                double right=badge.TranslatePoint(new Point(badge.ActualWidth,0),button).X;
                if(right>button.ActualWidth-9||badge.ActualWidth<24||
                    (counterRight>=0&&Math.Abs(right-counterRight)>.5))
                    throw new Exception("Sidebar count alignment: "+name);
                counterRight=right;
            }
        }
    }
    public static void Check(){
        var app=new Application();
        var p=new Planner();
        p.Snap("login");
        p.user="demo";p.loaded=true;p.Home();p.timer.Stop();
        p.Get<Grid>("Dashboard").BeginAnimation(UIElement.OpacityProperty,null);
        p.Synced();p.Snap("empty");
        foreach(string key in new[]{"tab2","tab3","export","colors"})p.hidden.Add(key);
        p.books["web"]=1;p.books["work"]=2;
        p.Render();p.Snap("sidebar",1190,790);p.CheckSidebar(false);
        p.Snap("sidebar-short",830,560);p.CheckSidebar(true);
        p.hidden.Clear();p.books.Clear();
        string[] names={"Αίτημα υποστήριξης","Επικοινωνία","Αλλαγές στο e-shop","Αποστολή προσφοράς","Απόθεμα","Τιμολόγηση"};
        string[] bodies={"Έλεγχος συγχρονισμού με το ERP και δοκιμαστική παραγγελία.","Τηλέφωνο την Παρασκευή για το νέο κατάστημα.","Νέο banner στην αρχική και αλλαγή της σειράς των προϊόντων.","Να στείλω την προσφορά για την κατασκευή του νέου site.","Έλεγχος αρχείου εισαγωγής και ενημέρωση κωδικών.","Επιβεβαίωση στοιχείων και αποστολή παραστατικού."};
        for(int i=0;i<6;i++)p.rows.Add(new Row{key=i.ToString(),version="v"+i,value=new Note{
            client=names[i],note=bodies[i],color=(i+2)%5,done=i==5,pin=i<2,updated=1797496000000-i*2503610L}});
        p.rows[5].value.pin=true;
        p.rows[5].value.bookId="work";p.rows[0].value.bookId="work";
        p.rows[0].value.date=p.rows[5].value.date=Iso(DateTime.Today);
        p.Render();p.Snap("cards");
        Func<int> visibleCount=()=>{
            int count=0;
            foreach(StackPanel block in p.Get<WrapPanel>("Cards").Children)
                count+=((WrapPanel)block.Children[1]).Children.Count;
            return count;
        };
        var monday=new DateTime(2026,12,21);
        if(NoteDateGroup(new Note{date="2026-12-20"},monday)!=1 ||
           NoteDateGroup(new Note{date="2026-12-14"},monday)!=4 ||
           NoteDateGroup(new Note{date="2026-12-13"},monday)!=5 ||
           NoteDateGroup(new Note{date="2026-12-21"},monday.AddDays(2))!=3)
            throw new Exception("Note week boundaries");
        if(visibleCount()!=5)throw new Exception("Completed in active notes");
        p.SelectSection(2);if(visibleCount()!=1)throw new Exception("Today");
        p.OpenNotebook("work",0);if(visibleCount()!=1)throw new Exception("Notebook");
        p.Btn("Archive").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(p.section!=3||visibleCount()!=1||p.bookFilter!="work")throw new Exception("Book archive");
        p.Snap("archive",830,560);
        p.Reset();p.Input("Search").Text="Τιμολόγηση";
        if(visibleCount()!=0)throw new Exception("Search included archive");
        p.SelectSection(3);if(visibleCount()!=1)throw new Exception("Archive search");
        p.rows[5].value.done=false;p.Render();
        if(visibleCount()!=0)throw new Exception("Restored in archive");
        p.SelectSection(0);if(visibleCount()!=1)throw new Exception("Missing restored note");
        p.rows[5].value.done=true;p.Reset();
        p.SetMode(true);p.Snap("list",830,560);
        if(p.Get<WrapPanel>("Cards").ItemWidth>p.Get<ScrollViewer>("Scroll").ActualWidth)
            throw new Exception("Card outside viewport");
        // Match a six-note list in three date sections with notebook tags.
        var savedRows=p.rows;
        p.rows=new System.Collections.Generic.List<Row>();
        for(int i=0;i<6;i++)p.rows.Add(new Row{key="density"+i,value=new Note{
            date=Iso(DateTime.Today.AddDays(i<4?-1:i==4?-2:-16)),bookId="work",
            client=names[i],note=bodies[i]+"\r\n"+bodies[i],eventTime="14:30",color=i%5}});
        p.Render();p.Snap("six-notes",1270,860);
        var viewport=p.Get<ScrollViewer>("Scroll");
        if(visibleCount()!=6||viewport.ViewportHeight<=0||viewport.ScrollableHeight>0||
            viewport.ComputedVerticalScrollBarVisibility==Visibility.Visible)
            throw new Exception("Six notes should fit without scrolling: "+viewport.ExtentHeight+" / "+viewport.ViewportHeight);
        p.Snap("short-list",990,560);
        if(viewport.ScrollableHeight<=0)throw new Exception("Overflow must stay reachable");
        p.rows=savedRows;
        p.SetMode(true,true);p.Snap("compact",830,560);
        if(!p.compact||visibleCount()!=5)throw new Exception("Compact");
        p.Fold(false);p.Render();p.Snap("rail",830,560);
        if(!p.folded||!p.Visible("Rail"))throw new Exception("Rail");
        p.Fold(false);p.SetMode(true);
        var group=(StackPanel)p.Get<WrapPanel>("Cards").Children[0];
        var header=(Button)group.Children[0];
        header.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(group.Children[1].Visibility!=Visibility.Collapsed)throw new Exception("Collapse");
        header.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        p.OpenCommands();p.Input("Query").Text="αποστολη";p.Get<ComboBox>("QueryState").SelectedIndex=1;
        p.Snap("commands");
        if(p.Get<ListBox>("MatchesList").Items.Count!=1)throw new Exception("Command search");
        p.CloseCommands();
        p.Edit(p.rows[0]);p.Get<Grid>("Overlay").BeginAnimation(UIElement.OpacityProperty,null);
        p.Snap("editor");
        p.CloseEdit();
        p.Input("Search").Text="αποστολη";
        if(visibleCount()!=1)throw new Exception("Expected one active match");
        p.SelectSection(3);
        if(visibleCount()!=1)throw new Exception("Expected one archived match");
        p.Reset();p.section=1;p.Render();
        if(visibleCount()!=2)throw new Exception("Pins failed");
        p.section=3;p.Render();
        if(visibleCount()!=1)throw new Exception("Filter failed");
        p.Reset();p.filter=2;p.Render();
        if(visibleCount()!=1)throw new Exception("Palette failed");
        var clear=(Button)p.Get<StackPanel>("Palette").Children[5];
        clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(p.filter!=-1||visibleCount()!=5)throw new Exception("Clear failed");
        var json=new System.Web.Script.Serialization.JavaScriptSerializer();
        var wire=json.Serialize(new {key="note:a",version="v1",value=new {id="a",kind="list",title="",text="",date="2026-12-17",
            bookId="personal",items=new[]{new {label="milk",done=true},new {label="milk",done=false}},updated=1800000000000L}});
        var cloud=FromCloud(json.Deserialize<Cloud>(wire),p.books);
        if(cloud.value.note!="milk\nmilk")throw new Exception("Read checklist");
        var updated=Payload(cloud,new Note{client="test",note="milk\r\nmilk\r\nnew",color=2},"a",NowMs(),"");
        if(!true.Equals(System.Linq.Enumerable.First(Items(updated))["done"])||(string)updated["date"]!="2026-12-17"||
            (string)updated["bookId"]!="personal"||System.Linq.Enumerable.Count(Items(updated))!=3)throw new Exception("Write checklist");
        Action<Button> press=b=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        p.rows[2].value.date=p.rows[3].value.date="2026-01-10";
        p.DropOrder(p.rows[2],p.rows[3]);
        if(p.manual.IndexOf("3")>=p.manual.IndexOf("2"))throw new Exception("Card reordering");
        press(p.Btn("Undo"));
        if(p.manual.Count!=0)throw new Exception("Undo manual order");
        p.rows[2].value.date=p.rows[3].value.date=null;
        foreach(string hex in new[]{"#FFFFFF","#000000","#BE132D","#002230","#FFFF00","#ABCDEF"}){
            p.SavePalette(hex,hex);
            if(Luminance(ButtonColor(hex))>.184)throw new Exception("Palette contrast");
        }
        p.SavePalette(null,null);
        p.user="smoke-"+Guid.NewGuid().ToString("N");p.token="local-test";
        Directory.CreateDirectory(dir);
        try{
            p.Edit(null);p.Input("Body").Text="[ ] δοκιμή";p.SaveDraft();
            if(!File.Exists(p.DraftPath(null)))throw new Exception("Draft file");
            p.changed=false;p.CloseEdit();p.Edit(null);p.Recover();
            if(p.Input("Body").Text!="[ ] δοκιμή")throw new Exception("Recover local draft");
            p.PreviewBody(true);
            var container=p.Label("Formatted").Inlines.FirstInline as System.Windows.Documents.InlineUIContainer;
            if(container==null)throw new Exception("Checklist preview");
            var toggle=(CheckBox)container.Child;
            toggle.IsChecked=true;toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            if(p.Input("Body").Text!="[x] δοκιμή")throw new Exception("Checklist edit");
            p.changed=false;p.CloseEdit();
        }finally{
            File.Delete(p.DraftPath(null));p.token="";p.user="demo";
        }
        p.Edit(null);p.Input("Body").Text="δοκιμή";p.Input("Body").SelectAll();p.Format(0);
        if(p.Input("Body").Text!="**δοκιμή**")throw new Exception("Bold");
        p.PreviewBody(true);p.FullEditor();p.Snap("preview",830,560);
        if(new System.Windows.Documents.TextRange(p.Label("Formatted").ContentStart,p.Label("Formatted").ContentEnd).Text.Trim()!="δοκιμή")throw new Exception("Preview");
        p.changed=false;p.CloseEdit();
        p.day=DateTime.Today.AddDays(-7);
        p.Edit(null);p.Snap("create",830,560);
        if(p.eventDate!=DateTime.Today||p.changed)throw new Exception("New note should default to today");
        press(p.Btn("NoDate"));
        if(p.eventDate.HasValue)throw new Exception("Remove default date");
        press(p.Btn("PickDate"));press(p.Btn("DateToday"));
        if(p.eventDate!=DateTime.Today)throw new Exception("Today");
        press(p.Btn("PickDate"));press(p.Btn("DateClear"));
        if(p.eventDate.HasValue||p.Visible("DateLayer"))throw new Exception("Clear date");
        p.changed=false;p.CloseEdit();
        p.rows.Add(cloud);p.day=ParseDate("2026-12-17");p.Go(1);p.Snap("calendar",830,560);
        p.Edit(null);
        if(p.eventDate!=p.day)throw new Exception("Missing day");
        p.CloseEdit();
        p.day=new DateTime(2028,1,25);p.Edit(null);press(p.Btn("PickDate"));
        if(p.Visible("DateClear")||p.Visible("NoDate"))throw new Exception("Required date");
        press(p.Btn("DatePrev"));press(p.Btn("DateClose"));
        if(p.changed||p.eventDate!=p.day)throw new Exception("Cancel changed draft");
        press(p.Btn("PickDate"));press(p.Btn("DateNext"));p.Snap("dates",830,560);
        var leap=new DateTime(2028,2,29);
        foreach(UIElement cell in p.Get<System.Windows.Controls.Primitives.UniformGrid>("DateGrid").Children){
            var button=cell as Button;
            if(button!=null&&leap.Equals(button.Tag)){press(button);break;}
        }
        if(p.eventDate!=leap||!p.changed)throw new Exception("Leap day");
        p.SetEventDate(DateTime.Today.AddDays(2));
        press(p.Btn("PickTime"));
        p.Get<System.Windows.Controls.ListBox>("ClockHour").SelectedIndex=23;
        p.Get<System.Windows.Controls.ListBox>("ClockMinute").SelectedIndex=59;
        press(p.Btn("ClockApply"));
        if(p.Input("EventTime").Text!="23:59"||p.Visible("ClockLayer"))throw new Exception("Clock apply");
        press(p.Btn("PickTime"));
        if(p.Get<System.Windows.Controls.ListBox>("ClockMinute").SelectedIndex!=59)throw new Exception("Clock reopen");
        p.Get<System.Windows.Controls.ListBox>("ClockHour").SelectedIndex=0;
        press(p.Btn("ClockCancel"));
        if(p.Input("EventTime").Text!="23:59")throw new Exception("Clock cancel");
        p.Input("EventTime").Text="0015";p.Get<CheckBox>("Remind").IsChecked=true;p.PreviewAlarm();
        var timed=new Note{date=Iso(p.eventDate.Value),client="Timed",note="Test"};
        if(!p.ReadSchedule(timed)||timed.eventTime!="00:15"||!timed.remind)throw new Exception("Time editor");
        p.Snap("timed",830,560);
        DateTime start;
        if(!StartUtc(timed.date,timed.eventTime,out start)||Due(timed,start.AddMinutes(-31))||
            !Due(timed,start.AddMinutes(-30))||!Due(timed,start.AddSeconds(-1))||Due(timed,start))
            throw new Exception("Reminder window");
        timed.done=true;if(Due(timed,start.AddMinutes(-30)))throw new Exception("Completed alarm");
        timed.done=false;timed.remind=false;if(Due(timed,start.AddMinutes(-30)))throw new Exception("Opt-out");
        timed.remind=true;
        var payload=Payload(null,timed,"timed",NowMs(),"");
        var saved=FromCloud(new Cloud{key="note:timed",value=payload},p.books);
        var toggled=Payload(saved,new Note{client="Timed",note="Test",pin=true},"timed",NowMs(),"");
        if(!saved.value.remind||saved.value.eventTime!="00:15"||!Yes(toggled,"remind30")||
            S(toggled,"eventTime")!="00:15")throw new Exception("Lost schedule");
        p.Input("EventTime").Text="24:60";
        if(p.ReadSchedule(timed))throw new Exception("Invalid time");
        press(p.Btn("ClearTime"));
        if(!p.ReadSchedule(timed)||timed.remind||timed.eventTime!="")throw new Exception("Clear time");
        p.changed=false;p.CloseEdit();
        p.Go(2);p.OpenForm("food",null);((TextBox)p.fields["name"]).Text="Test";
        press((Button)p.fields["date"]);press(p.Btn("DateToday"));
        if(S(p.BuildRecord(),"date")!=Iso(DateTime.Today))throw new Exception("Meal date");
        p.CloseForm();
        for(int i=2;i<=5;i++){p.Go(i);p.Snap("page"+i);p.CreateItem();p.Snap("form"+i,830,560);p.CloseForm();}
        p.Go(2);p.OpenForm("weight",null);((TextBox)p.fields["kg"]).Text="72,5";
        if((decimal)p.BuildRecord()["kg"]!=72.5m)throw new Exception("Weight");
        p.CloseForm();p.OpenForm("sweet",null);if(!Yes(p.BuildRecord(),"ate"))throw new Exception("Sweet");
        p.CloseForm();p.Go(0);p.Edit(cloud);
        if(p.eventDate!=ParseDate("2026-12-17"))throw new Exception("Existing date changed");
        if(!p.Input("Body").Text.StartsWith("[x] milk"))throw new Exception("Checklist status");
        p.CloseEdit();
        p.hidden.Add("tab0");p.hidden.Add("tab1");p.Go(0);
        if(p.tab!=4)throw new Exception("Sidebar fallback");
        for(int i=0;i<5;i++)p.hidden.Add("tab"+i);
        p.Render();if(p.tab!=5)throw new Exception("Preferences unavailable");
        p.hidden.Clear();p.hidden.Add("colors");p.hidden.Add("filter1");p.Go(0);
        if(p.Visible("ColorGroup")||p.Get<StackPanel>("Navigation").Children.Count!=3)throw new Exception("Hidden filters");
        p.hidden.Clear();p.books["web"]=2;p.bookFilter="web";p.Edit(null);
        if((string)p.Get<ComboBox>("Notebook").SelectedValue!="web")throw new Exception("Notebook target");
        p.Input("Subject").Text="Checkout";p.CloseEdit();
        if(!p.Visible("Confirm"))throw new Exception("No dialog");
        p.Resolve(false);if(p.Input("Subject").Text!="Checkout")throw new Exception("Lost draft");
        p.CloseEdit();p.Resolve(true);if(p.Visible("Overlay"))throw new Exception("Discard");
        p.calendarMode=1;p.Go(1);p.Snap("week");
        p.calendarMode=2;p.Render();p.Snap("day");p.calendarMode=0;
        p.available=true;p.UpdateBadge();p.Snap("update");
        p.available=false;p.UpdateBadge();
        reduced=true;p.ApplyMotion();if(Motion)throw new Exception("Reduce motion");
        p.hidden.Add("calendarFood");p.Go(1);
        if(p.ShowMeals())throw new Exception("Calendar privacy");
        p.Snap("workCalendar",830,560);p.Go(2);
        if(!p.ShowMeals())throw new Exception("Meal tab unavailable");
        p.window.Close();
    }
}
class Smoke {
    [STAThread] public static int Main(){
        try{Planner.Check();Console.WriteLine("Passed");return 0;}
        catch(Exception ex){Console.WriteLine(ex.ToString());return 1;}
    }
}
