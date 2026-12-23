using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

sealed partial class Planner {
    static bool reduced;
    static bool Motion {get{return !reduced&&SystemParameters.ClientAreaAnimation;}}
    bool compact,folded,fullEditor,checking,available;
    int calendarMode;
    readonly HashSet<int> collapsed=new HashSet<int>();
    readonly DispatcherTimer checkingTimer=new DispatcherTimer{Interval=TimeSpan.FromMinutes(30)};
    readonly DispatcherTimer draftTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(650)};
    readonly DispatcherTimer toastTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(6)};
    static readonly int[] leads={5,10,15,30,60,120,1440};
    readonly List<string> manual=new List<string>();
    Action undo;
    string Local(string ext){return Path.ChangeExtension(SidebarPath(),ext);}
    static DoubleAnimation Ease(double from,double to,int ms=210){
        return new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
    }
    void InitStudio(){
        Paths["compact"]="M4 5 H20 M4 10 H20 M4 15 H20 M4 20 H20";
        Paths["rail"]="M3 4 H21 V20 H3 Z M10 4 V20";
        Paths["pen"]="M4 16 L16 4 L20 8 L8 20 L3 21 Z M14 6 L18 10";
        Paths["bell"]="M4 17 Q6 15 6 10 A6 6 0 0 1 18 10 Q18 15 20 17 Z M10 20 Q12 23 14 20";
        Paths["down"]="M5 9 L12 16 L19 9";
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open()){
            dc.DrawRoundedRectangle(Ink("#21483F"),null,new Rect(0,0,40,40),12,12);
            dc.DrawGeometry(Ink("#8AE6C6"),null,Geometry.Parse("M10 31 V10 H22 A8 8 0 1 1 22 26 H18 L21 21 H22 A3 3 0 1 0 22 15 H15 V28 Z"));
        }
        var mark=new DrawingImage(drawing);mark.Freeze();
        Get<Image>("Logo").Source=Get<Image>("LoginLogo").Source=Get<Image>("UpdateIcon").Source=window.Icon=mark;
        Btn("Fold").Content=Icon("rail",18);Click("Fold",()=>Fold(true));
        Btn("Compact").Content=Icon("compact",18);Click("Compact",()=>SetMode(true,true));
        Get<Border>("Keys").MouseLeftButtonUp+=(s,e)=>OpenCommands();
        Click("Escape",CloseCommands);
        Input("Query").TextChanged+=(s,e)=>Commands();
        Input("QueryDay").TextChanged+=(s,e)=>{Show("DayHint",Input("QueryDay").Text=="");Commands();};
        foreach(string name in new[]{"QueryBook","QueryState"})Get<ComboBox>(name).SelectionChanged+=(s,e)=>Commands();
        Get<ListBox>("MatchesList").PreviewMouseLeftButtonUp+=(s,e)=>{
            if(ItemsControl.ContainerFromElement(Get<ListBox>("MatchesList"),e.OriginalSource as DependencyObject)!=null)RunCommand();
        };
        toastTimer.Tick+=(s,e)=>Dismiss();
        Click("Undo",()=>{var a=undo;Dismiss();if(a!=null)a();});
        Click("Full",FullEditor);Btn("Full").Content=Icon("max",16);
        Click("Recover",Recover);
        Click("Forget",()=>Ask("Απόρριψη πρόχειρου;","Θα αφαιρεθεί μόνο το τοπικό πρόχειρο. Η σημείωση παραμένει όπως είναι.","Απόρριψη πρόχειρου",()=>{
            recovered=null;ClearDraft();Show("Recover",false);Show("Forget",false);Label("DraftState").Text="";QueueDraft();
        }));
        draftTimer.Tick+=(s,e)=>{draftTimer.Stop();SaveDraft();};
        foreach(string name in new[]{"Subject","Body","EventTime"})Input(name).TextChanged+=(s,e)=>QueueDraft();
        var lead=Get<ComboBox>("Lead");
        lead.ItemsSource=leads.Select(x=>x==1440?"1 μέρα πριν":x+"′ πριν").ToArray();
        lead.SelectedIndex=3;
        lead.SelectionChanged+=(s,e)=>{if(Visible("Overlay")){changed=true;PreviewAlarm();QueueDraft();}};
        Toolbar();
        checkingTimer.Tick+=async(s,e)=>await Probe();
        window.ContentRendered+=async(s,e)=>{checkingTimer.Start();await Probe();};
        window.Closed+=(s,e)=>{checkingTimer.Stop();draftTimer.Stop();toastTimer.Stop();};
        window.Deactivated+=(s,e)=>SaveDraft();
        foreach(string name in new[]{"Scroll","Details"})SmoothScroll(Get<ScrollViewer>(name));
        Btn("Create").MouseEnter+=(s,e)=>Lift(Btn("Create"),-2);
        Btn("Create").MouseLeave+=(s,e)=>Lift(Btn("Create"),0);
    }
    void SmoothScroll(ScrollViewer view){
        var timerScroll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(16)};
        double target=0;
        timerScroll.Tick+=(s,e)=>{
            target=Math.Min(view.ScrollableHeight,target);
            double diff=target-view.VerticalOffset;
            if(!view.IsVisible||Math.Abs(diff)<2||!Motion){timerScroll.Stop();if(view.IsVisible)view.ScrollToVerticalOffset(target);return;}
            view.ScrollToVerticalOffset(view.VerticalOffset+diff*.32);
        };
        view.PreviewMouseWheel+=(s,e)=>{
            if(!Motion||e.Handled)return;
            if(!timerScroll.IsEnabled)target=view.VerticalOffset;
            target=Math.Max(0,Math.Min(view.ScrollableHeight,target-e.Delta*.82));
            timerScroll.Start();e.Handled=true;
        };
        view.PreviewMouseDown+=(s,e)=>timerScroll.Stop();
    }
    void Dismiss(){toastTimer.Stop();Show("Toast",false);undo=null;}
    void Notify(string msg,Action revert=null){
        Dismiss();undo=revert;Show("Undo",undo!=null);Label("ToastText").Text=msg;
        Show("Toast",true);Enter(Get<Border>("Toast"));toastTimer.Start();
    }
    void LoadLocal(){
        manual.Clear();collapsed.Clear();calendarMode=0;
        try{if(File.Exists(Local("order")))manual.AddRange(File.ReadAllLines(Local("order")));}catch(IOException){}catch(UnauthorizedAccessException){}
        reduced=hidden.Contains("motion");ApplyMotion();
        ApplyPalette(null,null);
        try{
            if(File.Exists(Local("theme"))){
                var colors=File.ReadAllLines(Local("theme"));
                if(colors.Length==2&&ValidColor(colors[0])&&ValidColor(colors[1]))ApplyPalette(colors[0],colors[1]);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        folded=!hidden.Contains("wide");Fold(false);
        SetMode(hidden.Contains("list"),hidden.Contains("compact"));
    }
    void ApplyMotion(){
        var spark=Get<UIElement>("Spark");
        spark.BeginAnimation(UIElement.OpacityProperty,Motion?new DoubleAnimation(.55,1,TimeSpan.FromSeconds(1.9)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever}:null);
        UpdateBadge();
    }
    void Fold(bool persist){
        folded=!folded;
        var side=Get<Border>("Side");double before=side.Width;
        side.Width=folded?62:244;
        Show("Wide",!folded);Show("Rail",folded);
        if(Motion&&persist)side.BeginAnimation(FrameworkElement.WidthProperty,Ease(before,side.Width));
        if(persist)ChangeSidebar("wide",!folded);
    }
    static Border SideCount(int count,bool selected){
        return new Border{
            MinWidth=24,Height=20,Padding=new Thickness(5,0,5,0),CornerRadius=new CornerRadius(7),
            VerticalAlignment=VerticalAlignment.Center,Background=Ink(selected?"#294B46":"#1E262D"),
            Child=new TextBlock{Text=count.ToString(),FontSize=12,FontWeight=FontWeights.Normal,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                Foreground=Ink(selected?"#ABEFDA":"#B4C3CF")}
        };
    }
    void NavigationExtras(){
        var rail=Get<StackPanel>("Rail");rail.Children.Clear();
        if(folded){
            rail.Margin=new Thickness(0,12,0,0);
            Action<string,string,Action,bool> add=(id,name,action,active)=>{
                var b=Act("",action);b.Content=Icon(id,19);b.ToolTip=name;b.Width=42;b.Height=40;
                if(active){b.Background=Ink("#23433D");b.Foreground=Ink("#90F1CC");}
                System.Windows.Automation.AutomationProperties.SetName(b,name);rail.Children.Add(b);
            };
            add("rail","Ανάπτυξη",()=>Fold(true),false);
            add("plus",actions[tab],CreateItem,true);
            foreach(int i in new[]{1,0,4,2,3,5})if(Available(i)){
                int index=i;add(icons[i],tabs[i],()=>Go(index),tab==i);
            }
            add("update",available?"Διαθέσιμη ενημέρωση":"Έλεγχος νέων εκδόσεων",UpdateApp,available);
        }
        
        var marker=Get<Border>("Marker");
        int selected=Array.IndexOf(new[]{1,0,4,2,3,5}.Where(Available).ToArray(),tab);
        Show("Marker",selected>=0);
        double y=selected*38+10;
        var old=marker.RenderTransform as TranslateTransform;
        var shift=new TranslateTransform(0,y);marker.RenderTransform=shift;
        if(old!=null&&Motion&&old.Y!=y)shift.BeginAnimation(TranslateTransform.YProperty,Ease(old.Y,y));
        var links=Get<StackPanel>("BookLinks");links.Children.Clear();
        if(tab!=0||!Available(4)||books.Count==0)return;
        var label=Txt("ΤΕΤΡΑΔΙΑ",11,"#99A8B1");label.Margin=new Thickness(12,14,0,5);links.Children.Add(label);
        var counts=rows.Where(x=>!x.value.done).ToLookup(x=>x.value.bookId);
        foreach(var key in books.Keys.OrderBy(BookName)){
            string id=key;
            var b=Act("",()=>OpenNotebook(id,0));var line=new DockPanel();
            b.Margin=new Thickness(0,2,0,2);b.Padding=new Thickness(11,0,10,0);
            Right(line,SideCount(counts[id].Count(),id==bookFilter));
            line.Children.Add(new Border{Width=9,Height=12,CornerRadius=new CornerRadius(3),Margin=new Thickness(5,0,12,0),VerticalAlignment=VerticalAlignment.Center,Background=Ink(ColorsHex[books[id]])});
            var name=Txt(BookName(id),13,"#C5D0D9");name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;
            line.Children.Add(name);b.Content=line;b.Height=29;b.ToolTip=name.Text;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            if(id==bookFilter)b.Background=Ink("#26363D");links.Children.Add(b);
        }
    }
    async Task Probe(){
        if(checking||updating||quit)return;
        checking=true;UpdateBadge();
        try{
            using(var web=new WebClient{Encoding=Encoding.UTF8}){
                web.Headers["User-Agent"]="PlannerDesktop/"+Ver;
                var json=await web.DownloadStringTaskAsync("https://api.github.com/repos/"+Repo+"/releases?per_page=100");
                var releases=new JavaScriptSerializer{MaxJsonLength=8000000}.Deserialize<Release[]>(json);
                available=releases.Any(x=>!x.draft&&!x.prerelease&&Regex.IsMatch(x.tag_name,@"^desktop-v\d+\.\d+\.\d+$")&&new Version(x.tag_name.Substring(9))>new Version(Ver)&&x.assets.Any(a=>a.name=="Planner.exe"&&!String.IsNullOrEmpty(a.digest)));
            }
        }catch(Exception){/* Remain quiet offline and retry on the next interval. */}
        finally{checking=false;UpdateBadge();if(folded&&loaded)NavigationExtras();}
    }
    void UpdateBadge(){
        foreach(var key in new[]{"Updates","LoginUpdate"}){
            var b=Btn(key);
            var icon=Icon(available?"update":"refresh",16);
            var row=new StackPanel{Orientation=Orientation.Horizontal};row.Children.Add(icon);
            row.Children.Add(new TextBlock{Text=available?"Διαθέσιμη ενημέρωση":checking?"Έλεγχος εκδόσεων…":key=="Updates"?"Έλεγχος νέων εκδόσεων":"Έλεγχος για ενημερώσεις  ·  v"+Ver,Margin=new Thickness(7,0,0,0)});
            b.Content=row;b.Foreground=Ink(available?"#99F7D5":"#BDC9D4");
            if(Motion&&checking){
                var spin=new RotateTransform();icon.RenderTransformOrigin=new Point(.5,.5);icon.RenderTransform=spin;
                spin.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(0,360,TimeSpan.FromSeconds(1.5)){RepeatBehavior=RepeatBehavior.Forever});
            }
            b.Effect=null;
            if(available){
                var glow=new DropShadowEffect{BlurRadius=15,ShadowDepth=0,Color=Ink("#5DE0B5").Color,Opacity=.48};
                if(Motion)glow.BeginAnimation(DropShadowEffect.OpacityProperty,new DoubleAnimation(.2,.8,TimeSpan.FromSeconds(1.65)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
                b.Effect=glow;
            }
        }
    }
    void OpenCommands(){
        if(!loaded||busy||updating||Visible("Commands")||Visible("Overlay")||Visible("Form"))return;
        var book=Get<ComboBox>("QueryBook");
        book.DisplayMemberPath="Value";book.SelectedValuePath="Key";
        book.ItemsSource=new[]{new KeyValuePair<string,string>("*","Όλα τα τετράδια")}.Concat(books.Keys.Concat(new[]{""}).Distinct().Select(k=>new KeyValuePair<string,string>(k,BookName(k)))).ToList();
        book.SelectedIndex=0;
        var state=Get<ComboBox>("QueryState");state.ItemsSource=new[]{"Όλες οι καταστάσεις","Ενεργές","Καρφιτσωμένες","Ολοκληρωμένες"};state.SelectedIndex=0;
        Input("Query").Clear();Input("QueryDay").Clear();
        Show("Commands",true);Get<Grid>("Dashboard").IsEnabled=false;Commands();Enter(Get<Grid>("Commands"));Input("Query").Focus();
    }
    void CloseCommands(){Show("Commands",false);Get<Grid>("Dashboard").IsEnabled=true;Input("Search").Focus();}
    void RunCommand(){
        var item=Get<ListBox>("MatchesList").SelectedItem as ListBoxItem;
        if(item==null)return;CloseCommands();((Action)item.Tag)();
    }
    void Commands(){
        if(!Visible("Commands"))return;
        var list=Get<ListBox>("MatchesList");list.Items.Clear();
        string q=Input("Query").Text.Trim(),book=Get<ComboBox>("QueryBook").SelectedValue as string,when=Input("QueryDay").Text.Trim();
        int state=Get<ComboBox>("QueryState").SelectedIndex;
        Func<string,bool> match=t=>Greek.CompareInfo.IndexOf(t,q,CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0;
        Action<string,Action> add=(caption,action)=>list.Items.Add(new ListBoxItem{Content=new TextBlock{Text=caption,TextTrimming=TextTrimming.CharacterEllipsis},Tag=action});
        if(state==0&&book=="*"&&when==""){
            add("＋   Νέα σημείωση   "+q,()=>{Go(0);Edit(null);Input("Subject").Text=q.Substring(0,Math.Min(160,q.Length));Input("Subject").CaretIndex=Input("Subject").Text.Length;});
            for(int i=0;i<tabs.Length;i++){int index=i;if(Available(i)&&match(tabs[i]))add("→   "+tabs[i],()=>Go(index));}
        }
        foreach(var row in rows.OrderByDescending(x=>x.value.updated)){
            var r=row;var n=r.value;
            if(book!="*"&&(n.bookId??"")!=book||state==1&&n.done||state==2&&!n.pin||state==3&&!n.done)continue;
            string date=NoteDay(n).ToString("dd/MM/yyyy");
            if(when!=""&&!date.Contains(when)&&!Iso(NoteDay(n)).Contains(when))continue;
            if(match(n.client+" "+n.note+" "+BookName(n.bookId??"")))add((n.done?"✓   ":"•   ")+date+"    "+Title(r)+"    ·    "+BookName(n.bookId??""),()=>{Go(0);Edit(r);});
        }
        if(list.Items.Count>0)list.SelectedIndex=0;
    }
    void CommandKey(KeyEventArgs e){
        if(e.Key==Key.Escape){CloseCommands();e.Handled=true;return;}
        if(e.OriginalSource is ComboBox||e.OriginalSource is Button||Get<ComboBox>("QueryBook").IsKeyboardFocusWithin||Get<ComboBox>("QueryState").IsKeyboardFocusWithin)return;
        var list=Get<ListBox>("MatchesList");
        if(e.Key==Key.Enter)RunCommand();
        else if((e.Key==Key.Up||e.Key==Key.Down)&&list.Items.Count>0){
            list.SelectedIndex=(list.SelectedIndex+list.Items.Count+(e.Key==Key.Up?-1:1))%list.Items.Count;
            list.ScrollIntoView(list.SelectedItem);
        }else return;
        e.Handled=true;
    }
    static DateTime NoteDay(Note n){
        return String.IsNullOrEmpty(n.date)?new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddMilliseconds(n.updated).ToLocalTime().Date:ParseDate(n.date);
    }
    static void Lift(UIElement item,double y){
        if(!Motion)return;
        var t=item.RenderTransform as TranslateTransform;
        if(t==null){t=new TranslateTransform();item.RenderTransform=t;}
        double from=t.Y;t.Y=y;t.BeginAnimation(TranslateTransform.YProperty,Ease(from,y,160));
    }
    Row dragged;
    void Draggable(FrameworkElement element,Row row){
        Point? start=null;
        element.PreviewMouseLeftButtonDown+=(s,e)=>start=e.GetPosition(window);
        element.PreviewMouseLeftButtonUp+=(s,e)=>start=null;
        element.PreviewMouseMove+=(s,e)=>{
            if(!start.HasValue||e.LeftButton!=MouseButtonState.Pressed||busy||updating||(e.GetPosition(window)-start.Value).Length<8)return;
            start=null;e.Handled=true;Mouse.Capture(null);
            dragged=row;
            try{DragDrop.DoDragDrop(element,new DataObject("Planner.Note",row.key),DragDropEffects.Move);}
            finally{dragged=null;}
        };
    }
    void PersistOrder(){
        if(user=="demo"&&token=="")return;
        try{File.WriteAllLines(Local("order"),manual);}
        catch(Exception){Notify("Η σειρά ισχύει μόνο μέχρι να κλείσεις το Planner.");}
    }
    void DropOrder(Row from,Row to){
        if(from==null||from==to||!rows.Contains(from)||!rows.Contains(to))return;
        if(NoteDateGroup(from.value,DateTime.Today)!=NoteDateGroup(to.value,DateTime.Today)||from.value.pin!=to.value.pin){
            Notify("Σύρε μέσα στην ίδια ενότητα και ομάδα καρφιτσώματος.");return;
        }
        var beforeMove=CardPositions();var previous=manual.ToArray();
        var ordered=rows.OrderBy(r=>OrderOf(r)).ThenByDescending(r=>r.value.updated).Select(r=>r.key).ToList();
        int dest=ordered.IndexOf(to.key);ordered.Remove(from.key);ordered.Insert(dest,from.key);
        manual.Clear();manual.AddRange(ordered);Render(false);MoveCards(beforeMove);
        Notify("Νέα σειρά σε αυτό το PC",()=>{manual.Clear();manual.AddRange(previous);PersistOrder();Render(false);});PersistOrder();
    }
    int OrderOf(Row r){int index=manual.IndexOf(r.key);return index<0?-1:index;}
    IEnumerable<FrameworkElement> VisibleCards(){
        var view=Get<ScrollViewer>("Scroll");
        foreach(StackPanel block in Get<WrapPanel>("Cards").Children){
            var group=(WrapPanel)block.Children[1];
            if(!group.IsVisible)continue;
            foreach(FrameworkElement card in group.Children){
                double y=card.TranslatePoint(new Point(),view).Y;
                if(y>view.ActualHeight)yield break;
                if(y+card.ActualHeight>=0)yield return card;
            }
        }
    }
    Dictionary<string,Point> CardPositions(){
        if(!Motion||tab!=0||!window.IsVisible||!Visible("Scroll"))return null;
        var positions=new Dictionary<string,Point>();
        foreach(var item in VisibleCards())positions[(string)item.Tag]=item.TranslatePoint(new Point(),window);
        return positions;
    }
    void MoveCards(Dictionary<string,Point> before){
        if(!Motion||before==null||before.Count==0||tab!=0||!Visible("Scroll"))return;
        Get<WrapPanel>("Cards").UpdateLayout();
        foreach(var card in VisibleCards()){
            Point old;
            if(!before.TryGetValue((string)card.Tag,out old)){Fade(card);continue;}
            Vector delta=old-card.TranslatePoint(new Point(),window);
            if(delta.Length<2)continue;
            var move=new TranslateTransform();card.RenderTransform=move;
            move.BeginAnimation(TranslateTransform.XProperty,Ease(delta.X,0,230));
            move.BeginAnimation(TranslateTransform.YProperty,Ease(delta.Y,0,230));
        }
    }
    void Group(Panel panel,int index,string name,List<Row> items){
        var block=new StackPanel();
        var cards=new WrapPanel();
        var button=Act("",()=>{});button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        button.Height=listMode?28:34;
        button.Margin=new Thickness(5,panel.Children.Count==0?0:listMode?4:12,5,0);
        button.Padding=new Thickness(4,0,5,0);
        var line=new DockPanel();button.Content=line;
        var arrow=new ContentControl{Width=16,VerticalAlignment=VerticalAlignment.Center,Foreground=Ink("#90B2AE")};line.Children.Add(arrow);
        var title=Txt(name,14,index==0?"#95E4CA":"#C1CED5");title.FontWeight=FontWeights.SemiBold;title.Margin=new Thickness(9,0,10,0);line.Children.Add(title);
        line.Children.Add(new Border{CornerRadius=new CornerRadius(8),Background=Ink("#25323A"),Padding=new Thickness(5,0,5,0),VerticalAlignment=VerticalAlignment.Center,Child=Txt(items.Count.ToString(),11,"#BED0D9")});
        line.Children.Add(new Border{Height=1,Background=Ink("#303940"),Margin=new Thickness(14,0,0,0)});
        Action refresh=()=>{
            bool open=!collapsed.Contains(index);
            arrow.Content=Icon(open?"down":"next",14);
            cards.Visibility=open?Visibility.Visible:Visibility.Collapsed;
            if(open&&cards.Children.Count==0)foreach(var row in items)cards.Children.Add(Card(row));
            button.ToolTip=(open?"Σύμπτυξη · ":"Ανάπτυξη · ")+name;
        };
        button.Click+=(s,e)=>{if(!collapsed.Add(index))collapsed.Remove(index);refresh();Fit();Enter(cards);};
        block.Children.Add(button);block.Children.Add(cards);panel.Children.Add(block);refresh();
    }
    Button Tool(string icon,string tip,Action action){
        var b=Act("",action);b.Content=Icon(icon,16);b.ToolTip=tip;b.Padding=new Thickness(0);b.Height=b.Width=28;
        System.Windows.Automation.AutomationProperties.SetName(b,tip);return b;
    }
    FrameworkElement Card(Row row){
        var n=row.value;var tint=Ink(ColorsHex[n.color]);
        var frame=new Border{Tag=row.key,Margin=listMode?new Thickness(6,2,6,2):new Thickness(6,5,6,5),
            Height=compact?46:listMode?70:214,
            BorderBrush=Ink("#35434A"),Background=new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString("#202A31"),
                (Color)ColorConverter.ConvertFromString("#192229"),90),
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(listMode?12:17),AllowDrop=true};
        var shadow=new DropShadowEffect{Color=tint.Color,BlurRadius=18,ShadowDepth=2,Opacity=.075};
        frame.Effect=shadow;
        var layout=new Grid();frame.Child=layout;
        var open=Act("",()=>Edit(row));open.Height=Double.NaN;open.Margin=new Thickness(0);open.Padding=new Thickness(0);
        open.HorizontalContentAlignment=HorizontalAlignment.Stretch;open.VerticalContentAlignment=VerticalAlignment.Stretch;
        open.ToolTip="Επεξεργασία · Σύρε για αναδιάταξη";
        System.Windows.Automation.AutomationProperties.SetName(open,Title(row));layout.Children.Add(open);Draggable(open,row);
        frame.Drop+=(s,e)=>{DropOrder(dragged,row);e.Handled=true;};
        var body=new Grid{Height=frame.Height-2};open.Content=body;
        var accent=new Border{HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Stretch,
            Width=3,Background=new SolidColorBrush(Color.FromArgb(210,tint.Color.R,tint.Color.G,tint.Color.B)),
            CornerRadius=new CornerRadius(2),Margin=new Thickness(0,compact?11:listMode?17:27,0,compact?11:listMode?17:27)};
        body.Children.Add(accent);
        var text=new StackPanel{Margin=listMode?new Thickness(46,0,compact?230:206,0):new Thickness(18,compact?0:48,14,compact?0:39),
            VerticalAlignment=listMode||compact?VerticalAlignment.Center:VerticalAlignment.Top};
        var title=Txt(String.IsNullOrWhiteSpace(n.client)?"Χωρίς τίτλο":n.client,compact?15:listMode?17:20,n.done?"#A9B6C2":"#F5F7F8");
        title.FontWeight=FontWeights.SemiBold;title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
        if(listMode)title.Margin=new Thickness(2,0,2,0);
        if(n.done)title.TextDecorations=TextDecorations.Strikethrough;
        text.Children.Add(title);
        if(!compact){
            var preview=Txt("",14,"#B5C1C9");preview.LineHeight=listMode?20:21;preview.MaxHeight=listMode?21:67;
            if(listMode)preview.TextWrapping=TextWrapping.NoWrap;
            preview.TextTrimming=TextTrimming.CharacterEllipsis;preview.Margin=new Thickness(2,listMode?2:4,0,0);
            string raw=Checklist(row)?ListText(row):n.note??"";
            raw=raw.Substring(0,Math.Min(360,raw.Length));
            Markup(preview,listMode?Lines(raw).Replace("\n"," "):raw);
            text.Children.Add(preview);
        }
        body.Children.Add(text);
        var meta=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=compact?VerticalAlignment.Center:VerticalAlignment.Bottom,
            HorizontalAlignment=listMode?HorizontalAlignment.Right:HorizontalAlignment.Left,
            Margin=compact?new Thickness(0,0,104,0):listMode?new Thickness(0,0,14,9):new Thickness(17,0,0,11)};
        var date=NoteDay(n);DateTime start;
        bool late=!n.done&&!String.IsNullOrEmpty(n.date)&&(date<DateTime.Today||StartUtc(n.date,n.eventTime,out start)&&start<DateTime.UtcNow);
        string stamp=(date==DateTime.Today?"Σήμερα":date.ToString("dd MMM",Greek))+(String.IsNullOrEmpty(n.eventTime)?"":"   "+n.eventTime);
        string hue=late?"#FFAA96":date==DateTime.Today?"#86E0BF":"#ADBDC5";
        meta.Children.Add(new ContentControl{Content=Icon(n.remind?"bell":String.IsNullOrEmpty(n.eventTime)?"calendar":"clock",14),Foreground=Ink(hue),VerticalAlignment=VerticalAlignment.Center});
        var when=Txt(stamp,12,hue);when.Margin=new Thickness(6,0,0,0);meta.Children.Add(when);
        meta.ToolTip=date.ToString("D",Greek)+(late?" · Εκπρόθεσμη":"")+(n.remind?" · Υπενθύμιση "+LeadFor(row)+"′ πριν":"");
        body.Children.Add(meta);
        if(!compact&&!String.IsNullOrEmpty(n.bookId)){
            var tag=BookTag(n);tag.VerticalAlignment=VerticalAlignment.Top;tag.HorizontalAlignment=HorizontalAlignment.Left;
            tag.Margin=listMode?new Thickness(0,8,105,0):new Thickness(14,11,101,0);
            if(listMode){tag.HorizontalAlignment=HorizontalAlignment.Right;tag.MaxWidth=92;}
            body.Children.Add(tag);
        }
        var actionsBar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
            VerticalAlignment=compact?VerticalAlignment.Center:VerticalAlignment.Top,Margin=new Thickness(0,compact?0:listMode?3:7,8,0),Opacity=.76};
        var pin=Tool("pin",n.pin?"Ξεκαρφίτσωμα":"Καρφίτσωμα",async()=>await Toggle(row,true));
        pin.Foreground=n.pin?tint:Ink("#94A5B0");
        var edit=Tool("pen","Επεξεργασία",()=>Edit(row));
        var remove=Tool("trash","Διαγραφή",()=>{if(!busy&&!updating)Ask("Διαγραφή σημείωσης;","Θα διαγραφεί από όλες τις συσκευές.","Διαγραφή",async()=>await Save(row,null));});
        actionsBar.Children.Add(edit);actionsBar.Children.Add(pin);actionsBar.Children.Add(remove);layout.Children.Add(actionsBar);
        var check=Tool(n.done?"undo":"check",n.done?"Επαναφορά":"Ολοκλήρωση",()=>{});
        check.Width=check.Height=32;check.Foreground=n.done?Ink("#85E9C0"):tint;
        check.HorizontalAlignment=listMode?HorizontalAlignment.Left:HorizontalAlignment.Right;check.VerticalAlignment=listMode?VerticalAlignment.Center:VerticalAlignment.Bottom;
        check.Margin=listMode?new Thickness(8,0,0,0):new Thickness(0,0,10,6);
        check.Click+=async(s,e)=>{
            if(busy||updating)return;
            check.Content=Icon(n.done?"undo":"tick",18);check.Background=Ink("#274E44");Enter(check);
            if(Motion)await Task.Delay(165);
            if(rows.Contains(row)&&!Visible("Overlay")&&!Visible("Form"))await Toggle(row,false);
            check.Content=Icon(n.done?"undo":"check",16);check.Background=Brushes.Transparent;
        };
        layout.Children.Add(check);
        frame.MouseEnter+=(s,e)=>{
            frame.BorderBrush=new SolidColorBrush(Color.FromArgb(125,tint.Color.R,tint.Color.G,tint.Color.B));
            if(!Motion){actionsBar.Opacity=1;return;}
            shadow.Opacity=.20;shadow.BlurRadius=23;actionsBar.Opacity=1;
            shadow.BeginAnimation(DropShadowEffect.OpacityProperty,Ease(.075,.20,190));
            shadow.BeginAnimation(DropShadowEffect.BlurRadiusProperty,Ease(18,23,190));
            actionsBar.BeginAnimation(UIElement.OpacityProperty,Ease(.76,1,150));
            Lift(frame,-2);
        };
        frame.MouseLeave+=(s,e)=>{
            frame.BorderBrush=Ink("#35434A");
            shadow.Opacity=.075;shadow.BlurRadius=18;actionsBar.Opacity=.76;
            if(!Motion)return;
            shadow.BeginAnimation(DropShadowEffect.OpacityProperty,Ease(.20,.075,210));
            shadow.BeginAnimation(DropShadowEffect.BlurRadiusProperty,Ease(23,18,210));
            actionsBar.BeginAnimation(UIElement.OpacityProperty,Ease(1,.76,160));
            Lift(frame,0);
        };
        return frame;
    }
    void FullEditor(){
        var sheet=Get<Border>("Sheet");fullEditor=!fullEditor;
        sheet.Width=fullEditor?Double.NaN:736;sheet.MaxHeight=fullEditor?Double.PositiveInfinity:740;
        sheet.HorizontalAlignment=fullEditor?HorizontalAlignment.Stretch:HorizontalAlignment.Center;
        sheet.Margin=fullEditor?new Thickness(6,53,6,6):new Thickness(10,54,10,12);
        Btn("Full").Content=Icon(fullEditor?"restore":"max",16);Enter(sheet);
    }
    void Markup(TextBlock label,string raw){
        label.Inlines.Clear();AppendFormatted(label,raw);
    }
    void AppendFormatted(TextBlock label,string raw){
        int offset=0;
        foreach(Match m in Regex.Matches(raw,@"\*\*[^*\n]+\*\*|~~[^~\n]+~~|__[^_\n]+__|\*[^*\n]+\*|\[[^\]\n]+\]\(https?://[^)\s]+\)")){
            if(m.Index>offset)label.Inlines.Add(new Run(raw.Substring(offset,m.Index-offset)));
            string a=m.Value;int skip=a.StartsWith("**")?2:a.StartsWith("*")?1:2;
            if(a.StartsWith("[")){
                int split=a.IndexOf("](");
                string url=a.Substring(split+2,a.Length-split-3);
                var link=new Run(a.Substring(1,split-1)){Foreground=Ink("#8ADDC8"),TextDecorations=TextDecorations.Underline,ToolTip=url};
                Uri destination;
                if(label.Name=="Formatted"&&Uri.TryCreate(url,UriKind.Absolute,out destination)&&
                    (destination.Scheme=="http"||destination.Scheme=="https")&&!String.IsNullOrEmpty(destination.Host)){
                    link.Cursor=Cursors.Hand;
                    link.MouseLeftButtonUp+=(sender,args)=>Ask("Άνοιγμα συνδέσμου;",destination.AbsoluteUri,"Άνοιγμα",()=>{
                        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(destination.AbsoluteUri){UseShellExecute=true});}
                        catch(Exception){Alert("EditError","Δεν άνοιξε ο σύνδεσμος.");}
                    });
                }
                label.Inlines.Add(link);
            }else{
                var span=new Run(a.Substring(skip,a.Length-2*skip));
                if(a.StartsWith("**"))span.FontWeight=FontWeights.Bold;
                else if(a.StartsWith("*"))span.FontStyle=FontStyles.Italic;
                else span.TextDecorations=a.StartsWith("~~")?TextDecorations.Strikethrough:TextDecorations.Underline;
                label.Inlines.Add(span);
            }
            offset=m.Index+m.Length;
        }
        label.Inlines.Add(new Run(raw.Substring(offset)));
    }
    void PreviewBody(bool show){
        ((Button)Get<StackPanel>("Tools").Children[8]).Content=show?"Επεξεργασία":"Προεπισκόπηση";
        Show("Preview",show);Show("Body",!show);Show("BodyHint",!show&&Input("Body").Text=="");
        if(show)PreviewLines();
        else{Label("Formatted").Inlines.Clear();Input("Body").Focus();}
    }
    void PreviewLines(){
        string raw=Input("Body").Text;
        var label=Label("Formatted");label.Inlines.Clear();
        int last=0;
        foreach(Match m in Regex.Matches(raw,@"(?m)^\[[ xX]\] ")){
            if(m.Index>last)AppendFormatted(label,raw.Substring(last,m.Index-last));
            int position=m.Index;
            var check=new CheckBox{IsChecked=m.Value[1]!=' ',ToolTip="Αλλαγή κατάστασης"};
            check.Click+=(sender,args)=>{
                var box=Input("Body");
                box.Select(position+1,1);box.SelectedText=check.IsChecked==true?"x":" ";
            };
            label.Inlines.Add(new InlineUIContainer(check));last=position+m.Length;
        }
        AppendFormatted(label,raw.Substring(last));
    }
    void Format(int i){
        var box=Input("Body");PreviewBody(false);
        int start=box.SelectionStart;string value=box.SelectedText,insert;
        string[] tokens={"**","*","__","~~"};
        int cursor=start,length=0;
        if(i<4){string mark=tokens[i];insert=mark+value+mark;cursor+=mark.Length;length=value.Length;}
        else if(i==7){insert="["+(value==""?"Σύνδεσμος":value)+"](https://)";cursor+=insert.Length-9;length=8;}
        else{
            var lines=Lines(value).Split('\n');
            insert=String.Join("\r\n",lines.Select((x,k)=>(i==4?"• ":i==5?(k+1)+". ":"[ ] ")+x));cursor+=insert.Length;
        }
        if(box.Text.Length-value.Length+insert.Length>box.MaxLength){Alert("EditError","Δεν υπάρχει αρκετός χώρος για μορφοποίηση.");return;}
        box.SelectedText=insert;box.Select(cursor,length);box.Focus();
    }
    void Toolbar(){
        var tools=Get<StackPanel>("Tools");
        var captions=new[]{"B","I","U","S","• ≡","1.","☑","↗","Προεπισκόπηση"};
        var tips=new[]{"Έντονα","Πλάγια","Υπογράμμιση","Διαγραφή κειμένου με γραμμή","Κουκκίδες","Αρίθμηση","Λίστα ελέγχου","Σύνδεσμος","Προβολή μορφοποίησης"};
        for(int i=0;i<captions.Length;i++){
            int index=i;
            var b=Act(captions[i],()=>{if(index==8)PreviewBody(!Visible("Preview"));else Format(index);});
            b.ToolTip=tips[i];b.Height=29;b.FontSize=14;b.Background=Ink("#222E36");
            if(i==1)b.FontStyle=FontStyles.Italic;
            if(i==2||i==3)b.Content=new TextBlock{Text=captions[i],TextDecorations=i==2?TextDecorations.Underline:TextDecorations.Strikethrough};

            tools.Children.Add(b);
        }
    }
    sealed class Draft{
        public string subject,body,date,time,book,version;
        public int color,lead;
        public bool pin,done,alarm;
    }
    string DraftPath(Row r){
        using(var hash=SHA256.Create()){
            return Local("draft-"+BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(r==null?"new":"edit:"+r.key))).Replace("-",""));
        }
    }
    Draft recovered;
    void QueueDraft(){
        if(!Visible("Overlay")||!changed)return;
        if(recovered!=null){Label("DraftState").Text="Εκκρεμεί ανάκτηση";return;}
        draftTimer.Stop();draftTimer.Start();
    }
    void SaveDraft(){
        if(!Visible("Overlay")||!changed||token==""||recovered!=null)return;
        try{
            var data=new Draft{subject=Input("Subject").Text,body=Input("Body").Text,version=editing==null?null:editing.version,
                date=eventDate.HasValue?Iso(eventDate.Value):"",time=Input("EventTime").Text,book=Get<ComboBox>("Notebook").SelectedValue as string,
                pin=Get<CheckBox>("Pin").IsChecked==true,done=Get<CheckBox>("Done").IsChecked==true,alarm=Get<CheckBox>("Remind").IsChecked==true,
                lead=Get<ComboBox>("Lead").SelectedIndex,color=editColor};
            var path=DraftPath(editing);
            var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(data)),null,DataProtectionScope.CurrentUser);
            File.WriteAllBytes(path+".tmp",bytes);
            if(File.Exists(path))File.Replace(path+".tmp",path,null);else File.Move(path+".tmp",path);
            Label("DraftState").Text="Πρόχειρο στο PC  ✓";
        }catch(Exception){Label("DraftState").Text="Αποτυχία πρόχειρου";}
    }
    void LoadDraft(){
        recovered=null;Label("DraftState").Text="";Show("Recover",false);Show("Forget",false);
        if(token=="")return;
        try{
            string path=DraftPath(editing);if(!File.Exists(path))return;
            var bytes=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
            recovered=new JavaScriptSerializer().Deserialize<Draft>(Encoding.UTF8.GetString(bytes));
            Show("Recover",true);Show("Forget",true);Label("DraftState").Text=editing!=null&&editing.version!=recovered.version?"Άλλη έκδοση":"Πρόχειρο στο PC";
        }catch(Exception){Label("DraftState").Text="Μη αναγνώσιμο πρόχειρο";}
    }
    void Recover(){
        var d=recovered;if(d==null)return;
        if(changed||editing!=null&&editing.version!=d.version){
            Ask("Ανάκτηση πρόχειρου;","Το πρόχειρο θα αντικαταστήσει το κείμενο στον επεξεργαστή. Έλεγξε τις αλλαγές πριν αποθηκεύσεις.","Ανάκτηση",()=>ApplyDraft(d));return;
        }
        ApplyDraft(d);
    }
    void ApplyDraft(Draft d){
        recovered=null;Show("Recover",false);Show("Forget",false);PreviewBody(false);
        Input("Subject").Text=d.subject;Input("Body").Text=d.body;
        if(d.date!=""||OptionalDate())SetEventDate(d.date==""?(DateTime?)null:ParseDate(d.date));
        Input("EventTime").Text=d.time;
        if(d.book==""||d.book!=null&&books.ContainsKey(d.book))Get<ComboBox>("Notebook").SelectedValue=d.book;
        Get<CheckBox>("Done").IsChecked=d.done;Get<CheckBox>("Pin").IsChecked=d.pin;
        Get<CheckBox>("Remind").IsChecked=d.alarm;Get<ComboBox>("Lead").SelectedIndex=d.lead;
        editColor=d.color;Palette(true);changed=true;PreviewAlarm();QueueDraft();
    }
    void ClearDraft(){
        draftTimer.Stop();
        if(token==""||recovered!=null)return;
        try{File.Delete(DraftPath(editing));}catch(Exception){Notify("Δεν καθαρίστηκε το τοπικό πρόχειρο.");}
    }
    int SelectedLead(){return leads[Math.Max(0,Get<ComboBox>("Lead").SelectedIndex)];}
    readonly Dictionary<string,int> offsets=new Dictionary<string,int>();
    void LoadOffsets(){
        offsets.Clear();
        try{
            if(File.Exists(Local("lead")))foreach(string line in File.ReadAllLines(Local("lead"))){
                var parts=line.Split('|');int value;
                if(parts.Length==2&&Int32.TryParse(parts[1],out value)&&leads.Contains(value))offsets[parts[0]]=value;
            }
        }catch(Exception){Notify("Δεν φορτώθηκαν οι τοπικοί χρόνοι υπενθύμισης.");}
    }
    int LeadFor(Row row){int minutes;return row!=null&&offsets.TryGetValue(row.key,out minutes)?minutes:30;}
    void SetLead(Row row){
        if(!row.value.remind||SelectedLead()==30)offsets.Remove(row.key);else offsets[row.key]=SelectedLead();
        try{File.WriteAllLines(Local("lead"),offsets.Select(x=>x.Key+"|"+x.Value));}
        catch(Exception){Notify("Η επιλογή χρόνου ισχύει μόνο μέχρι να κλείσει το Planner.");}
    }
    void Dial(){
        var dial=Get<Canvas>("Dial");dial.Children.Clear();
        var hours=Get<ListBox>("ClockHour");var minutes=Get<ListBox>("ClockMinute");
        dial.Children.Add(new System.Windows.Shapes.Ellipse{Width=224,Height=224,Fill=Ink("#111A20"),Stroke=Ink("#34474D")});
        for(int i=0;i<24;i++){
            int h=i;double angle=i*Math.PI/6,r=i<12?92:58;
            var b=Act(i.ToString("00"),()=>hours.SelectedIndex=h);
            b.Width=b.Height=30;b.Margin=new Thickness(0);b.Padding=new Thickness(0);b.FontSize=12;
            b.Foreground=Ink(i==hours.SelectedIndex?"#FFFFFF":i<12?"#DCEAE9":"#9CB6BD");
            if(i==hours.SelectedIndex)b.Background=Ink("#187561");
            Canvas.SetLeft(b,97+Math.Sin(angle)*r);Canvas.SetTop(b,97-Math.Cos(angle)*r);dial.Children.Add(b);
        }
        double a=minutes.SelectedIndex*Math.PI/30;
        dial.Children.Add(new System.Windows.Shapes.Line{X1=112,Y1=112,X2=112+Math.Sin(a)*39,Y2=112-Math.Cos(a)*39,Stroke=Ink("#EBC790"),StrokeThickness=2,IsHitTestVisible=false});
        var center=new Border{Width=8,Height=8,Background=Ink("#EBC790"),CornerRadius=new CornerRadius(4)};
        Canvas.SetLeft(center,108);Canvas.SetTop(center,108);dial.Children.Add(center);
    }
    void CalendarTools(Panel page){
        var line=new DockPanel{Margin=new Thickness(0,10,0,6)};page.Children.Add(line);

        var views=new StackPanel{Orientation=Orientation.Horizontal};line.Children.Add(views);
        for(int i=0;i<3;i++){
            int index=i;
            var b=Act(new[]{"Μήνας","Εβδομάδα","Ημέρα"}[i],()=>{calendarMode=index;SelectDay(day);});
            if(i==calendarMode){b.Background=Ink("#254840");b.Foreground=Ink("#A2EDD7");}
            views.Children.Add(b);
        }
    }
    void AcceptDate(FrameworkElement cell,DateTime target){
        cell.AllowDrop=true;
        cell.Drop+=(s,e)=>{
            var r=dragged;
            if(r==null||r.source==null||!rows.Contains(r)||busy||updating||r.value.date==Iso(target))return;
            var n=r.value;DateTime at;
            if(!String.IsNullOrEmpty(n.eventTime)&&(!StartUtc(Iso(target),n.eventTime,out at)||n.remind&&!n.done&&at<=DateTime.UtcNow)){
                Notify("Διάλεξε έγκυρη μελλοντική ώρα για την υπενθύμιση.");return;
            }
            Ask("Μεταφορά συμβάντος;",Title(r)+"  →  "+target.ToString("D",Greek),"Μεταφορά",async()=>{
                if(rows.Contains(r))await Save(r,new Note{date=Iso(target),client=n.client,note=n.note,pin=n.pin,done=n.done,color=n.color,bookId=n.bookId,eventTime=n.eventTime,remind=n.remind});
            });
        };
    }
    void CalendarDay(Panel grid,DateTime d,HashSet<string> dates,HashSet<string> sweets,List<Row> items){
        var tile=new Grid{Margin=new Thickness(2),Height=calendarMode==1?150:76};
        var pick=Act("",()=>SelectDay(d));pick.Height=Double.NaN;pick.Padding=new Thickness(4);pick.Margin=new Thickness(0);
        pick.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        pick.Background=Ink(d==day?"#234740":"#1E2930");pick.BorderBrush=Ink(d==DateTime.Today?"#8FECCB":"#32404A");
        var stack=new StackPanel();pick.Content=stack;
        var date=Txt(d.Day.ToString(),14,d==DateTime.Today?"#91F3CC":"#E3EDF3");date.FontWeight=FontWeights.SemiBold;stack.Children.Add(date);
        if(ShowMeals()){
            var dots=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,4),IsHitTestVisible=false};
            string id=Iso(d);
            foreach(string hue in new[]{dates.Contains(id)?"#61D8B6":null,sweets.Contains(id)?"#FF86B5":null,Lookup("weight:"+id)!=null?"#80CFFF":null})
                if(hue!=null)dots.Children.Add(new Border{Width=5,Height=5,Margin=new Thickness(1),CornerRadius=new CornerRadius(3),Background=Ink(hue)});
            Panel.SetZIndex(dots,1);tile.Children.Add(dots);
        }
        int limit=calendarMode==1?5:2;
        foreach(var r in items.Take(limit)){
            var line=Txt(Title(r),11,r.value.done?"#8997A4":ColorsHex[r.value.color]);line.Margin=new Thickness(2,1,1,1);
            line.TextWrapping=TextWrapping.NoWrap;line.TextTrimming=TextTrimming.CharacterEllipsis;
            if(r.value.done)line.TextDecorations=TextDecorations.Strikethrough;
            if(r.source!=null)Draggable(line,r);
            line.ToolTip=Title(r)+"\n"+r.value.note;stack.Children.Add(line);
        }
        if(items.Count>limit)date.Text+=" +"+(items.Count-limit);
        pick.ToolTip=d.ToString("D",Greek)+"\n"+String.Join("\n",items.Take(6).Select(r=>r.value.eventTime+" "+Title(r)));
        tile.Children.Add(pick);
        var plus=Tool("plus","Νέο συμβάν · "+Iso(d),()=>{SelectDay(d);Edit(null);});
        plus.HorizontalAlignment=HorizontalAlignment.Right;plus.VerticalAlignment=VerticalAlignment.Top;plus.Width=plus.Height=21;
        tile.Children.Add(plus);AcceptDate(tile,d);grid.Children.Add(tile);
    }
    void Agenda(Panel page){
        var now=DateTime.UtcNow;
        var next=rows.Where(r=>FutureAlarm(r.value,now)&&Matches(Title(r)+" "+r.value.note)).OrderBy(r=>r.value.date).ThenBy(r=>r.value.eventTime).Take(4).ToList();
        if(next.Count==0)return;
        var box=Box(page);box.Children.Add(Txt("Επερχόμενες υπενθυμίσεις",16,"#9BE3CC"));
        foreach(var item in next){
            var r=item;var b=Act(NoteDay(r.value).ToString("dd MMM",Greek)+"   "+r.value.eventTime+"     "+Title(r),()=>SelectDay(NoteDay(r.value)));
            b.HorizontalContentAlignment=HorizontalAlignment.Left;b.ToolTip=r.value.note;box.Children.Add(b);
        }
    }
    string deskBackground,deskButtons;
    static bool ValidColor(string hex){return hex!=null&&Regex.IsMatch(hex,@"^#[a-fA-F0-9]{6}$");}
    static double Luminance(Color color){
        return .2126*color.ScR+.7152*color.ScG+.0722*color.ScB;
    }
    static Color ButtonColor(string hex){
        var color=Ink(hex).Color;
        // White text stays legible, including beneath the hover overlay.
        while(Luminance(Color.FromRgb((byte)(color.R*.9+25),(byte)(color.G*.9+25),(byte)(color.B*.9+25)))>.18)
            color=Color.FromRgb((byte)(color.R*.93),(byte)(color.G*.93),(byte)(color.B*.93));
        return color;
    }
    void ApplyPalette(string background,string buttons){
        deskBackground=background;deskButtons=buttons;
        var canvas=Get<Border>("CanvasTint");
        var old=canvas.Background as SolidColorBrush;
        var next=background==null?Colors.Transparent:Ink(background).Color;
        if(background!=null){
            while(Luminance(next)>.026)next=Color.FromRgb((byte)(next.R*.88),(byte)(next.G*.88),(byte)(next.B*.88));
            next.A=215;
        }
        var brush=new SolidColorBrush(next);canvas.Background=brush;
        if(Motion&&old!=null)brush.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(old.Color,next,TimeSpan.FromMilliseconds(240)){FillBehavior=FillBehavior.Stop});
        foreach(string key in new[]{"Create","Start","Save","SubmitRecord","ClockApply"}){
            var b=Btn(key);
            if(buttons==null){b.ClearValue(Control.BackgroundProperty);continue;}
            var previous=b.Background as SolidColorBrush;
            var fill=new SolidColorBrush(ButtonColor(buttons));b.Background=fill;
            if(Motion&&previous!=null)fill.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(previous.Color,fill.Color,TimeSpan.FromMilliseconds(220)){FillBehavior=FillBehavior.Stop});
        }
    }
    void SavePalette(string background,string buttons){
        try{
            if(token!=""){
                if(background==null)File.Delete(Local("theme"));
                else File.WriteAllLines(Local("theme"),new[]{background,buttons});
            }
            ApplyPalette(background,buttons);Render(false);
        }catch(Exception){Notify("Η παλέτα δεν αποθηκεύτηκε σε αυτό το PC.");}
    }
    void PaletteOptions(Panel page){
        page.Children.Add(Txt("Χρώματα σε αυτό το PC",16));
        page.Children.Add(Txt("Οι φωτεινές αποχρώσεις σκουραίνουν για ευανάγνωστο κείμενο.",12,"#BCCBD4"));
        var line=new WrapPanel{Margin=new Thickness(0,6,0,10)};page.Children.Add(line);
        foreach(bool canvas in new[]{true,false}){
            bool bg=canvas;
            string current=bg?deskBackground??"#13191F":deskButtons??"#157566";
            var b=Act((bg?"Φόντο  ":"Κουμπιά  ")+current,()=>{
                using(var picker=new System.Windows.Forms.ColorDialog{FullOpen=true,Color=System.Drawing.ColorTranslator.FromHtml(current)}){
                    if(picker.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
                    string value="#"+(picker.Color.ToArgb()&0xffffff).ToString("X6");
                    SavePalette(bg?value:deskBackground??"#13191F",bg?deskButtons??"#157566":value);
                }
            });
            b.Background=new SolidColorBrush(ButtonColor(current));b.Foreground=Brushes.White;
            line.Children.Add(b);
        }
        var pref=Lookup("pref:palette");
        if(ValidColor(S(pref,"background"))&&ValidColor(S(pref,"buttons")))
            line.Children.Add(Act("Από το κινητό",()=>SavePalette(S(pref,"background"),S(pref,"buttons"))));
        line.Children.Add(Act("Προεπιλογή",()=>SavePalette(null,null)));
    }
}
