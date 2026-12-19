using System;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows.Automation;
namespace AccountDesk {
class Blockers {
 public bool Desktop,Window;
 public List<int> Other=new List<int>();
 public bool Busy{get{return Desktop||Other.Count>0;}}
 public string Hint(){
    if(Desktop)return "Waiting for ChatGPT to close…";
    return Other.Count==0?"Ready":"Waiting for the Codex session to close…";
 }
 public static Blockers Inspect(){
#if LAB
    return new Blockers{Desktop=Lab.Alive,Window=Lab.Alive};
#else
    var b=new Blockers();int session;using(var p=Process.GetCurrentProcess())session=p.SessionId;
    foreach(string name in new[]{"ChatGPT","Codex"})foreach(var p in Process.GetProcessesByName(name))using(p){
      try{
       if(p.HasExited||p.SessionId!=session)continue;
       string path=p.MainModule.FileName;
       if(name=="ChatGPT"&&path.IndexOf(@"\OpenAI.ChatGPT-Desktop_",StringComparison.OrdinalIgnoreCase)>=0)continue;
       if(WindowCheck.Installed(path)){b.Desktop=true;b.Window|=p.MainWindowHandle!=IntPtr.Zero;}
       else b.Other.Add(p.Id);
      }catch(InvalidOperationException){}catch{b.Other.Add(p.Id);}
    }
    return b;
#endif
 }
 // One explicit request, made only after confirmation. No global keyboard events.
 public static bool QuitLabel(string label){
    return new[]{"Quit ChatGPT","Quit Codex","Quit","Exit","Exit ChatGPT","Exit Codex"}.Contains((label??"").Split('\t')[0].Replace("&","").Trim(),StringComparer.OrdinalIgnoreCase);
 }
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
 static bool Owned(IntPtr h,int pid){
    int actual;GetWindowThreadProcessId(h,out actual);
    if(actual!=pid||pid<=0)return false;
#if LAB
    return Lab.Alive&&Lab.Child.Id==pid&&Lab.Child.MainWindowHandle==h;
#else
    using(var p=Process.GetProcessById(pid))return p.SessionId==ProcessSession()&&p.MainWindowHandle==h&&WindowCheck.Installed(p.MainModule.FileName);
#endif
 }
 static AutomationElement Menu(AutomationElement root,int pid,ControlType type,Func<string,bool> matches){
    var nodes=root.FindAll(TreeScope.Descendants,new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,type),new PropertyCondition(AutomationElement.ProcessIdProperty,pid),new PropertyCondition(AutomationElement.IsOffscreenProperty,false)));
    #if LAB
    Console.WriteLine("Looking for "+type.ProgrammaticName+" under "+root.Current.Name+" found "+String.Join(",",nodes.Cast<AutomationElement>().Select(x=>x.Current.Name)));
    #endif
    var selected=nodes.Cast<AutomationElement>().Where(x=>x.Current.IsEnabled&&matches(x.Current.Name)).ToArray();
    return selected.Length==1?selected[0]:null;
 }
 static bool Invoke(AutomationElement item){
    object obj;
    if(item==null||!item.TryGetCurrentPattern(InvokePattern.Pattern,out obj))return false;
    ((InvokePattern)obj).Invoke();return true;
 }
 static int ProcessSession(){using(var process=Process.GetCurrentProcess())return process.SessionId;}
 public static bool RequestQuit(CancellationToken ct){
   try{
    IntPtr window=WindowCheck.Find();
    int pid;
    if(window==IntPtr.Zero||ct.IsCancellationRequested||GetWindowThreadProcessId(window,out pid)==0||!Owned(window,pid))return false;
    if(RequestMenuQuit(window,pid,ct))return true;
    if(ct.IsCancellationRequested||!Owned(window,pid))return false;
    return RequestAccelerator(window,pid,ct);
   }catch{return false;}
 }
 public static bool RequestShortcut(CancellationToken ct){
   try{
     var window=WindowCheck.Find();int pid;
     return window!=IntPtr.Zero&&GetWindowThreadProcessId(window,out pid)!=0&&
       Owned(window,pid)&&RequestAccelerator(window,pid,ct);
   }catch{return false;}
 }
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,uint message,UIntPtr key,IntPtr data);
 [DllImport("user32.dll")] static extern IntPtr GetMenu(IntPtr window);
 [DllImport("user32.dll")] static extern IntPtr GetSubMenu(IntPtr menu,int index);
 [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr menu);
 [DllImport("user32.dll")] static extern uint GetMenuItemID(IntPtr menu,int index);
 [DllImport("user32.dll")] static extern uint GetMenuState(IntPtr menu,uint index,uint flags);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]
 static extern int GetMenuString(IntPtr menu,uint index,System.Text.StringBuilder label,int capacity,uint flags);
 const uint ByPosition=0x400;
 static string NativeLabel(IntPtr menu,int index){
    var label=new System.Text.StringBuilder(256);
    GetMenuString(menu,(uint)index,label,label.Capacity,ByPosition);
    return label.ToString();
 }
 static uint NativeQuitCommand(IntPtr window){
    IntPtr menu=GetMenu(window);
    if(menu==IntPtr.Zero)return 0;
    uint command=0;
    for(int i=0;i<GetMenuItemCount(menu);i++){
      if(!FileLabel(NativeLabel(menu,i))||(GetMenuState(menu,(uint)i,ByPosition)&3)!=0)continue;
      IntPtr file=GetSubMenu(menu,i);
      if(file==IntPtr.Zero)continue;
      for(int j=0;j<GetMenuItemCount(file);j++){
        if(!QuitLabel(NativeLabel(file,j))||(GetMenuState(file,(uint)j,ByPosition)&3)!=0)continue;
        uint id=GetMenuItemID(file,j);
        if(id==0||id>0xffff)continue;
        if(command!=0)return 0;
        command=id;
      }
    }
    return command;
 }
 static bool RequestAccelerator(IntPtr window,int pid,CancellationToken ct){
    const uint WmCommand=0x0111;
    uint command=NativeQuitCommand(window);
    if(ct.IsCancellationRequested||!Owned(window,pid))return false;
    if(command!=0&&PostMessage(window,WmCommand,(UIntPtr)command,IntPtr.Zero))return true;
    // Use a real modifier only after Windows confirms this app owns focus.
    // Posting independent key messages can type a bare Q into a draft.
    return DeliverForegroundShortcut(window,pid,ct);
 }
 [StructLayout(LayoutKind.Sequential)] struct KeyInput{
    public ushort virtualKey,scanCode;public uint flags,time;public UIntPtr extra;
 }
 [StructLayout(LayoutKind.Sequential)] struct MouseInput{
    public int x,y;public uint data,flags,time;public UIntPtr extra;
 }
 [StructLayout(LayoutKind.Explicit)] struct InputPayload{
    [FieldOffset(0)]public KeyInput key;
    [FieldOffset(0)]public MouseInput mouse;
 }
 [StructLayout(LayoutKind.Sequential)] struct InputEvent{
    public uint type;public InputPayload payload;
 }
 [DllImport("user32.dll")] static extern uint SendInput(uint count,InputEvent[] input,int size);
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr window);
 static InputEvent ShortcutKey(ushort key,bool up){
    return new InputEvent{type=1,payload=new InputPayload{key=new KeyInput{virtualKey=key,flags=up?2U:0U}}};
 }
 static bool DeliverForegroundShortcut(IntPtr window,int pid,CancellationToken token){
    if(token.IsCancellationRequested||!Owned(window,pid)||!IsWindowEnabled(window))return false;
    WindowCheck.ShowWindowAsync(window,9);
    WindowCheck.SetForegroundWindow(window);
    var timer=Stopwatch.StartNew();
    while(WindowCheck.GetForegroundWindow()!=window && timer.ElapsedMilliseconds<250){
        if(token.WaitHandle.WaitOne(20))return false;
    }
    if(new[]{0x10,0x11,0x12,0x5b,0x5c,0x51}.Any(k=>(GetAsyncKeyState(k)&0x8000)!=0))return false;
    if(token.IsCancellationRequested||!Owned(window,pid)||WindowCheck.GetForegroundWindow()!=window)return false;
    var keys=new[]{ShortcutKey(0x11,false),ShortcutKey(0x51,false),ShortcutKey(0x51,true),ShortcutKey(0x11,true)};
    uint submitted=SendInput((uint)keys.Length,keys,Marshal.SizeOf(typeof(InputEvent)));
    if(submitted>0&&submitted<keys.Length){
        // Release any modifiers from a partially accepted input batch.
        SendInput(2,new[]{ShortcutKey(0x51,true),ShortcutKey(0x11,true)},Marshal.SizeOf(typeof(InputEvent)));
    }
    return submitted==keys.Length;
 }
 static bool FileLabel(string label){
    return String.Equals(label.Replace("&","").Trim(),"File",StringComparison.OrdinalIgnoreCase);
 }
 static bool RequestMenuQuit(IntPtr h,int pid,CancellationToken ct){
   try{
    var root=AutomationElement.FromHandle(h);
    var candidates=root.FindAll(TreeScope.Descendants,new AndCondition(new OrCondition(
       new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.MenuBar),
       new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Menu)),
       new PropertyCondition(AutomationElement.ProcessIdProperty,pid),new PropertyCondition(AutomationElement.IsOffscreenProperty,false)));
    var files=candidates.Cast<AutomationElement>().Select(x=>Menu(x,pid,ControlType.MenuItem,FileLabel)).Where(x=>x!=null).Distinct().ToArray();
    var file=files.Length==1?files[0]:null;
    if(file==null||!Owned(h,pid)||ct.IsCancellationRequested)return false;
    object expand;
    if(file.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out expand))((ExpandCollapsePattern)expand).Expand();
    else if(!Invoke(file))return false;
    for(int i=0;i<5;i++){
      if(ct.WaitHandle.WaitOne(75)||!Owned(h,pid))return false;
      var quit=Menu(file,pid,ControlType.MenuItem,QuitLabel);
      if(quit==null){
        var popup=AutomationElement.RootElement.FindFirst(TreeScope.Children,new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty,pid),new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Menu)));
        if(popup!=null)quit=Menu(popup,pid,ControlType.MenuItem,QuitLabel);
      }
      if(quit!=null && Owned(h,pid) && !ct.IsCancellationRequested)return Invoke(quit);
    }
    if(expand!=null && !ct.IsCancellationRequested)((ExpandCollapsePattern)expand).Collapse();
   }catch{}
   return false;
 }
 public static void Wait(Func<Blockers> read,Action<string> progress,CancellationToken ct,int delay){
    string last="";var watch=Stopwatch.StartNew();
    while(true){
     ct.ThrowIfCancellationRequested();var state=read();if(!state.Busy)return;
     string hint=state.Hint();
     if(last!=hint){progress(hint);last=hint;}
     #if LAB
     if(watch.Elapsed.TotalSeconds>=4)throw new DeskError("The test window did not exit via its Quit command.");
#endif
     if(watch.Elapsed.TotalSeconds>=10)throw new DeskError(state.Desktop?"ChatGPT did not quit. Your account is unchanged.":"Close the remaining Codex terminal or editor session to switch.");
     if(ct.WaitHandle.WaitOne(delay))ct.ThrowIfCancellationRequested();
    }
 }
}
}
