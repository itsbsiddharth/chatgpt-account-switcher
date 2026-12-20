using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using F=System.Windows.Forms;
using Microsoft.Win32;

namespace AccountDesk {
// These rows are realized by WPF only while they are within the scroll viewport.
public sealed class AccountRowHost : ContentControl {
    public static readonly DependencyProperty RowProperty=DependencyProperty.Register("Row",typeof(Func<FrameworkElement>),
        typeof(AccountRowHost),new PropertyMetadata(null,(d,e)=>{
            var make=e.NewValue as Func<FrameworkElement>;
            ((AccountRowHost)d).Content=make==null?null:make();
        }));
    public Func<FrameworkElement> Row{get{return (Func<FrameworkElement>)GetValue(RowProperty);}set{SetValue(RowProperty,value);}}
}
partial class Desk : Window {
    const string Product="ChatGPT Account Switcher";
    const string BackgroundColor="#181817", Surface="#21211F", BorderColor="#363632", TextColor="#F4F3EF",
        Quiet="#B4B3AB", Accent="#DDD9CD", AccentInk="#24231F", Track="#41413B", Active="#2A2B26",
        Warning="#E5BC7C", Confirmed="#AEC7A7";
    static readonly Dictionary<string,SolidColorBrush> BrushesByColor=new Dictionary<string,SolidColorBrush>();
    readonly TextBlock status=Text("Starting…",12,Quiet);
    readonly Button stop, settings, add, reconnect, startAll;
    readonly TextBlock shortcut=Text("",12,Quiet);
    readonly ListBox dashboardList;
    ListBox popupList;
    int fittedCount=-1;
    readonly FrameworkElement footer;
    readonly ObservableCollection<Func<FrameworkElement>> rows=new ObservableCollection<Func<FrameworkElement>>();
    readonly DispatcherTimer clock=new DispatcherTimer();
    readonly List<WeakReference> timers=new List<WeakReference>(), quickTimers=new List<WeakReference>();
    Account[] cards={new Account{Slot=0}};
    readonly ObservableCollection<Func<FrameworkElement>> quickRows=new ObservableCollection<Func<FrameworkElement>>();
    Window quick;
    F.NotifyIcon tray;
    bool registered;
    int quickRendered=-1;
    const int HotkeyId=8745;
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window,int id);

