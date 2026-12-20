using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Security.Principal;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace AccountDesk {
static class Instance {
    static string Key{get{return @"Local\AccountDesk_Open_"+WindowsIdentity.GetCurrent().User.Value;}}
    static readonly List<EventWaitHandle> Events=new List<EventWaitHandle>();
    static readonly List<RegisteredWaitHandle> Waits=new List<RegisteredWaitHandle>();
    static void Watch(Desk desk,string suffix,Action action){
        var signal=new EventWaitHandle(false,EventResetMode.AutoReset,Key+suffix);Events.Add(signal);
        Waits.Add(ThreadPool.RegisterWaitForSingleObject(signal,(sender,timeout)=>desk.Dispatcher.BeginInvoke(action),null,Timeout.Infinite,false));
    }
    public static void Activate(){
        var args=Environment.GetCommandLineArgs();
        try{using(var e=EventWaitHandle.OpenExisting(Key+(args.Contains("--quit")?"_Quit":args.Contains("--quick")?"_Quick":"")))e.Set();}catch{}
    }
    public static void Listen(Desk desk){
        Watch(desk,"",desk.BringUp);Watch(desk,"_Quick",desk.BringQuick);Watch(desk,"_Quit",desk.QuitIfIdle);
        desk.Closed+=delegate{foreach(var w in Waits)w.Unregister(null);foreach(var e in Events)e.Dispose();};
    }
}

static class WindowCheck {
    [StructLayout(LayoutKind.Sequential)] public struct Placement {
        public int length,flags,show,minX,minY,maxX,maxY,left,top,right,bottom;
    }
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h,ref Placement placement);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h,ref Placement placement);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(IntPtr h,int command);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
    public static bool Installed(string file){
        return Regex.IsMatch(file??"", @"(?i)^[a-z]:\\Program Files\\WindowsApps\\OpenAI\.Codex_[0-9.]+_(x64|arm64)__2p2nqsd0c76g0\\app\\(ChatGPT|Codex)\.exe$");
    }
    public static IntPtr Find(){
#if LAB
        return Lab.Alive?Lab.Child.MainWindowHandle:IntPtr.Zero;
#else
        int session;using(var own=Process.GetCurrentProcess())session=own.SessionId;
        var windows=new List<IntPtr>();
        foreach(string name in new[]{"ChatGPT","Codex"})
          foreach(var process in Process.GetProcessesByName(name))using(process){
            try{
                if(process.SessionId==session&&process.MainWindowHandle!=IntPtr.Zero&&Installed(process.MainModule.FileName))
                    windows.Add(process.MainWindowHandle);
            }catch{}
          }
        var foreground=GetForegroundWindow();
        return windows.Contains(foreground)?foreground:windows.FirstOrDefault();
#endif
    }
    public static void WakeForQuit(CancellationToken token){
#if !LAB
        token.ThrowIfCancellationRequested();
        if(Find()!=IntPtr.Zero)return;
        var blockers=Blockers.Inspect();
        if(!blockers.Desktop)return;
        Data.LaunchDesk();
        var timer=Stopwatch.StartNew();
        while(Find()==IntPtr.Zero&&timer.ElapsedMilliseconds<1600)
            if(token.WaitHandle.WaitOne(80))token.ThrowIfCancellationRequested();
#endif
    }
    public static Placement Capture(){
        var p=new Placement{length=Marshal.SizeOf(typeof(Placement))};
        if(!GetWindowPlacement(Find(),ref p))p.length=0;
        return p;
    }
    public static void Restore(Placement p,IntPtr h){
        if(h==IntPtr.Zero||p.length==0||p.right-p.left<300||p.bottom-p.top<200)return;
        var preferred=System.Drawing.Rectangle.FromLTRB(p.left,p.top,p.right,p.bottom);
        if(!System.Windows.Forms.Screen.AllScreens.Any(s=>s.WorkingArea.IntersectsWith(preferred)))return;
        p.show=p.show==3?3:1;p.flags=0;SetWindowPlacement(h,ref p);
    }
    static bool Visible(AutomationElement root,string label){
        return root.FindFirst(TreeScope.Descendants,new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text),
            new PropertyCondition(AutomationElement.NameProperty,label),
            new PropertyCondition(AutomationElement.IsOffscreenProperty,false)))!=null;
    }
    // If ChatGPT reopens to Account settings, this supplies direct evidence from
    // the running window without moving focus, opening dialogs or typing.
    public static bool Match(string expected,string former){return IdentityEvidence(expected,former)==1;}
    public static int IdentityEvidence(string expected,string former){
        try{
            var h=Find();if(h==IntPtr.Zero||String.IsNullOrEmpty(expected))return 0;
            var root=AutomationElement.FromHandle(h);
            if(!Visible(root,"Review your account details")||!Visible(root,"Email")||!Visible(root,"Plan"))return 0;
            bool right=Visible(root,expected);
            bool old=former!=""&&expected!=former&&Visible(root,former);
            if(right&&!old)return 1;
            if(old&&!right)return -1;
        }catch{}
        return 0;
    }
}
partial class Desk {
    bool inCommit;
    public void BringUp(){Dashboard();}
    public void BringQuick(){if(quick==null||!quick.IsVisible)Toggle();}
    public void QuitIfIdle(){if(!working&&queued==null)ExitDesk();}
    void Switch(Account target){
        if(!CanSwitch(target))return;
        var current=cards[0];
        long currentStamp=board.For(current).Stamp,targetStamp=board.For(target).Stamp;
        bool targetFresh=Board.Fresh(board.For(target),Data.Now);
        bool currentFresh=Board.Fresh(board.For(current),Data.Now);
        var placement=WindowCheck.Capture();
        Dashboard();
        Work("Switching to "+NameFor(target)+"…",ct=>{
            svc.Switch(current,target,ct,Progress,
                ()=>Dispatcher.Invoke(new Action(()=>{inCommit=true;stop.IsEnabled=false;})),
                ()=>Dispatcher.Invoke(new Action(()=>{
                    board.Exchanged(target.Slot,Board.Changed(0),Board.Changed(target.Slot));
                    board.Pending=target.Key;board.Former=current.Name;Save();Render();
                })),currentStamp,targetStamp,targetFresh,currentFresh);
            var window=WindowCheck.Find();
            Data.Check(window!=IntPtr.Zero,"ChatGPT did not reopen. Open it from Start.");
            WindowCheck.Restore(placement,window);
            var checkedAccount=svc.Read(0,CancellationToken.None,true);
            Data.Check(checkedAccount.IdentityReady&&checkedAccount.Key==target.Key,
              "ChatGPT reopened. The selected sign-in could not be confirmed.");
            int desktopEvidence=0;
            var proofTask=Task.Run(()=>WindowCheck.IdentityEvidence(target.Name,current.Name));
            if(proofTask.Wait(550))desktopEvidence=proofTask.Result;
            Data.Check(desktopEvidence>=0,"ChatGPT reopened on the previous sign-in.");
            Dispatcher.Invoke(new Action(()=>{
                Accept(0,checkedAccount,Board.Changed(0));
                board.Pending="";board.Former="";Save();Render();
            }));
        },"Opened ChatGPT");
    }
    public static ProcessStartInfo IsolatedCli(string exe,int i,string folder){
       var info=new ProcessStartInfo(exe,"--no-daemon"){UseShellExecute=false,WorkingDirectory=folder,CreateNoWindow=false};
       foreach(string k in info.EnvironmentVariables.Keys.Cast<string>()
          .Where(x=>x.StartsWith("CODEX_",StringComparison.OrdinalIgnoreCase)||x.StartsWith("OPENAI_",StringComparison.OrdinalIgnoreCase)).ToArray())
          info.EnvironmentVariables.Remove(k);
       info.EnvironmentVariables["CODEX_HOME"]=Paths.Dir(i);return info;
    }
}
}
