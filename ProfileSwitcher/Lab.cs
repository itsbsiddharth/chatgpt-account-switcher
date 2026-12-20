#if LAB
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
namespace AccountDesk {
static class Lab {
 public static Process Child;
 public static bool Alive{get{return Child!=null&&!Child.HasExited;}}
 static string root;
 static bool keyboard,refuse;
 public static bool IgnoreFirst;
 public static bool UseKeyboard{get{return keyboard;}}
 public static Account Profile(int slot){
    var value=File.ReadAllText(Paths.Auth(slot));
    return new Account{Slot=slot,Key=value,Name=value+"@example.com",Present=true,Compatible=true,Loaded=true,Checked=Data.Now};
 }
 static void RenderWindow(bool onlyKeyboard){
    var box=new StackPanel();var menu=new Menu();
    var file=new MenuItem{Header="File"};
    var quit=new MenuItem{Header="Quit"};file.Items.Add(quit);menu.Items.Add(file);if(!onlyKeyboard)box.Children.Add(menu);
    string display=File.ReadAllText(Path.Combine(Environment.CurrentDirectory,"default","auth.json"));
    if(display!="demo1" && display!="demo2")throw new Exception("invalid fixture");
    foreach(string name in new[]{"Review your account details","Email",display+"@example.com","Plan"})box.Children.Add(new TextBlock{Text=name});
    var window=new Window{Content=box,Title="ChatGPT Account Switcher test fixture",Width=210,Height=142,Top=20,Left=20,ShowActivated=onlyKeyboard,ShowInTaskbar=true,Opacity=0.15};
    Action close=()=>{File.WriteAllText(Path.Combine(Environment.CurrentDirectory,"exit-"+display),onlyKeyboard?"shortcut":"menu");window.Close();};
    quit.Click+=delegate{if(!refuse)close();};
    window.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
        if(e.Key==Key.Q&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;close();}
    };
    var clock=new DispatcherTimer{Interval=TimeSpan.FromSeconds(9)};clock.Tick+=delegate{window.Close();};clock.Start();
    new Application().Run(window);
 }
 public static void Launch(){
    Child=Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,keyboard?"/fixture /keys":refuse?"/fixture /refuse":"/fixture"){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=root});
    for(int i=0;i<60&&Alive;i++){Child.Refresh();if(Child.MainWindowHandle!=IntPtr.Zero)break;Thread.Sleep(60);}
    Thread.Sleep(130);
 }
 [STAThread] static int Main(string[] args){
   refuse=args.Contains("/refuse");IgnoreFirst=args.Contains("/ignored");
   if(args.Contains("/fixture")){
     if(!Path.GetFileName(Environment.CurrentDirectory).StartsWith("orbitlab-"))return 3;
     RenderWindow(args.Contains("/keys"));return 0;
   }
   try{
     keyboard=args.Contains("/keys");
     root=Path.GetFullPath(Path.Combine("..","orbitlab-"+Guid.NewGuid().ToString("N")));
     Paths.Root=Path.Combine(root,"profiles");Paths.Default=Path.Combine(root,"default");
     Directory.CreateDirectory(Paths.Default);Paths.Prepare();Directory.CreateDirectory(Paths.Dir(1));
     File.WriteAllText(Paths.Auth(0),"demo1");File.WriteAllText(Paths.Auth(1),"demo2");
     var service=new Service();var first=Profile(0);var selected=Profile(1);
     Launch();int original=Child.Id;
     if(IgnoreFirst)Console.WriteLine("Ignored accelerator, fixture foreground = "+(WindowCheck.GetForegroundWindow()==Child.MainWindowHandle));
     if(!WindowCheck.Match(first.Name,selected.Name)||WindowCheck.Match(selected.Name,first.Name))throw new Exception("initial fixture verification");
     var timer=Stopwatch.StartNew();bool installed=false;
     try{
       service.Switch(first,selected,CancellationToken.None,s=>Console.WriteLine(s),()=>{},()=>installed=true,Board.Changed(0),Board.Changed(1));
     }catch(DeskError ex){
       if(!(keyboard||refuse)||!(ex.Message.Contains("did not exit")||keyboard&&ex.Message.Contains("send Quit"))||installed||Profile(0).Key!=first.Key||Profile(1).Key!=selected.Key)throw;
       Console.WriteLine("Desktop stayed open. Both dummy accounts unchanged.");
       return 0;
     }
     var marker=Path.Combine(root,"exit-demo1");
     bool ok=!refuse&&installed&&Child.Id!=original&&File.Exists(marker)
       &&File.ReadAllText(marker)==(keyboard?"shortcut":"menu")&&WindowCheck.Match(selected.Name,first.Name)
       &&!WindowCheck.Match(first.Name,selected.Name)&&Profile(1).Key==first.Key;
     Console.WriteLine((keyboard?"Shortcut":"Menu")+". New process rendered selected email and old login parked = "+ok+". Mock handoff through UI verification "+timer.ElapsedMilliseconds+" ms.");
     if(!ok)throw new Exception("identity check");return 0;
   }catch(Exception ex){Console.WriteLine(ex.Message);return 2;}
   finally{if(Alive){Child.CloseMainWindow();Child.WaitForExit(10000);}}
 }
}
}
#endif