    static SolidColorBrush Color(string value) {
        SolidColorBrush brush;
        if(!BrushesByColor.TryGetValue(value,out brush)){
            brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));brush.Freeze();
            BrushesByColor.Add(value,brush);
        }
        return brush;
    }
    static TextBlock Text(string value,double size=14,string color=TextColor,bool strong=false){
        return new TextBlock{Text=value,FontSize=size,Foreground=Color(color),VerticalAlignment=VerticalAlignment.Center,
            FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    static TextBlock Para(string value,double size=13,string color=Quiet){
        var t=Text(value,size,color);t.TextTrimming=TextTrimming.None;t.TextWrapping=TextWrapping.Wrap;t.LineHeight=size*1.5;return t;
    }
    static Border Space(double h){return new Border{Height=h};}
    static Border Gutter(double w){return new Border{Width=w};}
    static StackPanel Stack(params UIElement[] items){
        var p=new StackPanel();foreach(var item in items)p.Children.Add(item);return p;
    }
    static StackPanel Row(params UIElement[] items){
        var p=Stack(items);p.Orientation=Orientation.Horizontal;p.VerticalAlignment=VerticalAlignment.Center;return p;
    }
    static Grid Pair(UIElement left,UIElement right){
        var g=new Grid();g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        g.Children.Add(left);Grid.SetColumn(right,1);g.Children.Add(right);return g;
    }
    static Border Line(){return new Border{Height=1,Background=Color(BorderColor)};}
    static Border Frame(UIElement child,string fill=Surface,double padding=0){
        return new Border{Child=child,Background=Color(fill),CornerRadius=new CornerRadius(9),Padding=new Thickness(padding),
            BorderThickness=new Thickness(1),BorderBrush=Color(BorderColor)};
    }
    static ControlTemplate buttonTemplate;
    Button Button(string label,Action action,bool primary=false,bool silent=false){
        if(buttonTemplate==null)buttonTemplate=(ControlTemplate)XamlReader.Parse(
          "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>"+
          "<Border x:Name='shell' BorderBrush='Transparent' BorderThickness='1' Background='{TemplateBinding Background}' CornerRadius='6' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>"+
          "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='shell' Property='BorderBrush' Value='#6B7484'/></Trigger>"+
          "<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='shell' Property='BorderBrush' Value='#B5CEFC'/></Trigger>"+
          "<Trigger Property='IsPressed' Value='True'><Setter TargetName='shell' Property='Opacity' Value='.75'/></Trigger>"+
          "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='shell' Property='Opacity' Value='.38'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        var b=new Button{Content=label,Template=buttonTemplate,FontSize=13,FontWeight=FontWeights.SemiBold,
          Foreground=Color(primary?AccentInk:silent?Quiet:TextColor),Background=primary?Color(Accent):silent?Brushes.Transparent:Color("#30302B"),
          Padding=new Thickness(12,7,12,7),MinHeight=32,VerticalAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand};
        b.Click+=delegate{try{action();}catch(Exception e){Status(Data.Note(e),true);}};return b;
    }
    static TextBox Input(string value,int max,int width){
        return new TextBox{Text=value,MaxLength=max,Width=width,FontSize=14,Foreground=Color(TextColor),
          Background=Color(Surface),CaretBrush=Color(TextColor),BorderBrush=Color(BorderColor),Padding=new Thickness(8,7,8,7),
          HorizontalAlignment=HorizontalAlignment.Left};
    }
    static void DarkTitle(Window w){
        w.SourceInitialized+=delegate{try{
            var h=new WindowInteropHelper(w).Handle;int enabled=1;
            if(DwmSetWindowAttribute(h,20,ref enabled,4)!=0)DwmSetWindowAttribute(h,19,ref enabled,4);
        }catch{}};
    }
    public Desk(bool testing=false){
        Title=Product;Width=860;MinWidth=740;Height=452;MinHeight=246;
        MaxHeight=Math.Max(400,SystemParameters.WorkArea.Height-22);
        Background=Color(BackgroundColor);Foreground=Color(TextColor);FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");
        UseLayoutRounding=true;SnapsToDevicePixels=true;WindowStartupLocation=WindowStartupLocation.CenterScreen;
        DarkTitle(this);
        var content=new DockPanel{Margin=new Thickness(24,18,24,10)};
        settings=Button("\uE713",Preferences,false,true);
        settings.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        settings.FontSize=17;settings.FontWeight=FontWeights.Normal;settings.ToolTip="Settings";
        AutomationProperties.SetName(settings,"Settings");
        stop=Button("Cancel",CancelSwitch);stop.Visibility=Visibility.Collapsed;
        var header=Pair(Text("Switch accounts",21,TextColor,true),Row(shortcut,Gutter(9),settings));
        var top=Stack(header,Space(10),ColumnHeader(false),Line());
        DockPanel.SetDock(top,Dock.Top);content.Children.Add(top);
        footer=Stack(Line(),Space(6),Pair(status,stop));DockPanel.SetDock(footer,Dock.Bottom);content.Children.Add(footer);
        add=Button("+   Add account",()=>Connect(new Account{Slot=Paths.Next()}),false,true);
        add.HorizontalAlignment=HorizontalAlignment.Left;
        reconnect=Button("",()=>PendingAccounts(this),false,true);
        reconnect.Visibility=Visibility.Collapsed;
        startAll=Button("Start all sessions",()=>StartSessions(cards),true);
        ToolTipService.SetShowOnDisabled(startAll,true);
        var bottom=Stack(Space(6),Pair(Row(add,reconnect),startAll));
        DockPanel.SetDock(bottom,Dock.Bottom);content.Children.Add(bottom);
        dashboardList=VirtualList(rows);content.Children.Add(dashboardList);
        BindNavigation(this,dashboardList);
        Content=new Border{Child=content,Background=Color(BackgroundColor)};
        if(!testing)Loaded+=delegate{Boot();};
    }

    void BindNavigation(Window owner,ListBox list){
        string prefix="";long last=0;
        owner.PreviewTextInput+=(sender,e)=>{
            if(e.Text.Length==0||Char.IsControl(e.Text[0])||list.Items.Count==0)return;
            long now=DateTime.UtcNow.Ticks;
            prefix=(now-last<TimeSpan.TicksPerSecond?prefix:"")+e.Text;last=now;
            var sorted=SortedSlots();
            var bySlot=cards.ToDictionary(a=>a.Slot);
            int i=Array.FindIndex(sorted,slot=>NameFor(bySlot[slot]).StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
            if(i>=0&&i<list.Items.Count)list.ScrollIntoView(list.Items[i]);
            e.Handled=true;
        };
        owner.PreviewKeyDown+=(sender,e)=>{
            if(list.Items.Count==0)return;
            if(e.Key==Key.Home||e.Key==Key.End){
                list.ScrollIntoView(list.Items[e.Key==Key.Home?0:list.Items.Count-1]);e.Handled=true;
            }else if(e.Key==Key.PageDown||e.Key==Key.PageUp){
                var viewer=FindViewer(list);
                if(viewer!=null){if(e.Key==Key.PageDown)viewer.PageDown();else viewer.PageUp();e.Handled=true;}
            }
        };
    }
    static ScrollViewer FindViewer(DependencyObject root){
        if(root is ScrollViewer)return (ScrollViewer)root;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
            var child=FindViewer(VisualTreeHelper.GetChild(root,i));if(child!=null)return child;
        }
        return null;
    }
    static Grid Columns(UIElement identity,UIElement session,UIElement week,UIElement action,bool compact){
        var grid=new Grid{Margin=new Thickness(11,0,11,0)};
        foreach(var width in new[]{new GridLength(1.55,GridUnitType.Star),new GridLength(1,GridUnitType.Star),new GridLength(1,GridUnitType.Star),
            new GridLength(compact?70:177)})grid.ColumnDefinitions.Add(new ColumnDefinition{Width=width});
        int col=0;
        foreach(var cell in new[]{identity,session,week,action}){
            var wrap=new Border{Child=cell,Padding=new Thickness(0,0,col==0?9:col<3?12:0,0),VerticalAlignment=VerticalAlignment.Center};
            Grid.SetColumn(wrap,col++);grid.Children.Add(wrap);
        }
        return grid;
    }
    static ListBox VirtualList(ObservableCollection<Func<FrameworkElement>> collection){
        var row=new FrameworkElementFactory(typeof(AccountRowHost));
        row.SetBinding(AccountRowHost.RowProperty,new Binding());
        var style=new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(ListBoxItem.BorderThicknessProperty,new Thickness(0)));
        style.Setters.Add(new Setter(ListBoxItem.PaddingProperty,new Thickness(0)));
        style.Setters.Add(new Setter(ListBoxItem.FocusableProperty,false));
        style.Setters.Add(new Setter(ListBoxItem.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
        style.Setters.Add(new Setter(ListBoxItem.TemplateProperty,new ControlTemplate(typeof(ListBoxItem)){VisualTree=presenter}));
        var list=new ListBox{ItemsSource=collection,ItemTemplate=new DataTemplate{VisualTree=row},ItemContainerStyle=style,
            BorderThickness=new Thickness(0),Padding=new Thickness(0),Background=Brushes.Transparent};
        list.SetValue(ScrollViewer.CanContentScrollProperty,true);
        list.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty,ScrollBarVisibility.Hidden);
        list.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty,ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(list,true);
        VirtualizingPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
        return list;
    }
    static FrameworkElement ColumnHeader(bool compact){
        var g=Columns(Text("Account",12,Quiet),Text("5 hours",12,Quiet),Text("Weekly",12,Quiet),Text(""),compact);
        g.Height=29;return g;
    }
    static string ShortAccountName(Account a, IEnumerable<Account> list,bool full,string alias){
        if(!String.IsNullOrWhiteSpace(alias))return alias;
        if(String.IsNullOrEmpty(a.Name))return a.Slot==0?"ChatGPT":("Account "+a.Slot);
        int split=a.Name.IndexOf('@');
        if(full||split<1)return a.Name;
        string local=a.Name.Substring(0,split);
        return list.Any(x=>x.Key!=a.Key &&
          (x.Name.StartsWith(local+"@",StringComparison.OrdinalIgnoreCase)||String.Equals(x.Name,local,StringComparison.OrdinalIgnoreCase)))?a.Name:local;
    }
    string NameFor(Account a){string alias;board.Labels.TryGetValue(a.Key,out alias);return ShortAccountName(a,cards,board.FullEmail,alias);}
    internal static string StateFor(Account a,ProviderState s,long now,string pending){
        if(a.Slot==0&&pending!="")return a.Key==pending?"Checking sign-in…":"Sign-in changed";
        if(Client.LoginRequired(s.Issue))return "Sign-in needed";
        if(Client.ClientIssue(s.Issue))return "Client issue";
        if(s.Issue!="")return a.Loaded?"Last known":"Check failed";
        if(!a.Loaded)return a.Known?"Checking usage…":"Connecting…";
        if(!Board.Fresh(s,now))return "Last known";
        if(!a.IdentityReady)return "Client issue";
        if(a.Slot==0)return "Active";
        return "";
    }
    static string ResetIn(long? reset,long now){
        if(!reset.HasValue)return "—";
        long mins=(reset.Value-now+59)/60;
        if(reset.Value<=now)return "Reset due";
        if(mins>=1440)return (mins/1440)+"d "+(mins/60%24)+"h";
        if(mins>=60)return (mins/60)+"h "+(mins%60)+"m";
        if(reset.Value-now<60)return (reset.Value-now)+"s";
        return mins+"m";
    }
    FrameworkElement MeterCell(Meter meter,bool fresh,bool compact){
        int? pct=meter.Remaining;
        string ink=!fresh?Quiet:pct<=15?Warning:TextColor;
        var value=Text(pct.HasValue?pct+"%":"—",compact?13:16,ink,true);
        System.Windows.Documents.Typography.SetNumeralAlignment(value,FontNumeralAlignment.Tabular);
        var count=Text("",11,Quiet);
        var line=new Grid{Height=3,Margin=new Thickness(0,4,0,4)};
        line.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(pct??0,GridUnitType.Star)});
        line.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(100-(pct??0),GridUnitType.Star)});
        var track=new Border{CornerRadius=new CornerRadius(1.5),Background=Color(Track)};
        Grid.SetColumnSpan(track,2);line.Children.Add(track);
        if(pct>0)line.Children.Add(new Border{CornerRadius=new CornerRadius(1.5),Background=Color(!fresh?Quiet:pct<=15?Warning:Accent)});
        var cell=board.LocalTimes
            ?Stack(Pair(value,count),line,Text(meter.Reset.HasValue
                ?Data.Local(meter.Reset.Value).ToString("d MMM \u00b7 "+System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern)
                :"No reset time",11,Quiet))
            :Stack(value,line,count);
        if(meter.Reset.HasValue)cell.ToolTip="Resets "+DateTimeOffset.FromUnixTimeSeconds(meter.Reset.Value).ToLocalTime().ToString("ddd, d MMM · h:mm:ss tt");
        count.Tag=meter;
        (compact?quickTimers:timers).Add(new WeakReference(count));
        count.Text=ResetIn(meter.Reset,Data.Now);
        return cell;
    }
    static void TickMeters(List<WeakReference> refs,long now){
        for(int i=refs.Count-1;i>=0;i--){
            var count=refs[i].Target as TextBlock;
            if(count==null){refs.RemoveAt(i);continue;}
            string label=ResetIn(((Meter)count.Tag).Reset,now);
            if(label!=count.Text)count.Text=label;
        }
    }
    FrameworkElement AccountRow(Account a,bool compact) {
        var s=board.For(a);
        bool fresh=Board.Fresh(s,Data.Now);
        string state=StateFor(a,s,Data.Now,board.Pending);
        bool active=state=="Active";
        string name=NameFor(a);
        string plan=String.IsNullOrEmpty(a.Plan)?"":Char.ToUpperInvariant(a.Plan[0])+a.Plan.Substring(1);
        string label=String.Join("  ·  ",new[]{plan,state,compact?"":Board.TurnEvidence(s,Data.Now),board.ShowResets&&a.Passes!="\u2014"?a.Passes+(a.Passes=="1"?" reset":" resets"):""}.Where(x=>x!=""));
        var display=Text(name,compact?13:15,TextColor,true);
        display.ToolTip=a.Name;
        var info=Text(label,11,active?Confirmed:state=="Client issue"||state=="Sign-in needed"?Warning:Quiet);
        info.ToolTip=String.IsNullOrEmpty(s.Issue)?label:s.Issue;
        UIElement caption=info;
        if(active)caption=Row(new System.Windows.Shapes.Ellipse{Width=5,Height=5,Fill=Color(Confirmed),VerticalAlignment=VerticalAlignment.Center},Gutter(5),info);
        var nameRow=Stack(display,Space(3),caption);
        if(!compact && a.Known){
            var hit=new Button{Content=nameRow,Background=Brushes.Transparent,BorderThickness=new Thickness(0),
                Padding=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch,Cursor=Cursors.Hand};
            AutomationProperties.SetName(hit,"Details for "+name);
            hit.ToolTip=a.Name+" · account details";hit.Click+=delegate{Details(a);};
            nameRow=Stack(hit);
        }
        Button action;
        if(a.Slot==0)action=Button("Open",Data.LaunchDesk);
        else if(Client.LoginRequired(s.Issue)){
            action=Button("Sign in",()=>Connect(a));action.IsEnabled=!working&&queued==null;
        }
        else{action=Button("Switch",()=>Switch(a));action.IsEnabled=CanSwitch(a);action.ToolTip="Restarts ChatGPT using this account";}
        if(!action.IsEnabled&&s.Issue!=""){
            action.ToolTip=s.Issue;ToolTipService.SetShowOnDisabled(action,true);
        }
        if(compact)action.FontSize=12;
        UIElement actions=action;
        if(!compact){
            bool eligible=CanStart(a);
            var start=Button("Start session",()=>StartSessions(new[]{a}),false,!eligible);
            start.Margin=new Thickness(0,0,5,0);
            start.FontSize=12;start.Padding=new Thickness(7,6,7,6);
            action.Width=70;
            start.IsEnabled=eligible;
            start.ToolTip=start.IsEnabled?"Uses one minimal request to start a five-hour window.":SessionStartStatus(a);
            ToolTipService.SetShowOnDisabled(start,true);
            actions=Pair(start,action);
        }
        var body=Columns(nameRow,MeterCell(a.Short,fresh,compact),MeterCell(a.Week,fresh,compact),actions,compact);
        body.MinHeight=RowHeight(compact)-1;
        return Stack(new Border{Child=body,Background=Color(active?Active:BackgroundColor),CornerRadius=new CornerRadius(6)},Line());
    }
    int[] SortedSlots(){return cards.OrderBy(a=>a.Slot==0?0:1).ThenBy(a=>board.Rank(a)).ThenBy(a=>a.Slot).Select(a=>a.Slot).ToArray();}
    void UpdateRows(ObservableCollection<Func<FrameworkElement>> target,bool compact){
        var bySlot=cards.ToDictionary(a=>a.Slot);
        int index=0;
        foreach(int slot in SortedSlots()){
            Account account=bySlot[slot];
            Func<FrameworkElement> render=()=>AccountRow(account,compact);
            if(index<target.Count)target[index]=render;else target.Add(render);
            index++;
        }
        while(target.Count>index)target.RemoveAt(target.Count-1);
    }
    double RowHeight(bool compact){return compact?(cards.Length>8?50:56):(cards.Length>7?56:64);}
    void Draw(){
        shortcut.Text="Quick view    Ctrl + Alt + "+board.Shortcut;
        reconnect.Visibility=board.ToConnect.Count>0?Visibility.Visible:Visibility.Collapsed;
        reconnect.Content="Finish sign-in ("+board.ToConnect.Count+")";
        reconnect.IsEnabled=!working&&queued==null;
        add.IsEnabled=!working&&queued==null;
        int ready=cards.Where(CanStart).Select(a=>a.Key).Distinct().Count();
        startAll.IsEnabled=ready>0;
        startAll.Content=ready>0?"Start all sessions ("+ready+")":"Start all sessions";
        startAll.ToolTip=ready>0?"One short Codex request per eligible account. Uses regular allowance.":
            "No eligible accounts right now. Hover over Start session for details.";
        FitAccounts();
        renderSerial++;timers.Clear();
        UpdateRows(rows,false);
        settings.IsEnabled=!working;
        if(quick!=null&&quick.IsVisible)FillQuick();
    }
    void FitAccounts(){
        if(fittedCount!=cards.Length){
            fittedCount=cards.Length;
            Height=Math.Min(MaxHeight,194+RowHeight(false)*Math.Max(1,cards.Length)+(footer.Visibility==Visibility.Visible?40:0));
            var work=SystemParameters.WorkArea;
            if(WindowState==WindowState.Normal&&!Double.IsNaN(Top)&&Top>=work.Top&&Top<work.Bottom)
                Top=Math.Max(work.Top,Math.Min(Top,work.Bottom-Height-6));
        }
    }
    void FillQuick(){
        if(quickRendered==renderSerial)return;
        quickRendered=renderSerial;quickTimers.Clear();UpdateRows(quickRows,true);
        if(quick!=null){
            var area=SystemParameters.WorkArea;
            quick.Height=Math.Min(area.Height-24,88+Math.Max(1,cards.Length)*RowHeight(true));
            quick.Width=Math.Min(area.Width-24,board.LocalTimes||board.FullEmail?622:548);
            quick.Left=area.Right-quick.Width-12;quick.Top=area.Bottom-quick.Height-12;
        }
    }
    bool CanStart(Account a){
        return !working&&queued==null&&board.Pending==""&&Board.Fresh(board.For(a),Data.Now)
            && Data.Now-board.For(a).SessionStartAttempt>=120 && Service.CanStartSession(a,Data.Now);
    }
    string SessionStartStatus(Account a){
        if(working||queued!=null)return "Another operation is running.";
        if(board.Pending!="")return "Waiting for the desktop account check.";
        var state=board.For(a);
        if(state.Issue!="")return state.Issue;
        if(!Board.Fresh(state,Data.Now))return "Waiting for a fresh usage reading.";
        if(!a.IdentityReady)return Client.Unsupported;
        if(Data.Now-board.For(a).SessionStartAttempt<120)return "A session request was recently attempted. Wait for the meter to refresh.";
        if(a.Allowed==null||a.Week.Remaining==null)return "Waiting for confirmed ordinary allowance.";
        if(a.Allowed==false||a.Week.Remaining<=0)return "No ordinary weekly allowance available.";
        return "The five-hour window is already running or unavailable.";
    }
    void StartSessions(IEnumerable<Account> selected){
        var candidates=selected.Where(CanStart).GroupBy(a=>a.Key).Select(g=>g.First()).ToArray();
        if(candidates.Length==0){Status("No ready five-hour windows. Refresh or wait for reset.");return;}
        int started=0,skipped=selected.Count()-candidates.Length,failed=0;
        var failures=new List<string>();
        Work("Starting "+candidates.Length+" session(s)…",ct=>{
            foreach(var account in candidates){
                ct.ThrowIfCancellationRequested();
                Progress("Starting "+account.Name+"…");
                try{
                    Dispatcher.Invoke(new Action(()=>{board.State(Board.Key(account.Slot)).SessionStartAttempt=Data.Now;Save();}));
                    if(svc.StartSession(account,ct)){
                        started++;
                        Dispatcher.Invoke(new Action(()=>{board.For(account).TurnCompleted=Data.Now;}));
                    }else skipped++;
                }catch(OperationCanceledException){throw;}
                catch(Exception e){failed++;failures.Add(account.Name+": "+Data.Note(e));}
                finally{Dispatcher.Invoke(new Action(()=>{board.State(Board.Key(account.Slot)).Next=0;}));}
            }
        },"",true,()=>started+" turns completed, "+skipped+" skipped, "+failed+" failed."
            +(failures.Count==0?"":" "+String.Join(" | ",failures)));
    }
    bool CanSwitch(Account a){
        if(working||queued!=null||a.Slot<=0||!a.Known||!a.Present||cards.Length==0||!cards[0].Known||!cards[0].Present)return false;
        return a.Key!=cards[0].Key&&CanRecheck(a)&&CanRecheck(cards[0]);
    }
    bool CanRecheck(Account account){
        var state=board.For(account);
        return !Client.LoginRequired(state.Issue)&&(!state.Verified||account.IdentityReady);
    }
    void Status(string value,bool alert=false){
        status.Text=value;status.ToolTip=value;status.Foreground=Color(alert?Warning:Quiet);
        var visibility=value==""&&stop.Visibility!=Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
        if(footer.Visibility!=visibility){
            footer.Visibility=visibility;
            fittedCount=-1;FitAccounts();
        }
    }
    void Notify(string title,string body){
        if(tray!=null){tray.BalloonTipTitle=title;tray.BalloonTipText=body;tray.ShowBalloonTip(3500);}
    }
    static Window Dialog(Window owner,string title,UIElement content,int width=420){
        var panel=new Border{Child=content,Padding=new Thickness(20)};
        var w=new Window{Owner=owner,Title=title,Content=panel,Background=Color(BackgroundColor),Foreground=Color(TextColor),
            FontFamily=new FontFamily("Segoe UI"),Width=width,SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize};
        DarkTitle(w);return w;
    }
    void Connect(Account a){
        if(working||queued!=null)return;
        Dashboard();
        bool exists=a.Present;
        int slot=exists?a.Slot:Paths.Next();
        Work(exists?"Waiting for sign-in…":"Adding an account…",ct=>svc.Connect(slot,exists,ct,Progress),
            exists?"Account connected":"Account added");
    }
    void Details(Account a){
        var state=board.For(a);
        string last=a.Checked>0?Data.Date(a.Checked):"—";
        var alias=Input(board.Labels.ContainsKey(a.Key)?board.Labels[a.Key]:"",60,214);
        var order=Input(board.Order.ContainsKey(a.Key)&&board.Rank(a)!=9999?board.Rank(a).ToString():"",6,77);
        order.ToolTip="Leave blank for automatic order.";
        var stack=Stack(Text(a.Name,15,TextColor,true),Space(9),
            Para("5-hour reset     "+Data.Date(a.Short.Reset)+"\nWeekly reset     "+Data.Date(a.Week.Reset)+
            "\nAvailable resets     "+a.Passes+"\nCredits     "+a.Credit+"\nLast usage check     "+last,13),
            Space(10));
        if(!String.IsNullOrEmpty(a.PassDetails))stack.Children.Add(Para(a.PassDetails));
        if(!String.IsNullOrEmpty(a.Other))stack.Children.Add(Para(a.Other));
        if(!String.IsNullOrEmpty(state.Stats))stack.Children.Add(Para(state.Stats));
        if(state.Issue!="")stack.Children.Add(Para(state.Issue,12,Warning));
        else if(!String.IsNullOrEmpty(a.Problem))stack.Children.Add(Para(a.Problem,12,Warning));
        stack.Children.Add(Space(10));stack.Children.Add(Pair(Stack(Text("Display name",12,Quiet),Space(4),alias),
            Stack(Text("Order",12,Quiet),Space(4),order)));stack.Children.Add(Space(14));
        var dialog=Dialog(this,"Account details",stack,440);
        var actions=Row();
        if(a.Slot>0&&Client.LoginRequired(state.Issue)){
            actions.Children.Add(Button("Sign in",()=>{dialog.Close();Connect(a);},false,true));
        }
        stack.Children.Add(Pair(actions,Button("Done",()=>{
            int rank;
            if(String.IsNullOrWhiteSpace(order.Text))board.Order.Remove(a.Key);
            else if(Int32.TryParse(order.Text,out rank)&&rank>=0)board.Order[a.Key]=rank;
            else{order.Focus();return;}
            board.Labels[a.Key]=alias.Text.Trim();Save();Render();dialog.Close();
        },true)));
        dialog.ShowDialog();
    }
    static CheckBox Check(string value,bool on){
        return new CheckBox{Content=value,IsChecked=on,Foreground=Color(TextColor),Margin=new Thickness(0,0,0,8),FontSize=13};
    }
    void Preferences(){
        if(working||queued!=null)return;
        var hot=Input(board.Shortcut,1,56);var startup=Check("Start when I sign in to Windows",Registry.GetValue(@"HKEY_CURRENT_USER\"+RunKey,"Account Desk",null)!=null);
        var full=Check("Show full email addresses",board.FullEmail);
        var local=Check("Show local reset times alongside countdowns",board.LocalTimes);
        var resets=Check("Show available resets under account names",board.ShowResets);
        var alerts=Check("Notify when five-hour usage resets",board.ResetAlerts);
        var notice=Check("Notify when an allowance falls to "+board.Threshold+"%",board.Notifications);
        var error=Para("",12,Warning);
        var panel=Stack(startup,full,local,resets,notice,alerts,Space(6),Row(Text("Quick view shortcut   Ctrl + Alt +",13,Quiet),Gutter(8),hot),
            Space(11),Line(),Space(10),Text("Move accounts to another PC",13,TextColor,true),
            Para("Exports emails, names and order. Sign in on the new PC.",12),Space(6),
            Row(Button("Import accounts",()=>TransferAccounts(false,error)),Gutter(8),Button("Export accounts",()=>TransferAccounts(true,error))),
            Space(11),error,Space(9));
        var w=Dialog(this,"Settings",panel);
        panel.Children.Add(Pair(Button("Cancel",()=>w.Close(),false,true),Button("Save",()=>{
            string key=hot.Text.Trim().ToUpperInvariant();
            if(key!=board.Shortcut&&!SetHotkey(key)){SetHotkey(board.Shortcut);error.Text="That shortcut is unavailable. Choose a letter or number.";return;}
            using(var reg=Registry.CurrentUser.CreateSubKey(RunKey)){
                if(startup.IsChecked==true)reg.SetValue("Account Desk","\""+Process.GetCurrentProcess().MainModule.FileName+"\" --tray");
                else reg.DeleteValue("Account Desk",false);
            }
            board.ResetAlerts=alerts.IsChecked==true;
            board.LocalTimes=local.IsChecked==true;board.ShowResets=resets.IsChecked==true;
            board.Shortcut=key;board.FullEmail=full.IsChecked==true;board.Notifications=notice.IsChecked==true;
            Save();Render();w.Close();
        },true)));
        w.ShowDialog();
    }

    bool SetHotkey(string key){
        if(key.Length!=1||!System.Text.RegularExpressions.Regex.IsMatch(key,@"^[A-Z0-9]$"))return false;
        IntPtr handle=new WindowInteropHelper(this).Handle;
        if(registered)UnregisterHotKey(handle,HotkeyId);
        registered=RegisterHotKey(handle,HotkeyId,0x4003,key[0]);return registered;
    }
    IntPtr OnHotkey(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
        if(msg==0x312 && w.ToInt32()==HotkeyId){handled=true;Dispatcher.BeginInvoke(new Action(Toggle));}
        return IntPtr.Zero;
    }
    void SetupTray(){
        var handle=new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(handle).AddHook(OnHotkey);SetHotkey(board.Shortcut);
        tray=new F.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName),
            Text=Product,Visible=true};
        var menu=new F.ContextMenuStrip();
        menu.Items.Add("Quick view",null,delegate{Toggle();});
        menu.Items.Add("Dashboard",null,delegate{Dashboard();});
        menu.Items.Add("Quit",null,delegate{QuitIfIdle();});
        tray.ContextMenuStrip=menu;
        tray.MouseClick+=delegate(object sender,F.MouseEventArgs e){if(e.Button==F.MouseButtons.Left)Toggle();};
        Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(!stopping){e.Cancel=true;Hide();}};
        Closed+=delegate{if(registered)UnregisterHotKey(handle,HotkeyId);tray.Dispose();};
    }
    void Dashboard(){
        if(quick!=null)quick.Hide();Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();
    }
    void Toggle(){
        if(working||queued!=null){Dashboard();return;}
        if(quick==null)BuildQuick();
        if(quick.IsVisible){quick.Hide();return;}
        Render();FillQuick();
        quick.Show();quick.Activate();OnFocus();
    }
    void BuildQuick(){
        if(quick!=null)return;
        quick=new Window{Title=Product+" · Quick view",Width=537,Height=275,WindowStyle=WindowStyle.None,
            ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,Topmost=true,Background=Color(BackgroundColor),FontFamily=FontFamily,UseLayoutRounding=true};
        var dock=new DockPanel{Margin=new Thickness(11,9,11,8)};
        var head=Stack(Pair(Text("Switch accounts",16,TextColor,true),Row(Button("Dashboard",Dashboard,false,true),Button("×",()=>quick.Hide(),false,true))),
            ColumnHeader(true),Line());
        DockPanel.SetDock(head,Dock.Top);dock.Children.Add(head);
        popupList=VirtualList(quickRows);dock.Children.Add(popupList);BindNavigation(quick,popupList);
        quick.Content=Frame(dock,BackgroundColor);quick.Deactivated+=delegate{quick.Hide();};
        quick.IsVisibleChanged+=delegate{Title=quick.IsVisible?Product+" · Quick view":Product;};
        quick.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape)quick.Hide();};
    }
    void ExitDesk(){
        if(working||queued!=null)return;
        stopping=true;
        if(pollStop!=null)pollStop.Cancel();
        else if(svc!=null)svc.CloseVisibleUsageReader();
        if(quick!=null)quick.Close();Close();
    }
#if TEST
    public void Preview(Account[] sample,string filename){
        cards=sample;foreach(var a in sample)board.Accept(Board.Key(a.Slot),a,true,1,Data.Now);
        Draw();Status("");
        SavePreview((FrameworkElement)Content,Width,Height,filename);
    }
    static void SavePreview(FrameworkElement visual,double width,double height,string filename){
        visual.Measure(new Size(width,height));visual.Arrange(new Rect(0,0,width,height));visual.UpdateLayout();
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)width,(int)height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using(var file=File.Create(filename))png.Save(file);
    }
#endif
}
#if !TEST
static class Program {
    [STAThread]public static void Main(){
        bool main;
        using(var guard=new Mutex(true,@"Local\AccountDesk_2_"+WindowsIdentity.GetCurrent().User.Value,out main)){
            if(!main){Instance.Activate();return;}
            if(Environment.GetCommandLineArgs().Contains("--quit"))return;
            RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
            var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            var window=new Desk();Instance.Listen(window);app.Run(window);GC.KeepAlive(guard);
        }
    }
}
#endif
}
